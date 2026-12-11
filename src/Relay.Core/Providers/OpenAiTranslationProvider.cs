using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Relay.Core.Models;
using Relay.Core.Security;
using Relay.Core.Text;

namespace Relay.Core.Providers;

public sealed class OpenAiTranslationProvider : ITranslationProvider
{
    public static readonly IReadOnlyList<string> SupportedModels =
    [
        "gpt-4.1-mini",
        "gpt-4o-mini",
        "gpt-4.1"
    ];

    private readonly HttpClient _http;
    private readonly ISecretStore _secrets;
    private readonly Func<RelaySettings> _settingsAccessor;

    public TranslationProviderKind Kind => TranslationProviderKind.OpenAi;
    public string DisplayName => "OpenAI API";
    public bool RequiresApiKey => true;
    public bool RequiresInternet => true;
    public bool SupportsFullStyleRewriting => true;

    public OpenAiTranslationProvider(
        HttpClient http,
        ISecretStore secrets,
        Func<RelaySettings> settingsAccessor)
    {
        _http = http;
        _secrets = secrets;
        _settingsAccessor = settingsAccessor;
    }

    public Task<ProviderStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var hasKey = _secrets.HasSecret(SecretKeys.OpenAiApiKey);
        var model = string.IsNullOrWhiteSpace(_settingsAccessor().OpenAiModel)
            ? "gpt-4.1-mini"
            : _settingsAccessor().OpenAiModel;

        var summary = hasKey
            ? $"Configured ({model}) · Full style & slang fidelity"
            : "API key required · Add key in Settings";

        return Task.FromResult(new ProviderStatus(
            Kind, DisplayName, hasKey, true, hasKey, true, true, summary));
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default)
    {
        var apiKey = _secrets.GetSecret(SecretKeys.OpenAiApiKey);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("OpenAI API key is not configured. Add it in Settings -> Translation Engine.");

        var sw = Stopwatch.StartNew();
        var protectedText = TokenProtector.Protect(request.Text);
        if (!TokenProtector.HasTranslatableContent(protectedText.MaskedText))
        {
            return new TranslationResult(
                request.Text,
                request.SourceLanguageCode == "auto" ? LanguageDetector.Detect(request.Text) : request.SourceLanguageCode,
                request.TargetLanguageCode,
                request.Style,
                DisplayName,
                Kind,
                sw.ElapsedMilliseconds);
        }

        var settings = _settingsAccessor();
        var baseUrl = string.IsNullOrWhiteSpace(settings.OpenAiBaseUrl)
            ? "https://api.openai.com/v1"
            : settings.OpenAiBaseUrl.TrimEnd('/');
        var model = string.IsNullOrWhiteSpace(settings.OpenAiModel) ? "gpt-4.1-mini" : settings.OpenAiModel.Trim();

        var systemPrompt = TranslationPromptBuilder.BuildSystemInstruction(request);

        var payload = new JsonObject
        {
            ["model"] = model,
            ["response_format"] = new JsonObject { ["type"] = "json_object" },
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = systemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = protectedText.MaskedText }
            }
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat/completions");
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        httpRequest.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(httpRequest, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"OpenAI API error ({(int)response.StatusCode}): {ExtractErrorMessage(body)}");

        using var doc = JsonDocument.Parse(body);
        var content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? string.Empty;

        var fallbackDetected = request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? LanguageDetector.Detect(protectedText.MaskedText)
            : request.SourceLanguageCode;

        var (translatedMasked, detected) = TranslationPromptBuilder.ParseStructuredOrPlainResponse(content, fallbackDetected);
        var restored = TokenProtector.Restore(translatedMasked, protectedText.Tokens);

        sw.Stop();
        return new TranslationResult(
            restored,
            detected ?? fallbackDetected,
            request.TargetLanguageCode,
            request.Style,
            $"{DisplayName} ({model})",
            Kind,
            sw.ElapsedMilliseconds);
    }

    private static string ExtractErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err) && err.TryGetProperty("message", out var msg))
                return msg.GetString() ?? body;
        }
        catch { }
        return body.Length > 240 ? body[..240] : body;
    }
}
