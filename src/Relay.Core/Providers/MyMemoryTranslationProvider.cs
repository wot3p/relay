using System.Diagnostics;
using System.Text.Json;
using Relay.Core.Models;
using Relay.Core.Text;

namespace Relay.Core.Providers;

/// <summary>
/// Free, zero-API-key fast online translator powered by the public MyMemory REST API (~150-300 ms).
/// Gated by Relay's Privacy "Allow Cloud Translation Providers" opt-in switch.
/// </summary>
public sealed class MyMemoryTranslationProvider : ITranslationProvider
{
    private readonly HttpClient _http;
    private readonly Func<RelaySettings> _settingsAccessor;

    public TranslationProviderKind Kind => TranslationProviderKind.MyMemoryFreeOnline;
    public string DisplayName => "Fast Online (Free)";
    public bool RequiresApiKey => false;
    public bool RequiresInternet => true;
    public bool SupportsFullStyleRewriting => false;

    public MyMemoryTranslationProvider(HttpClient http, Func<RelaySettings> settingsAccessor)
    {
        _http = http;
        _settingsAccessor = settingsAccessor;
    }

    public Task<ProviderStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var consent = _settingsAccessor().AllowCloudProviders;
        var summary = consent
            ? "Fast online (~200 ms, no API key required) · All languages"
            : "Requires enabling 'Allow cloud translation providers' in Privacy";

        return Task.FromResult(new ProviderStatus(
            Kind, DisplayName, consent, RequiresApiKey: false, HasApiKey: true, RequiresInternet: true, SupportsFullStyles: false, summary));
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default)
    {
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

        var sourceLang = request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? LanguageDetector.Detect(protectedText.MaskedText)
            : request.SourceLanguageCode.ToLowerInvariant();
        var targetLang = request.TargetLanguageCode.ToLowerInvariant();

        if (sourceLang.Equals(targetLang, StringComparison.OrdinalIgnoreCase))
        {
            return new TranslationResult(request.Text, sourceLang, targetLang, request.Style, DisplayName, Kind, sw.ElapsedMilliseconds);
        }

        // Instant <1ms fast-path for high-frequency chat phrases
        if (request.Style != TranslationStyle.Literal &&
            InstantChatDictionary.TryTranslate(request.Text, sourceLang, targetLang, request.UseEnglishSlangOutput, out var instant))
        {
            sw.Stop();
            return new TranslationResult(instant, sourceLang, targetLang, request.Style, $"{DisplayName} · Instant", Kind, sw.ElapsedMilliseconds);
        }

        var expandSlang = _settingsAccessor().ExpandSlangAndAbbreviations;
        var normalized = SlangNormalizer.NormalizeForNeuralMt(protectedText.MaskedText, sourceLang, request.Style, expandSlang);
        var gameProtected = TokenProtector.Protect(normalized, startIndex: protectedText.Tokens.Count);

        var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(gameProtected.MaskedText)}&langpair={Uri.EscapeDataString(sourceLang)}|{Uri.EscapeDataString(targetLang)}";

        using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Fast Online API error ({(int)response.StatusCode}).");

        using var doc = JsonDocument.Parse(body);
        var translatedMasked = doc.RootElement
            .GetProperty("responseData")
            .GetProperty("translatedText")
            .GetString() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(translatedMasked))
            throw new InvalidDataException("Fast Online API returned an empty translation.");

        if (request.UseEnglishSlangOutput && targetLang.Equals("en", StringComparison.OrdinalIgnoreCase))
            translatedMasked = SlangNormalizer.StylizeEnglishToSlang(translatedMasked);

        var restored = TokenProtector.Restore(
            TokenProtector.Restore(translatedMasked, gameProtected.Tokens),
            protectedText.Tokens);

        sw.Stop();
        return new TranslationResult(restored, sourceLang, targetLang, request.Style, DisplayName, Kind, sw.ElapsedMilliseconds);
    }
}
