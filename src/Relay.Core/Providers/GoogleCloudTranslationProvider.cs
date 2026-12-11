using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Relay.Core.Models;
using Relay.Core.Security;
using Relay.Core.Text;

namespace Relay.Core.Providers;

public sealed class GoogleCloudTranslationProvider : ITranslationProvider
{
    private const string Endpoint = "https://translation.googleapis.com/language/translate/v2";

    private readonly HttpClient _http;
    private readonly ISecretStore _secrets;
    private readonly Func<RelaySettings>? _settingsAccessor;

    public TranslationProviderKind Kind => TranslationProviderKind.GoogleCloud;
    public string DisplayName => "Google Cloud Translation";
    public bool RequiresApiKey => true;
    public bool RequiresInternet => true;
    public bool SupportsFullStyleRewriting => false;

    public GoogleCloudTranslationProvider(
        HttpClient http,
        ISecretStore secrets,
        Func<RelaySettings>? settingsAccessor = null)
    {
        _http = http;
        _secrets = secrets;
        _settingsAccessor = settingsAccessor;
    }

    public Task<ProviderStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var hasKey = _secrets.HasSecret(SecretKeys.GoogleCloudApiKey);
        var summary = hasKey
            ? "Configured (v2 REST API) · 100+ languages"
            : "API key required · Add Cloud Translation key in Settings";

        return Task.FromResult(new ProviderStatus(
            Kind, DisplayName, hasKey, true, hasKey, true, false, summary));
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default)
    {
        var apiKey = _secrets.GetSecret(SecretKeys.GoogleCloudApiKey)?.Trim();
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Google Cloud Translation API key is not configured. Add it in Settings -> Translation Engine.");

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

        var expandSlang = _settingsAccessor?.Invoke().ExpandSlangAndAbbreviations ?? true;
        var detectedForSlang = request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? LanguageDetector.Detect(protectedText.MaskedText)
            : request.SourceLanguageCode;
        var textToSend = SlangNormalizer.NormalizeForNeuralMt(
            protectedText.MaskedText,
            detectedForSlang,
            request.Style,
            expandSlang);

        var payload = new JsonObject
        {
            ["q"] = textToSend,
            ["target"] = request.TargetLanguageCode.ToLowerInvariant(),
            ["format"] = "text"
        };

        if (!request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase))
            payload["source"] = request.SourceLanguageCode.ToLowerInvariant();

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        httpRequest.Headers.Add("X-Goog-Api-Key", apiKey);
        httpRequest.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(httpRequest, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Google Cloud Translation error ({(int)response.StatusCode}): {ExtractErrorMessage(body)}");

        using var doc = JsonDocument.Parse(body);
        var translationEl = doc.RootElement
            .GetProperty("data")
            .GetProperty("translations")[0];

        var translatedMasked = translationEl.GetProperty("translatedText").GetString() ?? string.Empty;
        var detected = translationEl.TryGetProperty("detectedSourceLanguage", out var det)
            ? det.GetString()?.ToLowerInvariant()
            : request.SourceLanguageCode;

        if (request.UseEnglishSlangOutput && request.TargetLanguageCode.Equals("en", StringComparison.OrdinalIgnoreCase))
            translatedMasked = SlangNormalizer.StylizeEnglishToSlang(translatedMasked);

        var restored = TokenProtector.Restore(translatedMasked, protectedText.Tokens);
        sw.Stop();

        var styleNote = request.Style != TranslationStyle.Natural && request.Style != TranslationStyle.Literal
            ? $"Google Cloud Translation uses standard neural MT; switch to Gemini or OpenAI for {request.Style} tone."
            : null;

        return new TranslationResult(
            restored,
            detected ?? LanguageDetector.Detect(protectedText.MaskedText),
            request.TargetLanguageCode,
            request.Style,
            DisplayName,
            Kind,
            sw.ElapsedMilliseconds,
            FromCache: false,
            StyleNote: styleNote);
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
