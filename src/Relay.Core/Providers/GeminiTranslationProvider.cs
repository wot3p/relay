using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Relay.Core.Models;
using Relay.Core.Security;
using Relay.Core.Text;

namespace Relay.Core.Providers;

/// <summary>
/// Google Gemini API provider using the modern Interactions API (POST /v1/interactions).
/// Uses store=false for privacy and omits deprecated sampling parameters per Gemini 4 specifications.
/// </summary>
public sealed class GeminiTranslationProvider : ITranslationProvider
{
    public static readonly IReadOnlyList<string> SupportedModels =
    [
        "gemini-4-hydrogen",
        "gemini-3.5-flash-lite",
        "gemini-4-neon"
    ];

    private const string Endpoint = "https://generativelanguage.googleapis.com/v1/interactions";

    private readonly HttpClient _http;
    private readonly ISecretStore _secrets;
    private readonly Func<RelaySettings> _settingsAccessor;

    public TranslationProviderKind Kind => TranslationProviderKind.Gemini;
    public string DisplayName => "Gemini API";
    public bool RequiresApiKey => true;
    public bool RequiresInternet => true;
    public bool SupportsFullStyleRewriting => true;

    public GeminiTranslationProvider(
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
        var hasKey = _secrets.HasSecret(SecretKeys.GeminiApiKey);
        var model = ResolveModel(_settingsAccessor().GeminiModel);
        var summary = hasKey
            ? $"Configured ({model}) · Full style & slang fidelity"
            : "API key required · Add key in Settings";

        return Task.FromResult(new ProviderStatus(
            Kind, DisplayName, hasKey, true, hasKey, true, true, summary));
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default)
    {
        var apiKey = _secrets.GetSecret(SecretKeys.GeminiApiKey);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Gemini API key is not configured. Add it in Settings -> Translation Engine.");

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

        var model = ResolveModel(_settingsAccessor().GeminiModel);
        var systemInstruction = TranslationPromptBuilder.BuildSystemInstruction(request);

        var payload = new JsonObject
        {
            ["model"] = model,
            ["system_instruction"] = systemInstruction,
            ["input"] = protectedText.MaskedText,
            ["store"] = false,
            ["generation_config"] = new JsonObject
            {
                ["max_output_tokens"] = 1024
            }
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        httpRequest.Headers.Add("x-goog-api-key", apiKey.Trim());
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        httpRequest.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(httpRequest, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gemini API error ({(int)response.StatusCode}): {ExtractErrorMessage(body)}");

        var outputText = ExtractInteractionOutputText(body);
        var fallbackDetected = request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? LanguageDetector.Detect(protectedText.MaskedText)
            : request.SourceLanguageCode;

        var (translatedMasked, detected) = TranslationPromptBuilder.ParseStructuredOrPlainResponse(outputText, fallbackDetected);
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

    internal static string ExtractInteractionOutputText(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("output_text", out var directText) && directText.ValueKind == JsonValueKind.String)
        {
            var s = directText.GetString();
            if (!string.IsNullOrWhiteSpace(s))
                return s;
        }

        if (root.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var step in steps.EnumerateArray())
            {
                if (!step.TryGetProperty("type", out var typeEl) ||
                    !string.Equals(typeEl.GetString(), "model_output", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!step.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var item in content.EnumerateArray())
                {
                    if (item.TryGetProperty("type", out var itemType) &&
                        string.Equals(itemType.GetString(), "text", StringComparison.OrdinalIgnoreCase) &&
                        item.TryGetProperty("text", out var textEl) &&
                        textEl.ValueKind == JsonValueKind.String)
                    {
                        sb.Append(textEl.GetString());
                    }
                }
            }

            if (sb.Length > 0)
                return sb.ToString();
        }

        throw new InvalidDataException("Gemini Interactions API returned no model_output text.");
    }

    private static string ResolveModel(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured) ||
            configured.StartsWith("gemini-1.", StringComparison.OrdinalIgnoreCase) ||
            configured.StartsWith("gemini-2.", StringComparison.OrdinalIgnoreCase))
        {
            return "gemini-4-hydrogen";
        }
        return configured.Trim();
    }

    private static string ExtractErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.TryGetProperty("message", out var msg))
                    return msg.GetString() ?? body;
            }
        }
        catch
        {
            // Return truncated raw body
        }
        return body.Length > 240 ? body[..240] : body;
    }
}
