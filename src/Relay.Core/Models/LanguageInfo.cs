namespace Relay.Core.Models;

public sealed record LanguageInfo(
    string Code,
    string EnglishName,
    string NativeName,
    string DeepLTargetCode,
    bool IsAuto = false,
    string RussianName = "")
{
    public string LocalizedName => LanguageCatalog.UseRussianDisplayNames && !string.IsNullOrEmpty(RussianName)
        ? RussianName
        : EnglishName;

    public string DisplayName
    {
        get
        {
            if (IsAuto)
                return LanguageCatalog.UseRussianDisplayNames ? "Автоопределение" : "Auto-detect";

            var primary = LocalizedName;
            return string.Equals(primary, NativeName, StringComparison.OrdinalIgnoreCase)
                ? primary
                : $"{primary} ({NativeName})";
        }
    }

    public string ShortLabel => IsAuto
        ? (LanguageCatalog.UseRussianDisplayNames ? "Авто" : "Auto")
        : Code.ToUpperInvariant();

    public override string ToString() => DisplayName;
}

public static class LanguageCatalog
{
    public static bool UseRussianDisplayNames { get; set; }

    public static readonly LanguageInfo Auto = new("auto", "Auto-detect", "Auto", "", IsAuto: true, RussianName: "Автоопределение");

    public static readonly IReadOnlyList<LanguageInfo> All =
    [
        Auto,
        new("en", "English", "English", "EN-US", RussianName: "Английский"),
        new("ru", "Russian", "Русский", "RU", RussianName: "Русский"),
        new("uk", "Ukrainian", "Українська", "UK", RussianName: "Украинский"),
        new("pl", "Polish", "Polski", "PL", RussianName: "Польский"),
        new("de", "German", "Deutsch", "DE", RussianName: "Немецкий"),
        new("fr", "French", "Français", "FR", RussianName: "Французский"),
        new("es", "Spanish", "Español", "ES", RussianName: "Испанский"),
        new("ja", "Japanese", "日本語", "JA", RussianName: "Японский"),
        new("ko", "Korean", "한국어", "KO", RussianName: "Корейский"),
        new("it", "Italian", "Italiano", "IT", RussianName: "Итальянский"),
        new("pt", "Portuguese", "Português", "PT-BR", RussianName: "Португальский"),
        new("nl", "Dutch", "Nederlands", "NL", RussianName: "Нидерландский"),
        new("cs", "Czech", "Čeština", "CS", RussianName: "Чешский"),
        new("tr", "Turkish", "Türkçe", "TR", RussianName: "Турецкий"),
        new("zh", "Chinese", "中文", "ZH-HANS", RussianName: "Китайский"),
        new("sv", "Swedish", "Svenska", "SV", RussianName: "Шведский")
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
