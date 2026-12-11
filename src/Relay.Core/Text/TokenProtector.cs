using System.Text.RegularExpressions;

namespace Relay.Core.Text;

public sealed record ProtectedText(string MaskedText, IReadOnlyList<ProtectedToken> Tokens);
public sealed record ProtectedToken(string Placeholder, string Original, int Index);

/// <summary>
/// Deterministically extracts URLs, code blocks, Discord/Telegram mentions, custom emoji codes,
/// and Unicode emoji sequences before translation, then restores them cleanly afterward.
/// </summary>
public static partial class TokenProtector
{
    // Order matters: fenced code blocks -> inline code -> Discord syntax -> URLs -> handles -> custom :emoji: -> canonical game/brand names -> Unicode emoji clusters
    private static readonly Regex TokenPattern = new(
        @"(?<fenced>```[\s\S]*?```)|" +
        @"(?<inline>`[^`\r\n]+`)|" +
        @"(?<discord><(?:@[!&]?|#|a?:[a-zA-Z0-9_]+:|t:)\d+(?::[tTdDfFR])?>)|" +
        @"(?<url>(?:https?://|www\.)[^\s<>()]+)|" +
        @"(?<mention>(?<![\p{L}\p{N}_])@[a-zA-Z0-9_.-]{2,32})|" +
        @"(?<shortcode>:[a-zA-Z0-9_+-]{2,32}:)|" +
        @"(?<brand>(?i)\b(?:Roblox|Robux|Minecraft|Valorant|CS2|CS:GO|Dota\s*2|Fortnite|Apex\s+Legends|PUBG|GTA\s*[56]?|Overwatch\s*2?|Genshin\s+Impact|Warzone|Escape\s+from\s+Tarkov|DayZ|Terraria|Phasmophobia|Lethal\s+Company|Dead\s+by\s+Daylight|Brawl\s+Stars|Standoff\s*2|War\s+Thunder|Marvel\s+Rivals|Helldivers\s*2|Discord|Telegram|Twitch|YouTube|Steam)\b)|" +
        @"(?<emoji>(?:[\u2600-\u27BF\u2300-\u23FF\u2B50\u2B55\u203C\u2049\u2122\u2139]|[\uD83C-\uDBFF][\uDC00-\uDFFF])(?:\uFE0F|\u200D(?:[\u2600-\u27BF]|[\uD83C-\uDBFF][\uDC00-\uDFFF])|[\uD83C][\uDFFB-\uDFFF])*)",
        RegexOptions.Compiled);

    public static ProtectedText Protect(string input, int startIndex = 0)
    {
        if (string.IsNullOrEmpty(input))
            return new ProtectedText(string.Empty, Array.Empty<ProtectedToken>());

        // Pick a 4-digit numeric sentinel block unused in the source text.
        // Neural MT models (MarianMT/DeepL/Google) copy 4-digit integers verbatim without letter swaps.
        int baseCode = 8410;
        while (input.Contains((baseCode / 10).ToString(), StringComparison.Ordinal))
            baseCode += 100;

        var tokens = new List<ProtectedToken>();
        var masked = TokenPattern.Replace(input, match =>
        {
            var idx = startIndex + tokens.Count;
            var placeholder = (baseCode + idx).ToString();
            tokens.Add(new ProtectedToken(placeholder, match.Value, idx));
            return placeholder;
        });

        return new ProtectedText(masked, tokens);
    }

    public static string Restore(string translated, IReadOnlyList<ProtectedToken> tokens)
    {
        if (string.IsNullOrEmpty(translated) || tokens.Count == 0)
            return translated;

        var result = translated;

        foreach (var token in tokens)
        {
            if (result.Contains(token.Placeholder, StringComparison.Ordinal))
            {
                result = result.Replace(token.Placeholder, token.Original, StringComparison.Ordinal);
                continue;
            }

            // Fuzzy restoration if a neural model inserted a space or comma inside the 4-digit sentinel (e.g. "8,410" or "8 410")
            var digits = token.Placeholder;
            if (digits.Length == 4)
            {
                var fuzzyPattern = $@"{digits[0]}[\s,\.]?{digits[1]}{digits[2]}{digits[3]}";
                var replaced = Regex.Replace(result, fuzzyPattern, _ => token.Original);
                if (replaced != result)
                {
                    result = replaced;
                    continue;
                }
            }

            if (!result.Contains(token.Original, StringComparison.Ordinal))
            {
                result = $"{result.TrimEnd()} {token.Original}";
            }
        }

        return result;
    }

    public static bool HasTranslatableContent(string maskedText)
    {
        if (string.IsNullOrWhiteSpace(maskedText))
            return false;

        var stripped = Regex.Replace(maskedText, @"\b\d{4}\b", string.Empty);
        return stripped.Any(char.IsLetterOrDigit);
    }
}
