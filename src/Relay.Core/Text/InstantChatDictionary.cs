namespace Relay.Core.Text;

/// <summary>
/// Zero-latency (<1 ms, 0 MB model RAM) exact phrase fast-path for high-frequency
/// Discord, Roblox, Steam, and gaming chat messages in Russian <-> English.
/// Any longer or custom message falls straight through to neural ONNX / cloud engines.
/// </summary>
public static class InstantChatDictionary
{
    private static readonly Dictionary<string, (string Standard, string UsSlang)> RuToEn = new(StringComparer.OrdinalIgnoreCase)
    {
        ["привет"] = ("Hey", "yo"),
        ["прив"] = ("Hey", "yo"),
        ["ку"] = ("Hey", "yo"),
        ["привет всем"] = ("Hey everyone", "yo everyone"),
        ["как дела"] = ("How are you?", "hru?"),
        ["как дела?"] = ("How are you?", "hru?"),
        ["кд"] = ("How are you?", "hru?"),
        ["кд?"] = ("How are you?", "hru?"),
        ["что делаешь"] = ("What are you doing?", "wyd?"),
        ["что делаешь?"] = ("What are you doing?", "wyd?"),
        ["что ты делаешь"] = ("What are you doing?", "wyd?"),
        ["что ты делаешь?"] = ("What are you doing?", "wyd?"),
        ["чд"] = ("What are you doing?", "wyd rn?"),
        ["чд?"] = ("What are you doing?", "wyd rn?"),
        ["го"] = ("Let's go", "let's go"),
        ["погнали"] = ("Let's go!", "lfg!"),
        ["го играть"] = ("Let's play", "wanna hop on?"),
        ["го катку"] = ("Let's play a match", "wanna queue a game?"),
        ["го в роблокс"] = ("Let's play Roblox", "hop on Roblox"),
        ["пошли в роблокс"] = ("Let's play Roblox", "hop on Roblox"),
        ["го в майнкрафт"] = ("Let's play Minecraft", "hop on Minecraft"),
        ["го в кс"] = ("Let's play CS2", "hop on CS2"),
        ["го в кс2"] = ("Let's play CS2", "hop on CS2"),
        ["го в валорант"] = ("Let's play Valorant", "hop on Valorant"),
        ["го в доту"] = ("Let's play Dota 2", "hop on Dota 2"),
        ["го в фортнайт"] = ("Let's play Fortnite", "hop on Fortnite"),
        ["го в войс"] = ("Join voice chat", "hop in vc"),
        ["заходи в войс"] = ("Join voice chat", "hop in vc"),
        ["не знаю"] = ("I don't know", "idk"),
        ["хз"] = ("I don't know", "idk"),
        ["мне всё равно"] = ("I don't care", "idc"),
        ["мне все равно"] = ("I don't care", "idc"),
        ["подожди"] = ("Wait a second", "wait a sec"),
        ["подожди секунду"] = ("Wait a second", "wait a sec"),
        ["сек"] = ("One second", "1 sec"),
        ["ща"] = ("Right now", "rn"),
        ["щас"] = ("Right now", "rn"),
        ["скоро вернусь"] = ("I'll be right back", "brb"),
        ["я отойду"] = ("I'll be right back", "brb afk"),
        ["афк"] = ("Away from keyboard", "afk"),
        ["я афк"] = ("I'm away from keyboard", "afk"),
        ["я иду"] = ("I'm on my way", "omw"),
        ["уже иду"] = ("I'm on my way", "omw"),
        ["спасибо"] = ("Thank you", "thx"),
        ["спс"] = ("Thanks", "thx"),
        ["большое спасибо"] = ("Thank you so much", "tysm"),
        ["пожалуйста"] = ("Please", "pls"),
        ["пж"] = ("Please", "pls"),
        ["не за что"] = ("You're welcome", "np"),
        ["без проблем"] = ("No problem", "np"),
        ["извини"] = ("Sorry", "sry"),
        ["прости"] = ("Sorry", "sry"),
        ["моя вина"] = ("My bad", "mb"),
        ["забей"] = ("Never mind", "nvm"),
        ["ладно"] = ("Alright", "aight"),
        ["ок"] = ("Okay", "ok"),
        ["понял"] = ("Got it", "got it"),
        ["пон"] = ("Got it", "got it"),
        ["договорились"] = ("Deal, sounds good", "aight bet"),
        ["хорошая игра"] = ("Good game", "gg"),
        ["гг"] = ("Good game", "gg"),
        ["отличная игра"] = ("Good game, well played", "ggwp"),
        ["удачи"] = ("Good luck", "gl"),
        ["удачи и веселья"] = ("Good luck, have fun", "glhf"),
        ["хорошая попытка"] = ("Nice try", "nt"),
        ["изи"] = ("Easy", "ez"),
        ["очень легко"] = ("Very easy", "ez"),
        ["пока"] = ("See you", "cya"),
        ["бб"] = ("See you", "cya"),
        ["до завтра"] = ("See you tomorrow", "cya tmrw"),
        ["увидимся завтра"] = ("See you tomorrow", "cya tmrw"),
        ["мне пора"] = ("I have to go", "gtg"),
        ["мне пора идти"] = ("I have to go", "gtg"),
        ["напиши мне"] = ("Message me", "hmu"),
        ["дай знать"] = ("Let me know", "lmk"),
        ["ты готов"] = ("Are you ready?", "u rdy?"),
        ["ты готов?"] = ("Are you ready?", "u rdy?"),
        ["я готов"] = ("I'm ready", "im rdy"),
        ["да"] = ("Yes", "yep"),
        ["нет"] = ("No", "nah"),
        ["норм"] = ("It's fine", "all good"),
        ["нормально"] = ("All good", "all good"),
        ["жиза"] = ("So relatable", "so real"),
        ["кринж"] = ("Cringe", "cringe"),
        ["нам конец"] = ("We're doomed", "we're cooked"),
        ["серьёзно"] = ("Seriously", "fr"),
        ["серьезно"] = ("Seriously", "fr"),
        ["без шуток"] = ("Seriously, no lie", "no cap")
    };

    private static readonly Dictionary<string, string> EnToRu = new(StringComparer.OrdinalIgnoreCase)
    {
        ["wyd"] = "Что делаешь?",
        ["wyd?"] = "Что делаешь?",
        ["wyd rn"] = "Что делаешь прямо сейчас?",
        ["wyd rn?"] = "Что делаешь прямо сейчас?",
        ["wbu"] = "А ты?",
        ["wbu?"] = "А ты?",
        ["hbu"] = "А как насчёт тебя?",
        ["hru"] = "Как дела?",
        ["hru?"] = "Как дела?",
        ["idk"] = "Не знаю",
        ["idc"] = "Мне всё равно",
        ["tbh"] = "Честно говоря",
        ["ngl"] = "Честно говоря",
        ["fr"] = "Серьёзно",
        ["fr fr"] = "Реально, без шуток",
        ["no cap"] = "Без шуток, серьёзно",
        ["cap"] = "Враньё",
        ["bet"] = "Договорились",
        ["aight bet"] = "Ладно, договорились",
        ["aight"] = "Ладно",
        ["brb"] = "Скоро вернусь",
        ["afk"] = "Отошёл от компа",
        ["brb afk"] = "Отойду ненадолго, скоро вернусь",
        ["omw"] = "Уже иду",
        ["gtg"] = "Мне пора",
        ["g2g"] = "Мне пора",
        ["ttyl"] = "Поговорим позже",
        ["cya"] = "Пока, увидимся",
        ["cya tmrw"] = "Увидимся завтра",
        ["lmk"] = "Дай мне знать",
        ["hmu"] = "Напиши мне",
        ["nvm"] = "Забей, неважно",
        ["mb"] = "Извини, моя вина",
        ["my bad"] = "Извини, моя вина",
        ["np"] = "Без проблем",
        ["nw"] = "Не переживай",
        ["ty"] = "Спасибо",
        ["thx"] = "Спасибо",
        ["tysm"] = "Огромное спасибо",
        ["yw"] = "Не за что",
        ["pls"] = "Пожалуйста",
        ["sry"] = "Извини",
        ["gg"] = "Хорошая игра",
        ["wp"] = "Отлично сыграно",
        ["ggwp"] = "Хорошая игра, отлично сыграно",
        ["nt"] = "Хорошая попытка",
        ["gl"] = "Удачи",
        ["glhf"] = "Удачи и приятной игры",
        ["ez"] = "Изи (очень легко)",
        ["ez clap"] = "Лёгкая победа",
        ["lfg"] = "Погнали!",
        ["sus"] = "Подозрительно",
        ["we're cooked"] = "Нам конец",
        ["were cooked"] = "Нам конец",
        ["im cooked"] = "Мне конец",
        ["i'm cooked"] = "Мне конец",
        ["skill issue"] = "Не хватает скилла",
        ["touch grass"] = "Выйди на улицу проветриться",
        ["hop on"] = "Заходи в игру",
        ["hop on roblox"] = "Заходи в Roblox",
        ["hop in vc"] = "Заходи в войс",
        ["u rdy"] = "Ты готов?",
        ["u rdy?"] = "Ты готов?",
        ["im rdy"] = "Я готов",
        ["wdym"] = "Что ты имеешь в виду?",
        ["wdym?"] = "Что ты имеешь в виду?"
    };

    public static bool TryTranslate(
        string text,
        string sourceLang,
        string targetLang,
        bool useEnglishSlangOutput,
        out string translated)
    {
        translated = string.Empty;
        var key = text.Trim();
        if (key.Length == 0 || key.Length > 48)
            return false;

        if (sourceLang == "ru" && targetLang == "en" && RuToEn.TryGetValue(key, out var pair))
        {
            translated = useEnglishSlangOutput ? pair.UsSlang : pair.Standard;
            return true;
        }

        if (sourceLang == "en" && targetLang == "ru" && EnToRu.TryGetValue(key, out var ru))
        {
            translated = ru;
            return true;
        }

        return false;
    }
}
