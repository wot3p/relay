using System.Text.RegularExpressions;
using Relay.Core.Models;

namespace Relay.Core.Text;

/// <summary>
/// Protects game/platform proper nouns (including Russian case inflections such as "роблоксе",
/// "майнкрафта", "доту", "кс2") and expands American/Russian internet slang and texting abbreviations
/// before neural MT engines so they preserve game names and translate true conversational meaning.
/// </summary>
public static class SlangNormalizer
{
    private readonly record struct ReplacementRule(Regex Pattern, string Replacement);

    // Russian/CIS game, platform & currency names (with case inflections) -> canonical names
    private static readonly ReplacementRule[] RussianGameNameRules = CompileRules(
    [
        (@"(?<=^|[\s,!.?(""«])роблокс(?:а|у|е|і|ом|ов)?(?=$|[\s,!.?)""»])", "Roblox"),
        (@"(?<=^|[\s,!.?(""«])робукс(?:а|у|е|і|ом|ы|и|ов|ів|ами|ах)?(?=$|[\s,!.?)""»])", "Robux"),
        (@"(?<=^|[\s,!.?(""«])майнкрафт(?:а|у|е|і|ом)?(?=$|[\s,!.?)""»])", "Minecraft"),
        (@"(?<=^|[\s,!.?(""«])майн(?:е|і|а|у)?(?=$|[\s,!.?)""»])", "Minecraft"),
        (@"(?<=^|[\s,!.?(""«])валорант(?:а|у|е|і|ом)?(?=$|[\s,!.?)""»])", "Valorant"),
        (@"(?<=^|[\s,!.?(""«])валик(?:а|у|е|і|ом)?(?=$|[\s,!.?)""»])", "Valorant"),
        (@"(?<=^|[\s,!.?(""«])кс\s*2|кс2|ксго|кс\s*го|кск(?:а|у|е|і|и|ой)(?=$|[\s,!.?)""»])", "CS2"),
        (@"(?<=^|[\s,!.?(""«])кс(?=$|[\s,!.?)""»])", "CS2"),
        (@"(?<=^|[\s,!.?(""«])дот(?:а|у|е|і|ы|и|ой)\s*2(?=$|[\s,!.?)""»])", "Dota 2"),
        (@"(?<=^|[\s,!.?(""«])дот(?:а|у|е|і|ы|и|ой)|дотк(?:а|у|е|і|и)(?=$|[\s,!.?)""»])", "Dota 2"),
        (@"(?<=^|[\s,!.?(""«])фортнайт(?:а|у|е|і|ом)?|фортик(?:а|у|е|і)?(?=$|[\s,!.?)""»])", "Fortnite"),
        (@"(?<=^|[\s,!.?(""«])апекс(?:а|у|е|ом)?(?=$|[\s,!.?)""»])", "Apex Legends"),
        (@"(?<=^|[\s,!.?(""«])пабг(?:а|у|е|ом)?|пубг(?:а|у|е|ом)?(?=$|[\s,!.?)""»])", "PUBG"),
        (@"(?<=^|[\s,!.?(""«])гта\s*5|гта5(?=$|[\s,!.?)""»])", "GTA 5"),
        (@"(?<=^|[\s,!.?(""«])гта\s*6|гта6(?=$|[\s,!.?)""»])", "GTA 6"),
        (@"(?<=^|[\s,!.?(""«])гта(?=$|[\s,!.?)""»])", "GTA"),
        (@"(?<=^|[\s,!.?(""«])овервотч(?:а|у|е|ом)?|овер(?:а|у|е)?(?=$|[\s,!.?)""»])", "Overwatch"),
        (@"(?<=^|[\s,!.?(""«])геншин(?:а|у|е|ом)?(?=$|[\s,!.?)""»])", "Genshin Impact"),
        (@"(?<=^|[\s,!.?(""«])варзон(?:а|у|е|ом)?(?=$|[\s,!.?)""»])", "Warzone"),
        (@"(?<=^|[\s,!.?(""«])тарков(?:а|у|е|ом)?(?=$|[\s,!.?)""»])", "Escape from Tarkov"),
        (@"(?<=^|[\s,!.?(""«])раст(?:а|у|е|ом)?(?=$|[\s,!.?)""»])", "Rust"),
        (@"(?<=^|[\s,!.?(""«])дейз(?:а|у|е|и)?(?=$|[\s,!.?)""»])", "DayZ"),
        (@"(?<=^|[\s,!.?(""«])террари(?:я|ю|и|ей)(?=$|[\s,!.?)""»])", "Terraria"),
        (@"(?<=^|[\s,!.?(""«])фазмофоби(?:я|ю|и|ей)|фазм(?:а|у|е)(?=$|[\s,!.?)""»])", "Phasmophobia"),
        (@"(?<=^|[\s,!.?(""«])летал\s+компани|леталка|леталку(?=$|[\s,!.?)""»])", "Lethal Company"),
        (@"(?<=^|[\s,!.?(""«])дбд(?=$|[\s,!.?)""»])", "Dead by Daylight"),
        (@"(?<=^|[\s,!.?(""«])бравл\s*старс(?:а|у|е)?|бравл(?:а|у|е)?(?=$|[\s,!.?)""»])", "Brawl Stars"),
        (@"(?<=^|[\s,!.?(""«])стендофф(?:а|у|е)?\s*2?(?=$|[\s,!.?)""»])", "Standoff 2"),
        (@"(?<=^|[\s,!.?(""«])вар\s*тандер(?:а|у|е)?|тундр(?:а|у|е)(?=$|[\s,!.?)""»])", "War Thunder"),
        (@"(?<=^|[\s,!.?(""«])марвел\s*райвалс(?=$|[\s,!.?)""»])", "Marvel Rivals"),
        (@"(?<=^|[\s,!.?(""«])хеллдайверс(?=$|[\s,!.?)""»])", "Helldivers 2"),
        (@"(?<=^|[\s,!.?(""«])ст[иі]м(?:а|у|е|і|ом)?(?=$|[\s,!.?)""»])", "Steam"),
        (@"(?<=^|[\s,!.?(""«])д[иі]скорд(?:а|у|е|і|ом)?|дс(?=$|[\s,!.?)""»])", "Discord"),
        (@"(?<=^|[\s,!.?(""«])телеграм(?:а|у|е|і|ом)?|телег(?:а|у|е|і|и)(?=$|[\s,!.?)""»])", "Telegram"),
        (@"(?<=^|[\s,!.?(""«])тв[иі]ч(?:а|у|е|і|ом)?(?=$|[\s,!.?)""»])", "Twitch"),
        (@"(?<=^|[\s,!.?(""«])ютуб(?:а|у|е|і|ом)?(?=$|[\s,!.?)""»])", "YouTube"),
        (@"(?<=^|[\s,!.?(""«])войс(?:а|у|е|і|ом)?(?=$|[\s,!.?)""»])", "voice chat")
    ]);

    // Multi-word English idioms & American slang (applied FIRST before single-word abbreviations)
    private static readonly ReplacementRule[] EnglishPhraseRules = CompileRules(
    [
        (@"\bno\s+cap\b", "seriously,"),
        (@"\bfr\s+fr\b|\bfrfr\b", "for real"),
        (@"\bbrb\s+afk\b|\bafk\s+brb\b", "I will step away from the computer and be right back"),
        (@"\bon\s+god\b|\bong\b", "I swear"),
        (@"\bmy\s+bad\b", "sorry, my fault"),
        (@"\b(?:are\s+)?(?:you|u)\s+good\??", "are you okay?"),
        (@"\bwe(?:'re|\s+are)?\s+cooked\b", "we are in big trouble"),
        (@"\b(?:i'm|im|i\s+am)\s+cooked\b", "I am in big trouble"),
        (@"\b(?:he's|hes|she's|shes|it's|its|you're|youre|ur|they're|theyre)\s+cooked\b", "in big trouble"),
        (@"\bso\s+cooked\b", "completely doomed"),
        (@"\blet\s+(?:him|her|them|me|us)\s+cook\b", "let them do their thing"),
        (@"\b(?:i'm|im)\s+dead\b", "I am laughing so hard"),
        (@"\b(?:i'm|im)\s+weak\b", "that is hilarious"),
        (@"\bskill\s+issue\b", "lack of skill"),
        (@"\btouch\s+grass\b", "go outside and take a break"),
        (@"\bdown\s+bad\b", "really desperate"),
        (@"\bhits\s+different\b", "feels uniquely awesome"),
        (@"\brent\s+free\b", "stuck in your head"),
        (@"\bside\s+eye\b", "suspicious look"),
        (@"\bbig\s+yikes\b", "really awkward"),
        (@"\b(?:huge|big|massive|common|fat)\s+w\b", "huge win"),
        (@"\b(?:huge|big|massive|common|fat)\s+l\b", "big loss"),
        (@"\btake\s+the\s+l\b", "accept the loss"),
        (@"\bhold\s+this\s+l\b", "accept this defeat"),
        (@"\bhop\s+on\b", "join the game"),
        (@"\bget\s+on\b", "come online"),
        (@"\bez\s+clap\b|\bgg\s+ez\b|\bggez\b", "easy victory"),
        (@"\bclutch\s+or\s+kick\b", "win this round or get kicked"),
        (@"\bforce\s+buy\b", "spend everything on gear this round"),
        (@"\b(?:this|that|it)\s+slaps\b", "this is awesome"),
        (@"\b(?:is|so|straight)\s+fire\b", "is awesome"),
        (@"\b(?:is|so)\s+lit\b", "is amazing"),
        (@"\b(?:is|so|pretty|kinda)\s+mid\b", "is mediocre"),
        (@"\b(?:is|so|pure)\s+peak\b", "is top-tier amazing"),
        (@"\b(?:that's|thats|that\s+is|pure|total|big)\s+cap\b", "that is a lie"),
        (@"\bstop\s+capping\b|\bstop\s+cap\b", "stop lying"),
        (@"\b(?:that's|thats|so)\s+valid\b", "that is totally fair"),
        (@"\b(?:so|too)\s+real\b", "so true"),
        (@"\baight\s+bet\b|\balright\s+bet\b", "okay, deal"),
        (@"\bnot\s+gonna\s+lie\b", "honestly"),
        (@"\bwhat\s+(?:are\s+)?(?:you|u)\s+up\s+to\b", "what are you doing"),
        (@"\bwhat\s+r\s+u\s+doing\b", "what are you doing"),
        (@"\bhow\s+r\s+u\b|\bhru\b", "how are you"),
        (@"\bwtb\b", "want to buy"),
        (@"\bwts\b", "want to sell"),
        (@"\blfm\b", "looking for more players"),
        (@"\blfg\b", "let's go!"),
        (@"\bin\s+a\s+sec\b|\bgimme\s+a\s+sec\b", "in a second"),
        (@"\b1v1\b", "one versus one"),
        (@"\badd\s+me\b", "add me as a friend")
    ]);

    // Single-word American/English texting abbreviations, contractions, and slang
    private static readonly ReplacementRule[] EnglishTokenRules = CompileRules(
    [
        (@"\bidk\b", "I don't know"),
        (@"\bidc\b", "I don't care"),
        (@"\bidgaf\b", "I don't care at all"),
        (@"\btbh\b|\btbqh\b", "to be honest"),
        (@"\btbf\b", "to be fair"),
        (@"\bngl\b", "honestly"),
        (@"\bimo\b|\bimho\b", "in my opinion"),
        (@"\brn\b", "right now"),
        (@"\batm\b", "at the moment"),
        (@"\bbrb\b", "I'll be right back"),
        (@"\bbbl\b", "I'll be back later"),
        (@"\bgtg\b|\bg2g\b", "I have to go"),
        (@"\bttyl\b", "talk to you later"),
        (@"\bcya\b|\bcyall\b", "see you"),
        (@"\bomw\b", "I'm on my way"),
        (@"\bafk\b", "away from the computer"),
        (@"\bwyd\b", "what are you doing"),
        (@"\bwbu\b|\bhbu\b", "what about you"),
        (@"\bhmu\b", "message me"),
        (@"\blmk\b", "let me know"),
        (@"\bnvm\b", "never mind"),
        (@"\bmb\b", "my fault, sorry"),
        (@"\bnp\b", "no problem"),
        (@"\bnw\b", "no worries"),
        (@"\btysm\b|\btyvm\b", "thank you so much"),
        (@"\bty\b|\bthx\b|\bthanx\b", "thank you"),
        (@"\byw\b", "you're welcome"),
        (@"\bpls\b|\bplz\b", "please"),
        (@"\bsry\b|\bsrry\b", "sorry"),
        (@"\bbtw\b", "by the way"),
        (@"\bfyi\b", "for your information"),
        (@"\biirc\b", "if I remember correctly"),
        (@"\bafaik\b", "as far as I know"),
        (@"\biykyk\b", "if you know, you know"),
        (@"\bikr\b", "I know, right"),
        (@"\bsmh\b", "shaking my head"),
        (@"\bffs\b", "for goodness sake"),
        (@"\bwtf\b|\bwth\b", "what the heck"),
        (@"\bomg\b|\bomfg\b", "oh my god"),
        (@"\blmao\b|\blmfao\b|\brofl\b|\bkekw\b|\blul\b", "haha"),
        (@"\blol\b", "haha"),
        (@"\bwdym\b|\bwym\b", "what do you mean"),
        (@"\brdy\b", "ready"),
        (@"\btmrw\b|\btmr\b", "tomorrow"),
        (@"\btonite\b", "tonight"),
        (@"\byday\b", "yesterday"),
        (@"\bmins\b", "minutes"),
        (@"\bsecs\b", "seconds"),
        (@"\bmsg\b", "message"),
        (@"\bdms?\b", "direct message"),
        (@"\bvc\b", "voice chat"),
        (@"\birl\b", "in real life"),
        (@"\bppl\b", "people"),
        (@"\bsth\b|\bsmth\b|\bsmthn\b", "something"),
        (@"\babt\b", "about"),
        (@"\bbc\b|\bbcs\b|\bcuz\b|\bcoz\b|\bcos\b", "because"),
        (@"\btho\b", "though"),
        (@"\bthru\b", "through"),
        (@"\bprolly\b", "probably"),
        (@"\bdef\b|\bdefo\b", "definitely"),
        (@"\bobv\b|\bobvs\b", "obviously"),
        (@"\besp\b", "especially"),
        (@"\basap\b", "as soon as possible"),
        (@"\btldr\b|\btl;dr\b", "in short"),
        (@"\bfomo\b", "fear of missing out"),
        (@"\bfam\b", "friends"),
        (@"\bu\b", "you"),
        (@"\bur\b", "your"),
        (@"\br\b", "are"),
        (@"\bpl\b", "please"),
        (@"\byall\b|\by'all\b", "you all"),

        // Casual American spoken contractions
        (@"\bgonna\b", "going to"),
        (@"\bwanna\b", "want to"),
        (@"\bgotta\b", "have to"),
        (@"\bfinna\b", "about to"),
        (@"\btryna\b", "trying to"),
        (@"\blemme\b", "let me"),
        (@"\bgimme\b", "give me"),
        (@"\bdunno\b", "don't know"),
        (@"\bkinda\b", "kind of"),
        (@"\bsorta\b", "sort of"),
        (@"\boutta\b", "out of"),
        (@"\bwhatcha\b", "what are you"),
        (@"\bshoulda\b", "should have"),
        (@"\bcoulda\b", "could have"),
        (@"\bwoulda\b", "would have"),
        (@"\baight\b|\bight\b", "alright"),
        (@"\bsup\b|\bwassup\b|\bwhassup\b|\bwsup\b", "what's up"),
        (@"\bnah\b|\bnaw\b", "no"),
        (@"\bnope\b", "no"),
        (@"\byep\b|\byup\b|\byea\b", "yes"),

        // American Gen-Z / Discord / Twitch slang
        (@"\bfr\b", "seriously"),
        (@"\bdeadass\b", "seriously"),
        (@"\blowkey\b", "honestly a bit"),
        (@"\bhighkey\b", "really"),
        (@"\bsus\b", "suspicious"),
        (@"\bbussin\b", "amazing"),
        (@"\bgoated\b", "the very best"),
        (@"\bgoat\b", "the greatest"),
        (@"\bbanger\b", "awesome hit"),
        (@"\bbased\b", "respectably honest"),
        (@"\bcringe\b", "embarrassing"),
        (@"\bsalty\b", "bitter and annoyed"),
        (@"\bhella\b", "super"),
        (@"\bvibing\b|\bvibin\b", "chilling and enjoying the vibe"),
        (@"\bchillin\b", "chilling"),
        (@"\btrippin\b|\btripping\b", "acting crazy"),
        (@"\bbuggin\b|\bbugging\b", "freaking out"),
        (@"\bflexing\b|\bflexin\b", "showing off"),
        (@"\byapping\b|\byappin\b", "talking nonstop"),
        (@"\bglazing\b|\bglazin\b", "overpraising"),
        (@"\bcapping\b|\bcappin\b", "lying"),
        (@"\bghosted\b", "completely ignored"),
        (@"\brizz\b", "charisma"),
        (@"\bsheesh\b", "wow"),
        (@"\boof\b", "ouch"),
        (@"\bpog\b|\bpoggers\b", "awesome"),
        (@"\bcopium\b", "wishful thinking"),
        (@"\bbruh\b|\bbro\b|\bdawg\b", "man"),
        (@"\bbestie\b", "best friend"),
        (@"\byeet\b", "throw away"),
        (@"\bvalid\b", "fair and reasonable"),

        // Gaming terms & shorthand
        (@"\bggwp\b", "good game, well played"),
        (@"\bgg\b", "good game"),
        (@"\bwp\b", "well played"),
        (@"\bnt\b", "nice try"),
        (@"\bglhf\b", "good luck and have fun"),
        (@"\bgl\b", "good luck"),
        (@"\bhf\b", "have fun"),
        (@"\bez\b", "easy"),
        (@"\binting\b", "feeding intentionally"),
        (@"\bgriefing\b", "ruining the match"),
        (@"\bsmurfing\b", "playing on a lower-rank account"),
        (@"\bwhiffed\b", "missed completely"),
        (@"\bclutched\b", "won a tough round alone"),
        (@"\btilted\b", "frustrated and angry"),
        (@"\btryhard\b", "sweaty try-hard player"),
        (@"\bult\b", "ultimate ability"),
        (@"\bcd\b", "cooldown"),
        (@"\brez\b", "revive"),
        (@"\bdiff\b", "skill gap"),
        (@"\bop\b", "overpowered"),
        (@"\bnerfed\b", "weakened"),
        (@"\bbuffed\b", "strengthened"),
        (@"\bobby\b", "obstacle course"),
        (@"\btycoon\b", "tycoon game")
    ]);

    private static readonly Regex StandaloneBetRegex = new(
        @"(?i)(?:^|(?<=[\s,!.?]))bet(?=$|[!,.\s?])",
        RegexOptions.Compiled);

    // Russian / CIS chat abbreviations & gaming slang
    private static readonly ReplacementRule[] RussianRules = CompileRules(
    [
        (@"(?<=^|\s)го\s+в\s+игру(?=$|[\s,.!?])", "давай поиграем"),
        (@"(?<=^|\s)го\s+катку(?=$|[\s,.!?])", "давай сыграем матч"),
        (@"(?<=^|\s)го\s+в\s+", "давай поиграем в "),
        (@"(?<=^|\s)погнали\s+в\s+", "давай поиграем в "),
        (@"(?<=^|\s)го(?=$|[\s,.!?])", "давай"),
        (@"(?<=^|\s)ку(?=$|[\s,.!?])", "привет"),
        (@"(?<=^|\s)прив(?=$|[\s,.!?])", "привет"),
        (@"(?<=^|\s)чд(?=$|[\s,.!?])", "что делаешь"),
        (@"(?<=^|\s)кд(?=$|[\s,.!?])", "как дела"),
        (@"(?<=^|\s)хз(?=$|[\s,.!?])", "не знаю"),
        (@"(?<=^|\s)мб(?=$|[\s,.!?])", "может быть"),
        (@"(?<=^|\s)щас?(?=$|[\s,.!?])", "сейчас"),
        (@"(?<=^|\s)крч(?=$|[\s,.!?])", "короче"),
        (@"(?<=^|\s)кста(?=$|[\s,.!?])", "кстати"),
        (@"(?<=^|\s)спс(?=$|[\s,.!?])", "спасибо"),
        (@"(?<=^|\s)пж(?=$|[\s,.!?])", "пожалуйста"),
        (@"(?<=^|\s)плиз(?=$|[\s,.!?])", "пожалуйста"),
        (@"(?<=^|\s)пон(?=$|[\s,.!?])", "понял"),
        (@"(?<=^|\s)норм(?=$|[\s,.!?])", "нормально"),
        (@"(?<=^|\s)чел(?=$|[\s,.!?])", "парень"),
        (@"(?<=^|\s)жиза(?=$|[\s,.!?])", "очень жизненно"),
        (@"(?<=^|\s)имба(?=$|[\s,.!?])", "слишком сильный"),
        (@"(?<=^|\s)тильтанул(?=$|[\s,.!?])", "сильно расстроился"),
        (@"(?<=^|\s)заруинил(?=$|[\s,.!?])", "испортил игру"),
        (@"(?<=^|\s)изи(?=$|[\s,.!?])", "очень легко"),
        (@"(?<=^|\s)афк(?=$|[\s,.!?])", "отошёл от компьютера"),
        (@"(?<=^|\s)бб(?=$|[\s,.!?])", "пока"),
        (@"(?<=^|\s)гг(?=$|[\s,.!?])", "хорошая игра"),
        (@"(?<=^|\s)ток(?=$|[\s,.!?])", "только"),
        (@"(?<=^|\s)всм(?=$|[\s,.!?])", "в смысле"),
        (@"(?<=^|\s)ч[еёо](?=$|[\s,.!?])", "что")
    ]);

    // Ukrainian chat abbreviations & gaming slang
    private static readonly ReplacementRule[] UkrainianRules = CompileRules(
    [
        (@"(?<=^|\s)го\s+в\s+гру(?=$|[\s,.!?])", "давай пограємо"),
        (@"(?<=^|\s)го\s+катку(?=$|[\s,.!?])", "давай зіграємо матч"),
        (@"(?<=^|\s)го\s+в\s+", "давай пограємо в "),
        (@"(?<=^|\s)погнали\s+в\s+", "давай пограємо в "),
        (@"(?<=^|\s)го(?=$|[\s,.!?])", "давай"),
        (@"(?<=^|\s)прів(?=$|[\s,.!?])", "привіт"),
        (@"(?<=^|\s)ку(?=$|[\s,.!?])", "привіт"),
        (@"(?<=^|\s)шо(?=$|[\s,.!?])", "що"),
        (@"(?<=^|\s)чд(?=$|[\s,.!?])", "що робиш"),
        (@"(?<=^|\s)кд(?=$|[\s,.!?])", "як справи"),
        (@"(?<=^|\s)хз(?=$|[\s,.!?])", "не знаю"),
        (@"(?<=^|\s)мб(?=$|[\s,.!?])", "можливо"),
        (@"(?<=^|\s)щас?(?=$|[\s,.!?])", "зараз"),
        (@"(?<=^|\s)крч(?=$|[\s,.!?])", "коротше"),
        (@"(?<=^|\s)кста(?=$|[\s,.!?])", "до речі"),
        (@"(?<=^|\s)дяк(?=$|[\s,.!?])", "дякую"),
        (@"(?<=^|\s)спс(?=$|[\s,.!?])", "дякую"),
        (@"(?<=^|\s)будл(?=$|[\s,.!?])", "будь ласка"),
        (@"(?<=^|\s)пж(?=$|[\s,.!?])", "будь ласка"),
        (@"(?<=^|\s)пон(?=$|[\s,.!?])", "зрозумів"),
        (@"(?<=^|\s)норм(?=$|[\s,.!?])", "нормально"),
        (@"(?<=^|\s)чел(?=$|[\s,.!?])", "хлопець"),
        (@"(?<=^|\s)ізі(?=$|[\s,.!?])", "дуже легко"),
        (@"(?<=^|\s)афк(?=$|[\s,.!?])", "відійшов від комп'ютера"),
        (@"(?<=^|\s)бб(?=$|[\s,.!?])", "бувай"),
        (@"(?<=^|\s)гг(?=$|[\s,.!?])", "гарна гра"),
        (@"(?<=^|\s)всм(?=$|[\s,.!?])", "в сенсі")
    ]);

    /// <summary>
    /// Normalizes slang, abbreviations, and game/platform proper nouns before neural MT.
    /// Canonical game names (e.g. Roblox, Minecraft, CS2) are protected from mangling by TokenProtector.
    /// </summary>
    public static string NormalizeForNeuralMt(
        string maskedText,
        string sourceLangCode,
        TranslationStyle style,
        bool enabled = true)
    {
        if (string.IsNullOrWhiteSpace(maskedText))
            return maskedText;

        var lang = sourceLangCode.Trim().ToLowerInvariant();
        var result = maskedText;

        // Always normalize Russian game/platform names so "роблокс" never turns into "robots", even in Literal mode
        if (lang is "ru" or "uk")
        {
            foreach (var rule in RussianGameNameRules)
                result = rule.Pattern.Replace(result, rule.Replacement);
        }

        if (!enabled || style == TranslationStyle.Literal)
            return result;

        if (lang == "en")
            return NormalizeEnglish(result);

        if (lang == "ru")
            return NormalizeRussian(result);

        if (lang == "uk")
            return NormalizeUkrainian(result);

        return result;
    }

    public static string NormalizeEnglish(string input)
    {
        var result = input;

        foreach (var rule in EnglishPhraseRules)
            result = rule.Pattern.Replace(result, rule.Replacement);

        result = StandaloneBetRegex.Replace(result, match =>
        {
            var idx = match.Index;
            var before = idx > 0 ? result[..idx].TrimEnd() : string.Empty;
            var isVerbUse = before.EndsWith("i", StringComparison.OrdinalIgnoreCase) ||
                            before.EndsWith("a", StringComparison.OrdinalIgnoreCase) ||
                            before.EndsWith("the", StringComparison.OrdinalIgnoreCase) ||
                            before.EndsWith("to", StringComparison.OrdinalIgnoreCase) ||
                            before.EndsWith("my", StringComparison.OrdinalIgnoreCase);
            return isVerbUse ? match.Value : "deal, sounds good";
        });

        foreach (var rule in EnglishTokenRules)
            result = rule.Pattern.Replace(result, rule.Replacement);

        return result;
    }

    public static string NormalizeRussian(string input)
    {
        var result = input;
        foreach (var rule in RussianGameNameRules)
            result = rule.Pattern.Replace(result, rule.Replacement);
        foreach (var rule in RussianRules)
            result = rule.Pattern.Replace(result, rule.Replacement);
        return result;
    }

    public static string NormalizeUkrainian(string input)
    {
        var result = input;
        foreach (var rule in RussianGameNameRules)
            result = rule.Pattern.Replace(result, rule.Replacement);
        foreach (var rule in UkrainianRules)
            result = rule.Pattern.Replace(result, rule.Replacement);
        return result;
    }

    // English -> American texting slang & abbreviations (applied on target English output when enabled)
    private static readonly ReplacementRule[] EnglishSlangOutputPhraseRules = CompileRules(
    [
        (@"\bwhat\s+are\s+you\s+doing\s+(?:right\s+)?now\b", "wyd rn"),
        (@"\bwhat\s+are\s+you\s+doing\b", "wyd"),
        (@"\bwhat\s+about\s+you\b", "wbu"),
        (@"\bhow\s+are\s+you\b", "hru"),
        (@"\b(?:I\s+don't|I\s+do\s+not)\s+know\b", "idk"),
        (@"\b(?:I\s+don't|I\s+do\s+not)\s+care\b", "idc"),
        (@"\bto\s+be\s+honest\b|\bhonestly\s+speaking\b", "tbh"),
        (@"\bnot\s+going\s+to\s+lie\b|\bnot\s+gonna\s+lie\b", "ngl"),
        (@"\bto\s+be\s+fair\b", "tbf"),
        (@"\bin\s+my\s+opinion\b", "imo"),
        (@"\bright\s+now\b|\bat\s+the\s+moment\b", "rn"),
        (@"\b(?:I\s+will|I'll)\s+be\s+right\s+back\b|\bbe\s+right\s+back\b", "brb"),
        (@"\b(?:I\s+will|I'll)\s+be\s+back\s+soon\b|\bcoming\s+right\s+back\b", "brb"),
        (@"\bstep\s+away\s+from\s+the\s+computer\b|\baway\s+from\s+the\s+computer\b|\baway\s+from\s+keyboard\b", "afk"),
        (@"\b(?:I'm|I\s+am)\s+on\s+my\s+way\b|\bon\s+my\s+way\b", "omw"),
        (@"\b(?:I\s+have|I've\s+got|I\s+got)\s+to\s+go\b|\bgot\s+to\s+go\b", "gtg"),
        (@"\btalk\s+to\s+you\s+later\b", "ttyl"),
        (@"\bsee\s+you\s+later\b|\bsee\s+you\b", "cya"),
        (@"\blet\s+me\s+know\b", "lmk"),
        (@"\bmessage\s+me\b|\btext\s+me\b|\bwrite\s+to\s+me\b|\bhit\s+me\s+up\b", "hmu"),
        (@"\bnever\s+mind\b", "nvm"),
        (@"\bsorry,?\s+my\s+fault\b|\bmy\s+fault\b|\bmy\s+bad\b", "mb"),
        (@"\bno\s+problem\b|\bno\s+problems\b", "np"),
        (@"\bno\s+worries\b", "nw"),
        (@"\bthank\s+you\s+so\s+much\b|\bthank\s+you\s+very\s+much\b|\bthanks\s+a\s+lot\b", "tysm"),
        (@"\bthank\s+you\b|\bthanks\b", "thx"),
        (@"\byou're\s+welcome\b|\byou\s+are\s+welcome\b", "yw"),
        (@"\bby\s+the\s+way\b", "btw"),
        (@"\bfor\s+your\s+information\b", "fyi"),
        (@"\bif\s+I\s+remember\s+correctly\b", "iirc"),
        (@"\bas\s+far\s+as\s+I\s+know\b", "afaik"),
        (@"\bwhat\s+do\s+you\s+mean\b", "wdym"),
        (@"\bas\s+soon\s+as\s+possible\b", "asap"),
        (@"\bvoice\s+chat\b", "vc"),
        (@"\bdirect\s+message\b|\bprivate\s+message\b", "dm"),
        (@"\bin\s+real\s+life\b", "irl"),
        (@"\bgood\s+game,?\s+well\s+played\b", "ggwp"),
        (@"\bgood\s+game\b", "gg"),
        (@"\bwell\s+played\b", "wp"),
        (@"\bnice\s+try\b", "nt"),
        (@"\bgood\s+luck\s+and\s+have\s+fun\b|\bgood\s+luck,?\s+have\s+fun\b", "glhf"),
        (@"\bgood\s+luck\b", "gl"),
        (@"\bhave\s+fun\b", "hf"),
        (@"\bwe(?:'re|\s+are)\s+in\s+big\s+trouble\b|\bwe(?:'re|\s+are)\s+doomed\b|\bwe\s+are\s+screwed\b", "we're cooked"),
        (@"\bI(?:'m|\s+am)\s+in\s+big\s+trouble\b|\bI(?:'m|\s+am)\s+doomed\b", "i'm cooked"),
        (@"\bvery\s+easy\b|\bso\s+easy\b|\bsuper\s+easy\b|\breally\s+easy\b", "ez"),
        (@"\beasy\s+victory\b|\beasy\s+win\b", "ez clap"),
        (@"\blet's\s+play\b|\blet\s+us\s+play\b", "let's hop on"),
        (@"\bwe\s+can\s+play\s+a\s+game\b|\bplay\s+a\s+match\b", "queue a game"),
        (@"\bhey,?\s+guy\b|\bhey,?\s+man\b|\bhello,?\s+bro\b|\bhello,?\s+guy\b", "yo bro"),
        (@"\bhello\b", "yo"),
        (@"\bokay,?\s+deal\b|\balright,?\s+deal\b|\bsounds\s+good\b", "aight bet"),
        (@"\bfor\s+real\b", "fr"),
        (@"\bno\s+lie\b|\bseriously\b", "no cap"),
        (@"\bgoing\s+to\b", "gonna"),
        (@"\bwant\s+to\b", "wanna"),
        (@"\bhave\s+to\b", "gotta"),
        (@"\btrying\s+to\b", "tryna"),
        (@"\blet\s+me\b", "lemme"),
        (@"\bgive\s+me\b", "gimme"),
        (@"\bkind\s+of\b", "kinda"),
        (@"\bsort\s+of\b", "sorta"),
        (@"\ba\s+second\b", "a sec"),
        (@"\ball\s+right\b|\balright\b", "aight"),
        (@"\bwhat\s+are\s+we\s+playing\b", "what we playing")
    ]);

    private static readonly ReplacementRule[] EnglishSlangOutputTokenRules = CompileRules(
    [
        (@"\bhonestly\b", "ngl"),
        (@"\bsuspicious\b", "sus"),
        (@"\bprobably\b", "prolly"),
        (@"\bdefinitely\b", "def"),
        (@"\bobviously\b", "obv"),
        (@"\bbecause\b", "cuz"),
        (@"\bthough\b", "tho"),
        (@"\bplease\b", "pls"),
        (@"\bsorry\b", "sry"),
        (@"\bready\b", "rdy"),
        (@"\btomorrow\b", "tmrw"),
        (@"\bpeople\b", "ppl"),
        (@"\bsomething\b", "smth"),
        (@"\babout\b", "abt"),
        (@"\bminutes\b", "mins"),
        (@"\bseconds\b", "secs"),
        (@"\bawesome\b|\bamazing\b", "fire"),
        (@"\bmediocre\b", "mid"),
        (@"\bembarrassing\b", "cringe"),
        (@"\byour\b", "ur"),
        (@"\byou\b", "u")
    ]);

    /// <summary>
    /// Converts clean translated English into authentic American chat slang and abbreviations
    /// (e.g. "what are you doing right now" -> "wyd rn", "thank you" -> "thx").
    /// Run BEFORE TokenProtector.Restore so URLs, mentions, emojis, and game names are untouched.
    /// </summary>
    public static string StylizeEnglishToSlang(string maskedEnglish)
    {
        if (string.IsNullOrWhiteSpace(maskedEnglish))
            return maskedEnglish;

        var result = maskedEnglish;
        foreach (var rule in EnglishSlangOutputPhraseRules)
            result = rule.Pattern.Replace(result, rule.Replacement);
        foreach (var rule in EnglishSlangOutputTokenRules)
            result = rule.Pattern.Replace(result, rule.Replacement);

        // Clean up minor double spaces or punctuation artifacts
        result = Regex.Replace(result, @"\s{2,}", " ").Trim();
        return result;
    }

    private static ReplacementRule[] CompileRules((string Pattern, string Replacement)[] raw) =>
        raw.Select(r => new ReplacementRule(
            new Regex(r.Pattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            r.Replacement)).ToArray();
}
