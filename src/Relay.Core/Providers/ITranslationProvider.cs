using Relay.Core.Models;

namespace Relay.Core.Providers;

public interface ITranslationProvider
{
    TranslationProviderKind Kind { get; }
    string DisplayName { get; }
    bool RequiresApiKey { get; }
    bool RequiresInternet { get; }
    bool SupportsFullStyleRewriting { get; }

    Task<ProviderStatus> GetStatusAsync(CancellationToken ct = default);
    Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default);
}

public static class TranslationPromptBuilder
{
    public static string BuildSystemInstruction(TranslationRequest request)
    {
        var target = LanguageCatalog.FindOrDefault(request.TargetLanguageCode);
        var source = LanguageCatalog.FindOrDefault(request.SourceLanguageCode);
        var styleInfo = TranslationStyleCatalog.Get(request.Style);

        var sourceClause = source.IsAuto
            ? "Automatically detect the source language of the user's message."
            : $"The source language is {source.EnglishName} ({source.Code}).";

        var contextClause = string.IsNullOrWhiteSpace(request.ContextAppName)
            ? string.Empty
            : $" The message is from {request.ContextAppName}.";

        var englishSlangOutputClause = request.UseEnglishSlangOutput &&
                                       target.Code.Equals("en", StringComparison.OrdinalIgnoreCase)
            ? "\nOutput style override (US Slang & Abbreviations ON): Translate directly into authentic American chat slang, contractions, and texting abbreviations (such as wyd, rn, idk, tbh, ngl, fr, no cap, cooked, aight bet, brb, afk, omw, lmk, hmu, mb, np, thx, tysm, btw, cya, tmrw, rdy, pls, sry, u, ur, gonna, wanna, gotta, gg, ez, hop on) naturally as an American friend/gamer types in Discord or Roblox."
            : string.Empty;

        return $"""
            You are Relay, a real-time desktop chat translator.{contextClause}
            {sourceClause}
            Translate the input into {target.EnglishName} ({target.Code}).
            Style rule ({styleInfo.Name}): {styleInfo.PromptDirective}{englishSlangOutputClause}

            Strict rules:
            1. Understand and naturally translate American/English slang, Gen-Z idioms, gaming terms, and texting abbreviations (such as wyd, rn, idk, tbh, ngl, fr fr, no cap, cooked, lowkey, sus, bet, deadass, brb, afk, omw, lmk, hmu, mb, nvm, smh, iykyk, imo, gg, ez, diff, finna, gonna, wanna) as well as Russian/CIS chat slang (ку, чд, хз, ща, мб, крч, го, жиза, тильт, имба, изи) into natural idiomatic equivalents in the target language. Never leave abbreviations untranslated or translate idioms literally (e.g. "no cap" means "без шуток / серьёзно", "we're cooked" means "нам конец / мы влипли").
            2. Preserve all meaning, tone, punctuation energy, line breaks, markdown formatting, emojis, URLs, code snippets, @mentions, #channels, game/brand names, and any 4-digit placeholder numbers verbatim.
            3. Never add commentary, quotes, explanations, or markdown fences around the translation.
            4. Return ONLY valid JSON with exactly two string fields: {"detected_language"} (ISO 639-1 2-letter code) and {"translation"} (the translated message).
            """;
    }

    public static (string TranslatedText, string? DetectedLanguage) ParseStructuredOrPlainResponse(
        string rawResponse,
        string fallbackDetectedLanguage)
    {
        if (string.IsNullOrWhiteSpace(rawResponse))
            return (string.Empty, fallbackDetectedLanguage);

        var trimmed = rawResponse.Trim();

        // Strip accidental code fences if an LLM wraps JSON
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = trimmed.IndexOf('\n');
            var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNewline > 0 && lastFence > firstNewline)
                trimmed = trimmed[(firstNewline + 1)..lastFence].Trim();
        }

        if (trimmed.StartsWith('{') && trimmed.EndsWith('}'))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(trimmed);
                var root = doc.RootElement;
                string? translation = null;
                string? detected = null;

                if (root.TryGetProperty("translation", out var transProp) && transProp.ValueKind == System.Text.Json.JsonValueKind.String)
                    translation = transProp.GetString();

                if (root.TryGetProperty("detected_language", out var langProp) && langProp.ValueKind == System.Text.Json.JsonValueKind.String)
                    detected = langProp.GetString()?.Trim().ToLowerInvariant();

                if (!string.IsNullOrEmpty(translation))
                    return (translation, string.IsNullOrWhiteSpace(detected) ? fallbackDetectedLanguage : detected);
            }
            catch
            {
                // Fall through to raw text
            }
        }

        return (trimmed, fallbackDetectedLanguage);
    }
}
