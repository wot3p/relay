using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Relay.Core.Models;
using Relay.Core.Security;
using Relay.Core.Text;

namespace Relay.Core.Providers;

public sealed class DeepLTranslationProvider : ITranslationProvider
{
    private static readonly HashSet<string> FormalitySupportedTargets = new(StringComparer.OrdinalIgnoreCase)
    {
        "DE", "FR", "IT", "ES", "NL", "PL", "PT-BR", "PT-PT", "JA", "RU"
    };

    private readonly HttpClient _http;
    private readonly ISecretStore _secrets;
    private readonly Func<RelaySettings> _settingsAccessor;

    public TranslationProviderKind Kind => TranslationProviderKind.DeepL;
    public string DisplayName => "DeepL API";
    public bool RequiresApiKey => true;
    public bool RequiresInternet => true;
    public bool SupportsFullStyleRewriting => false;

    public DeepLTranslationProvider(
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
        var key = _secrets.GetSecret(SecretKeys.DeepLApiKey);
        var hasKey = !string.IsNullOrWhiteSpace(key);
        var isFree = hasKey && key!.Trim().EndsWith(":fx", StringComparison.OrdinalIgnoreCase);

        var summary = hasKey
            ? $"Configured ({(isFree ? "Free tier" : "Pro tier")}) · High-accuracy neural MT"
            : "API key required · Add DeepL Free or Pro key in Settings";

        return Task.FromResult(new ProviderStatus(
            Kind, DisplayName, hasKey, true, hasKey, true, false, summary));
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default)
    {
        var apiKey = _secrets.GetSecret(SecretKeys.DeepLApiKey)?.Trim();
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("DeepL API key is not configured. Add it in Settings -> Translation Engine.");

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
        var usePro = settings.DeepLUseProEndpoint && !apiKey.EndsWith(":fx", StringComparison.OrdinalIgnoreCase);
        var endpoint = usePro
            ? "https://api.deepl.com/v2/translate"
            : "https://api-free.deepl.com/v2/translate";

        var detectedForSlang = request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? LanguageDetector.Detect(protectedText.MaskedText)
            : request.SourceLanguageCode;
        var textToSend = SlangNormalizer.NormalizeForNeuralMt(
            protectedText.MaskedText,
            detectedForSlang,
            request.Style,
            settings.ExpandSlangAndAbbreviations);

        var targetInfo = LanguageCatalog.FindOrDefault(request.TargetLanguageCode);
        var targetCode = string.IsNullOrWhiteSpace(targetInfo.DeepLTargetCode)
            ? request.TargetLanguageCode.ToUpperInvariant()
            : targetInfo.DeepLTargetCode;

        var payload = new JsonObject
        {
            ["text"] = new JsonArray { textToSend },
            ["target_lang"] = targetCode,
            ["preserve_formatting"] = true
        };

        if (!request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase))
            payload["source_lang"] = request.SourceLanguageCode.ToUpperInvariant();

        if (FormalitySupportedTargets.Contains(targetCode))
        {
            var formality = request.Style switch
            {
                TranslationStyle.Professional => "prefer_more",
                TranslationStyle.Casual or TranslationStyle.Gaming => "prefer_less",
                _ => "default"
            };
            payload["formality"] = formality;
        }

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("DeepL-Auth-Key", apiKey);
        httpRequest.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(httpRequest, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"DeepL API error ({(int)response.StatusCode}): {ExtractErrorMessage(body)}");

        using var doc = JsonDocument.Parse(body);
        var first = doc.RootElement.GetProperty("translations")[0];
        var translatedMasked = first.GetProperty("text").GetString() ?? string.Empty;
        var detected = first.TryGetProperty("detected_source_language", out var det)
            ? det.GetString()?.ToLowerInvariant()
            : null;

        if (request.UseEnglishSlangOutput && request.TargetLanguageCode.Equals("en", StringComparison.OrdinalIgnoreCase))
            translatedMasked = SlangNormalizer.StylizeEnglishToSlang(translatedMasked);

        var restored = TokenProtector.Restore(translatedMasked, protectedText.Tokens);
        sw.Stop();

        var styleNote = request.Style == TranslationStyle.Gaming
            ? "DeepL uses informal register for Gaming style; use Gemini or OpenAI for deep gaming slang."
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
            if (doc.RootElement.TryGetProperty("message", out var msg))
                return msg.GetString() ?? body;
        }
        catch { }
        return body.Length > 240 ? body[..240] : body;
    }
}
