namespace Relay.Core.Models;

public enum TranslationStyle
{
    Natural = 0,
    Casual = 1,
    Gaming = 2,
    Professional = 3,
    Literal = 4
}

public sealed record TranslationStyleInfo(
    TranslationStyle Style,
    string Name,
    string ShortDescription,
    string PromptDirective);

public static class TranslationStyleCatalog
{
    public static readonly IReadOnlyList<TranslationStyleInfo> All =
    [
        new(
            TranslationStyle.Natural,
            "Natural",
            "Fluent everyday phrasing that preserves intent and tone.",
            "Translate naturally and idiomatically as a fluent native speaker would write in everyday chat. Preserve the original tone, emotion, and nuance."
        ),
        new(
            TranslationStyle.Casual,
            "Casual",
            "Relaxed, conversational tone for friends and communities.",
            "Translate in a relaxed, informal, conversational tone appropriate for friends on Discord or Telegram. Keep contractions and friendly phrasing natural."
        ),
        new(
            TranslationStyle.Gaming,
            "Gaming",
            "Gamer slang, callouts, and multiplayer terminology.",
            "Translate for a gaming chat (Discord, Steam, multiplayer lobbies). Use authentic gaming slang, callouts, and natural gamer phrasing (e.g., queue, clutch, aggro, ping, lobby, party) where appropriate while preserving exact meaning."
        ),
        new(
            TranslationStyle.Professional,
            "Professional",
            "Clear, polite, and concise business communication.",
            "Translate in a clear, polite, well-structured professional register suitable for workplace or client communication."
        ),
        new(
            TranslationStyle.Literal,
            "Literal",
            "Close, high-fidelity translation with minimal paraphrasing.",
            "Translate closely and accurately to the original wording and structure, minimizing paraphrasing while remaining grammatically correct."
        )
    ];

    public static TranslationStyleInfo Get(TranslationStyle style) =>
        All.First(s => s.Style == style);
}

public enum TranslationProviderKind
{
    LocalMarianOnnx = 0,
    MyMemoryFreeOnline = 1,
    Gemini = 2,
    OpenAi = 3,
    DeepL = 4,
    GoogleCloud = 5
}

public sealed record TranslationRequest(
    string Text,
    string SourceLanguageCode,
    string TargetLanguageCode,
    TranslationStyle Style,
    TranslationProviderKind Provider,
    string? ContextAppName = null,
    bool UseEnglishSlangOutput = false);

public sealed record TranslationResult(
    string TranslatedText,
    string DetectedSourceLanguage,
    string TargetLanguage,
    TranslationStyle Style,
    string ProviderName,
    TranslationProviderKind ProviderKind,
    long LatencyMs,
    bool FromCache = false,
    string? StyleNote = null);

public sealed record ProviderStatus(
    TranslationProviderKind Kind,
    string DisplayName,
    bool IsReady,
    bool RequiresApiKey,
    bool HasApiKey,
    bool RequiresInternet,
    bool SupportsFullStyles,
    string StatusSummary);
