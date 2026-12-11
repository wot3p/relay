using System.Text.RegularExpressions;

namespace Relay.Core.Text;

/// <summary>
/// Fast, zero-dependency offline language detector based on Unicode script ratios,
/// language-specific diacritics, and high-frequency stopword scoring.
/// Strips URLs, mentions, emojis, and code spans before detection so mixed chat messages detect accurately.
/// </summary>
public static class LanguageDetector
{
    private static readonly Regex NoiseStripRegex = new(
        @"```[\s\S]*?```|`[^`]+`|https?://\S+|www\.\S+|<[@#!a][^>]*>|@[A-Za-z0-9_.\-]+|\b(?:Roblox|Robux|Minecraft|Valorant|Fortnite|Discord|Steam|Telegram|CS2|Dota)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Dictionary<string, HashSet<string>> Stopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = ["the", "and", "you", "are", "what", "this", "that", "have", "for", "with", "today", "play", "playing", "going", "let", "hey", "hello", "not", "can", "will", "just", "from", "your", "about", "like", "idk", "tbh", "ngl", "wyd", "rn", "brb", "afk", "omw", "lmk", "nvm", "imo", "smh", "fr", "bro", "bruh", "sus", "gonna", "wanna", "gotta", "finna", "tryna", "hmu", "wbu", "thx", "tysm", "pls", "mb", "np", "cya", "gtg", "ttyl", "gg", "ez", "cap", "cooked", "lowkey", "deadass", "bet", "nah", "yep"],
        ["de"] = ["und", "der", "die", "das", "ich", "nicht", "wir", "heute", "was", "ist", "ein", "eine", "mit", "auf", "für", "wie", "spielen", "hallo", "auch", "aber", "noch", "schon", "oder", "sind"],
        ["fr"] = ["les", "des", "est", "que", "pour", "pas", "une", "avec", "nous", "vous", "dans", "qui", "mais", "sur", "aujourd", "bonjour", "salut", "jouer", "quoi", "très", "bien", "cest", "tout", "comme"],
        ["es"] = ["que", "los", "las", "por", "para", "con", "una", "como", "pero", "hola", "hoy", "vamos", "jugar", "qué", "está", "estás", "bien", "todo", "esto", "aquí", "muy", "más", "cuando"],
        ["pl"] = ["nie", "jest", "tak", "jak", "czy", "co", "się", "sie", "dziś", "dzisiaj", "cześć", "hej", "gramy", "grać", "będziemy", "tylko", "może", "już", "ale", "dla", "bardzo", "wiem", "tutaj"],
        ["it"] = ["che", "non", "per", "una", "con", "sono", "ciao", "oggi", "giochiamo", "cosa", "come", "anche", "tutto", "questo", "molto", "bene", "grazie", "dove", "quando"],
        ["pt"] = ["que", "não", "nao", "para", "com", "uma", "você", "voce", "hoje", "jogar", "olá", "ola", "vamos", "como", "mais", "tudo", "bem", "isso", "aqui", "muito"],
        ["nl"] = ["het", "een", "van", "dat", "niet", "met", "voor", "zijn", "wat", "vandaag", "spelen", "hallo", "maar", "ook", "naar", "bij", "deze", "goed"],
        ["tr"] = ["bir", "ve", "bu", "için", "icin", "değil", "degil", "bugün", "bugun", "ne", "oynuyoruz", "selam", "merhaba", "nasıl", "nasil", "çok", "cok", "var", "ben", "sen"],
        ["cs"] = ["jsme", "jsem", "není", "neni", "dnes", "budeme", "hrát", "hrat", "ahoj", "jak", "kde", "proč", "proc", "tady", "velmi", "dobře", "dobre", "jsou"],
        ["sv"] = ["och", "att", "det", "som", "inte", "för", "med", "idag", "spela", "hej", "vad", "ska", "jag", "har", "kan", "bra", "eller"]
    };

    private static readonly HashSet<char> UkrainianExclusive = ['і', 'ї', 'є', 'ґ', 'І', 'Ї', 'Є', 'Ґ'];
    private static readonly HashSet<char> RussianDistinctive = ['ы', 'э', 'ъ', 'ё', 'Ы', 'Э', 'Ъ', 'Ё'];
    private static readonly HashSet<char> PolishDistinctive = ['ą', 'ć', 'ę', 'ł', 'ń', 'ś', 'ź', 'ż', 'Ą', 'Ć', 'Ę', 'Ł', 'Ń', 'Ś', 'Ź', 'Ż'];
    private static readonly HashSet<char> GermanDistinctive = ['ß', 'ä', 'ö', 'ü', 'Ä', 'Ö', 'Ü'];
    private static readonly HashSet<char> TurkishDistinctive = ['ğ', 'ş', 'ı', 'İ', 'Ğ', 'Ş'];
    private static readonly HashSet<char> CzechDistinctive = ['ř', 'ě', 'ů', 'č', 'š', 'ž', 'ď', 'ť', 'ň', 'Ř', 'Ě', 'Ů'];
    private static readonly HashSet<char> FrenchDistinctive = ['é', 'è', 'ê', 'ë', 'à', 'â', 'ç', 'î', 'ï', 'ô', 'ù', 'û', 'œ'];
    private static readonly HashSet<char> SpanishDistinctive = ['ñ', '¿', '¡', 'á', 'é', 'í', 'ó', 'ú', 'Ñ'];
    private static readonly HashSet<char> PortugueseDistinctive = ['ã', 'õ', 'ç', 'ê', 'â', 'ô', 'Ã', 'Õ'];

    private static readonly HashSet<string> UkrainianWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "привіт", "що", "шо", "сьогодні", "будемо", "грати", "гра", "граємо", "як", "ти", "ви", "ми",
        "це", "цього", "цьому", "він", "вона", "вони", "також", "дякую", "будь", "ласка", "немає", "нема",
        "можна", "треба", "дуже", "тільки", "ще", "вже", "чи", "справи", "робиш", "робити", "робимо",
        "друже", "гарна", "гарний", "гарно", "зачекай", "трохи", "ранку", "вечора", "добраніч", "вибач",
        "вибачте", "зрозумів", "зрозуміла", "домовились", "домовилися", "повернуся", "повернусь", "майже",
        "зараз", "завжди", "багато", "чому", "куди", "звідки", "навіщо", "щось", "хтось", "колись",
        "допоможи", "кажу", "казав", "маю", "але", "або", "якщо", "коли", "бо", "добре", "чудово",
        "пішли", "поїхали", "бувай", "дяк", "прів"
    };

    private static readonly HashSet<string> RussianWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "привет", "что", "сегодня", "будем", "играть", "как", "это", "или", "если", "очень", "спасибо",
        "пожалуйста", "можно", "нужно", "только", "ещё", "еще", "уже", "где", "когда", "почему", "нет",
        "давай", "ку", "прив", "чд", "кд", "хз", "ща", "щас", "мб", "спс", "пж", "крч", "кста", "го",
        "чел", "изи", "норм", "пон", "жиза", "имба", "афк", "бб", "дела", "делаешь", "хорошо", "сейчас",
        "подожди", "извини", "прости", "понял", "поняла", "договорились", "вернусь", "пошли", "поехали",
        "много", "куда", "откуда", "зачем", "помоги", "говорю", "сказал", "но", "ты", "вы", "мы",
        "он", "она", "они", "доброе", "утро", "спокойной", "ночи", "здарова"
    };

    public static string Detect(string text, string fallback = "en")
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;

        var cleaned = NoiseStripRegex.Replace(text, " ");
        var sample = string.IsNullOrWhiteSpace(cleaned) ? text : cleaned;

        int cyrillic = 0, latin = 0, hangul = 0, hiraganaKatakana = 0, cjk = 0;
        int ukChars = 0, ruChars = 0, plChars = 0, deChars = 0, trChars = 0, csChars = 0, frChars = 0, esChars = 0, ptChars = 0;

        foreach (var ch in sample)
        {
            if (ch is >= '\u0400' and <= '\u04FF')
            {
                cyrillic++;
                if (UkrainianExclusive.Contains(ch)) ukChars++;
                if (RussianDistinctive.Contains(ch)) ruChars++;
            }
            else if ((ch is >= '\uAC00' and <= '\uD7AF') || (ch is >= '\u1100' and <= '\u11FF') || (ch is >= '\u3130' and <= '\u318F'))
            {
                hangul++;
            }
            else if ((ch is >= '\u3040' and <= '\u309F') || (ch is >= '\u30A0' and <= '\u30FF'))
            {
                hiraganaKatakana++;
            }
            else if (ch is >= '\u4E00' and <= '\u9FFF')
            {
                cjk++;
            }
            else if (char.IsLetter(ch))
            {
                latin++;
                if (PolishDistinctive.Contains(ch)) plChars++;
                if (GermanDistinctive.Contains(ch)) deChars++;
                if (TurkishDistinctive.Contains(ch)) trChars++;
                if (CzechDistinctive.Contains(ch)) csChars++;
                if (FrenchDistinctive.Contains(ch)) frChars++;
                if (SpanishDistinctive.Contains(ch)) esChars++;
                if (PortugueseDistinctive.Contains(ch)) ptChars++;
            }
        }

        if (hangul > 0 && hangul >= cjk)
            return "ko";

        if (hiraganaKatakana > 0)
            return "ja";

        if (cjk > 0 && cjk >= latin && cjk >= cyrillic)
            return "zh";

        var words = TokenizeWords(sample);

        if (cyrillic > latin)
        {
            var ukScore = ukChars * 5;
            var ruScore = ruChars * 4;
            foreach (var w in words)
            {
                if (UkrainianWords.Contains(w)) ukScore += 3;
                if (RussianWords.Contains(w)) ruScore += 3;
            }
            return ukScore > ruScore ? "uk" : "ru";
        }

        if (latin > 0)
        {
            var scores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["en"] = 1,
                ["pl"] = plChars * 5,
                ["de"] = deChars * 3,
                ["tr"] = trChars * 5,
                ["cs"] = csChars * 4,
                ["fr"] = frChars * 2,
                ["es"] = esChars * 3,
                ["pt"] = ptChars * 4,
                ["it"] = 0,
                ["nl"] = 0,
                ["sv"] = 0
            };

            foreach (var word in words)
            {
                foreach (var (lang, set) in Stopwords)
                {
                    if (set.Contains(word))
                        scores[lang] = scores.GetValueOrDefault(lang) + 3;
                }
            }

            var best = scores.OrderByDescending(kv => kv.Value).First();
            return best.Value > 0 ? best.Key : fallback;
        }

        return fallback;
    }

    /// <summary>
    /// Smart per-message routing: detects the message's real language and automatically flips
    /// the target language to the user's native language (or English) whenever an Auto-source
    /// message is already written in the configured target language.
    /// Example: Configured Auto -> EN, Native = RU:
    ///   - Russian text -> RU -> EN
    ///   - English text -> automatically flipped to EN -> RU (no manual swap needed!)
    /// </summary>
    public static (string SourceCode, string TargetCode, bool AutoFlipped) ResolveSmartPair(
        string text,
        string configuredSource,
        string configuredTarget,
        string nativeLanguageCode,
        bool smartDetectionEnabled)
    {
        var isAuto = string.IsNullOrWhiteSpace(configuredSource) ||
                     configuredSource.Equals("auto", StringComparison.OrdinalIgnoreCase);

        if (!isAuto)
            return (configuredSource.ToLowerInvariant(), configuredTarget.ToLowerInvariant(), false);

        var target = configuredTarget.ToLowerInvariant();
        var native = string.IsNullOrWhiteSpace(nativeLanguageCode) || nativeLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? "ru"
            : nativeLanguageCode.ToLowerInvariant();

        var detected = Detect(text, fallback: native);

        if (smartDetectionEnabled && detected.Equals(target, StringComparison.OrdinalIgnoreCase))
        {
            var flippedTarget = !native.Equals(detected, StringComparison.OrdinalIgnoreCase)
                ? native
                : (detected.Equals("en", StringComparison.OrdinalIgnoreCase) ? "ru" : "en");
            return (detected, flippedTarget, true);
        }

        return (detected, target, false);
    }

    private static List<string> TokenizeWords(string text)
    {
        var words = new List<string>();
        var start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            var isLetter = i < text.Length && char.IsLetter(text[i]);
            if (isLetter && start < 0)
            {
                start = i;
            }
            else if (!isLetter && start >= 0)
            {
                words.Add(text[start..i].ToLowerInvariant());
                start = -1;
            }
        }
        return words;
    }
}
