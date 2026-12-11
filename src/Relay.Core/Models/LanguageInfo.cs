namespace Relay.Core.Models;

public sealed record LanguageInfo(
    string Code,
    string EnglishName,
    string NativeName,
    string DeepLTargetCode,
    bool IsAuto = false)
{
    public string DisplayName => IsAuto ? "Auto-detect" : $"{EnglishName} ({NativeName})";
    public string ShortLabel => IsAuto ? "Auto" : Code.ToUpperInvariant();
    public override string ToString() => DisplayName;
}

public static class LanguageCatalog
{
    public static readonly LanguageInfo Auto = new("auto", "Auto-detect", "Auto", "", IsAuto: true);

    public static readonly IReadOnlyList<LanguageInfo> All =
    [
        Auto,
        new("en", "English", "English", "EN-US"),
        new("ru", "Russian", "Русский", "RU"),
        new("uk", "Ukrainian", "Українська", "UK"),
        new("pl", "Polish", "Polski", "PL"),
        new("de", "German", "Deutsch", "DE"),
        new("fr", "French", "Français", "FR"),
        new("es", "Spanish", "Español", "ES"),
        new("ja", "Japanese", "日本語", "JA"),
        new("ko", "Korean", "한국어", "KO"),
        new("it", "Italian", "Italiano", "IT"),
        new("pt", "Portuguese", "Português", "PT-BR"),
        new("nl", "Dutch", "Nederlands", "NL"),
        new("cs", "Czech", "Čeština", "CS"),
        new("tr", "Turkish", "Türkçe", "TR"),
        new("zh", "Chinese", "中文", "ZH-HANS"),
        new("sv", "Swedish", "Svenska", "SV")
    ];

    public static readonly IReadOnlyList<LanguageInfo> TargetLanguages =
        All.Where(l => !l.IsAuto).ToArray();

    public static LanguageInfo FindOrDefault(string? code, LanguageInfo? fallback = null)
    {
        if (string.IsNullOrWhiteSpace(code))
            return fallback ?? Auto;

        var normalized = code.Trim().ToLowerInvariant();
        if (normalized.Contains('-'))
            normalized = normalized.Split('-')[0];

        return All.FirstOrDefault(l => l.Code.Equals(normalized, StringComparison.OrdinalIgnoreCase))
               ?? fallback
               ?? Auto;
    }
}
