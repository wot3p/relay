using System.Windows;
using Relay.Core.Models;

namespace Relay.App.Services;

public static class LocalizationManager
{
    private const string LocalizationDictionaryTag = "Localization/Strings.";

    public static AppUiLanguage CurrentLanguage { get; private set; } = AppUiLanguage.English;
    public static bool IsRussian => CurrentLanguage == AppUiLanguage.Russian;

    public static event Action? LanguageChanged;

    public static void ApplyLanguage(AppUiLanguage language)
    {
        CurrentLanguage = language;
        LanguageCatalog.UseRussianDisplayNames = language == AppUiLanguage.Russian;

        var app = Application.Current;
        if (app != null)
        {
            var uriString = language == AppUiLanguage.Russian
                ? "Localization/Strings.ru.xaml"
                : "Localization/Strings.en.xaml";

            var merged = app.Resources.MergedDictionaries;
            var existingIndex = -1;
            for (int i = 0; i < merged.Count; i++)
            {
                if (merged[i].Source?.OriginalString.Contains(LocalizationDictionaryTag, StringComparison.OrdinalIgnoreCase) == true)
                {
                    existingIndex = i;
                    break;
                }
            }

            var nextDict = new ResourceDictionary { Source = new Uri(uriString, UriKind.Relative) };
            if (existingIndex >= 0)
                merged[existingIndex] = nextDict;
            else
                merged.Add(nextDict);
        }

        LanguageChanged?.Invoke();
    }

    public static string Pick(string en, string ru) => IsRussian ? ru : en;

    public static string ProviderDisplayName(TranslationProviderKind provider) => provider switch
    {
        TranslationProviderKind.LocalMarianOnnx => Pick("Local MarianMT (ONNX)", "Локальный MarianMT (ONNX)"),
        TranslationProviderKind.MyMemoryFreeOnline => Pick("Fast Online (Free)", "Быстрый онлайн (бесплатно)"),
        TranslationProviderKind.Gemini => "Gemini API",
        TranslationProviderKind.OpenAi => "OpenAI API",
        TranslationProviderKind.DeepL => "DeepL API",
        TranslationProviderKind.GoogleCloud => "Google Cloud Translation",
        _ => provider.ToString()
    };

    public static string LocalModelDisplayName(string sourceCode, string targetCode, string fallback)
    {
        if (!IsRussian) return fallback;
        var src = LanguageCatalog.FindOrDefault(sourceCode).LocalizedName;
        var tgt = LanguageCatalog.FindOrDefault(targetCode).LocalizedName;
        return $"{src} → {tgt}";
    }

    public static string FormatEngineStatus(
        TranslationProviderKind kind,
        ProviderStatus status,
        int installedLocalCount,
        int loadedOnnxCount,
        string geminiModel,
        string openAiModel)
    {
        if (!IsRussian)
            return status.StatusSummary;

        return kind switch
        {
            TranslationProviderKind.LocalMarianOnnx => installedLocalCount > 0
                ? $"Установлено локальных пар: {installedLocalCount} (в RAM: {loadedOnnxCount}) · Готов офлайн"
                : "Локальные модели ещё не скачаны · Откройте Настройки → Движок перевода",
            TranslationProviderKind.MyMemoryFreeOnline => status.IsReady
                ? "Быстрый онлайн (~200 мс, без API-ключа) · Все языки"
                : "Включите «Разрешить облачные и сетевые провайдеры» в Приватности",
            TranslationProviderKind.Gemini => status.IsReady
                ? $"Настроено ({geminiModel}) · Полная точность стилей и сленга"
                : "Нужен API-ключ · Добавьте ключ в Настройках",
            TranslationProviderKind.OpenAi => status.IsReady
                ? $"Настроено ({openAiModel}) · Полная точность стилей и сленга"
                : "Нужен API-ключ · Добавьте ключ в Настройках",
            TranslationProviderKind.DeepL => status.IsReady
                ? "Настроено · Высокоточный нейроперевод DeepL"
                : "Нужен API-ключ · Добавьте ключ DeepL Free или Pro в Настройках",
            TranslationProviderKind.GoogleCloud => status.IsReady
                ? "Настроено (v2 REST API) · Более 100 языков"
                : "Нужен API-ключ · Добавьте ключ Google Cloud в Настройках",
            _ => status.StatusSummary
        };
    }

    public static string FormatCacheCount(int count)
    {
        if (!IsRussian)
            return count == 1 ? "1 item" : $"{count} items";

        var mod10 = count % 10;
        var mod100 = count % 100;
        if (mod10 == 1 && mod100 != 11) return $"{count} запись";
        if (mod10 is >= 2 and <= 4 && (mod100 < 12 || mod100 > 14)) return $"{count} записи";
        return $"{count} записей";
    }

    public static string StyleName(TranslationStyle style) => style switch
    {
        TranslationStyle.Natural => Pick("Natural", "Естественный"),
        TranslationStyle.Casual => Pick("Casual", "Разговорный"),
        TranslationStyle.Gaming => Pick("Gaming", "Игровой"),
        TranslationStyle.Professional => Pick("Professional", "Деловой"),
        TranslationStyle.Literal => Pick("Literal", "Точный"),
        _ => style.ToString()
    };

    public static string StyleDescription(TranslationStyle style) => style switch
    {
        TranslationStyle.Natural => Pick(
            "Everyday natural phrasing preserving tone and intent.",
            "Естественная повседневная речь с сохранением смысла и тона."),
        TranslationStyle.Casual => Pick(
            "Relaxed, conversational messaging for friends and group chats.",
            "Лёгкий разговорный стиль для общения с друзьями и чатов."),
        TranslationStyle.Gaming => Pick(
            "Gaming slang, callouts, and multiplayer terminology.",
            "Игровой сленг, коллауты и терминология онлайн-игр."),
        TranslationStyle.Professional => Pick(
            "Clear, polite wording suitable for work and business chats.",
            "Вежливая и чёткая формулировка для рабочих и деловых переписок."),
        TranslationStyle.Literal => Pick(
            "Close, faithful wording with minimal paraphrasing.",
            "Максимально близкий перевод без вольной переформулировки."),
        _ => string.Empty
    };

    public static (string Title, string Description) HotkeyMeta(HotkeyAction action) => action switch
    {
        HotkeyAction.TranslateSelection => (
            Pick("Translate selection", "Перевести выделенный текст"),
            Pick("Translate highlighted incoming text in the floating overlay.", "Переводит выделенное входящее сообщение в плавающем оверлее.")),
        HotkeyAction.TranslateAndReplaceSelection => (
            Pick("Translate & replace outgoing", "Перевести и заменить исходящее"),
            Pick("Translate and replace selected outgoing text or live preview without sending.", "Переводит и заменяет набранный текст или предпросмотр без автоматической отправки.")),
        HotkeyAction.OpenRelayWindow => (
            Pick("Open Relay window", "Открыть окно Relay"),
            Pick("Show and focus Relay from anywhere.", "Показывает и выводит окно Relay поверх остальных окон.")),
        HotkeyAction.QuickTranslatePopup => (
            Pick("Quick Translate popup", "Окно быстрого перевода"),
            Pick("Open compact floating input bar without opening the main app.", "Открывает компактную строку перевода поверх окон без запуска главного окна.")),
        HotkeyAction.ToggleLiveTranslation => (
            Pick("Toggle Live Translation", "Вкл/выкл Live-перевод"),
            Pick("Enable or pause real-time outgoing preview.", "Включает или приостанавливает предпросмотр перевода при наборе текста.")),
        HotkeyAction.DismissOverlay => (
            Pick("Dismiss overlay", "Закрыть всплывающее окно"),
            Pick("Close the floating translation overlay (active only while shown).", "Скрывает плавающий оверлей перевода (работает только пока окно открыто).")),
        _ => (action.ToString(), string.Empty)
    };

    public static (string Name, string Category, string Mechanism, string Capabilities, string Boundary) IntegrationMeta(
        string id,
        string fallbackName,
        string fallbackCategory,
        string fallbackMechanism,
        string fallbackCapabilities,
        string fallbackBoundary)
    {
        if (!IsRussian)
            return (fallbackName, fallbackCategory, fallbackMechanism, fallbackCapabilities, fallbackBoundary);

        return id.ToLowerInvariant() switch
        {
            "discord" => (
                "Discord",
                "Голосовой и текстовый чат",
                "UI Automation + Безопасный буфер",
                "Live-предпросмотр рядом с полем ввода при активной доступности Chromium, перевод входящих сообщений (Alt+T) и мгновенная замена исходящего текста (Alt+G) с отменой.",
                "Не модифицирует файлы Discord, не читает токены, не инжектит код и не просматривает переписку в фоне."
            ),
            "discord-phoenix" => (
                "Discord Phoenix",
                "Кастомный / защищённый клиент",
                "Безопасный буфер + Горячие клавиши",
                "Проверенный безопасный режим через явное выделение текста, сохранение буфера обмена, предпросмотр входящих (Alt+T) и перевод с заменой (Alt+G) с Undo.",
                "Прямой UI Automation к полю ввода намеренно отключён по умолчанию, так как кастомные сборки Electron ограничивают хуки доступности. Relay не имитирует неподдерживаемый доступ."
            ),
            "telegram" => (
                "Telegram",
                "Десктопный мессенджер",
                "UI Automation + Безопасный буфер",
                "Читает только активное поле ввода в Live-режиме через Windows UI Automation, позиционирует оверлей рядом с полем и поддерживает Alt+T / Alt+G с отменой.",
                "Автоматически игнорирует поля код-пароля и никогда не читает чаты или фоновые окна."
            ),
            "steam" => (
                "Steam",
                "Игровая платформа и чат",
                "Десктопный чат + Горячие клавиши",
                "Работает в десктопном чате Steam, окнах друзей и играх в режиме Borderless Windowed через Alt+T / Alt+G и UI Automation.",
                "Полноэкранный эксклюзивный режим DirectX не допускает внешние окна без хуков графики и инъекций, которых Relay принципиально избегает."
            ),
            "games" => (
                "ПК-игры (Roblox, Minecraft, CS2…)",
                "Игры в окне и без рамки",
                "Игровые горячие клавиши (ScanCodes)",
                "Нажмите Alt+G прямо в чате игры (Roblox, Minecraft, CS2 и др.), чтобы автоматически выделить, перевести и заменить набранное сообщение аппаратными скан-кодами — без отправки и DLL-инъекций.",
                "Для отображения оверлея поверх игры используйте режим «В окне без рамки» (Borderless Windowed). Безопасно для античитов: без инъекций и чтения памяти."
            ),
            "universal" => (
                "Универсальный режим",
                "Любое приложение Windows",
                "UI Automation + Безопасный буфер",
                "Работает в Chrome, Edge, Firefox, Slack, WhatsApp, Notion, VS Code, Блокноте и стандартных полях ввода Win32/WPF/WinUI.",
                "Использует только поддерживаемые интерфейсы Windows Accessibility и явные сочетания клавиш. Поля паролей всегда исключаются."
            ),
            _ => (fallbackName, fallbackCategory, fallbackMechanism, fallbackCapabilities, fallbackBoundary)
        };
    }
}
