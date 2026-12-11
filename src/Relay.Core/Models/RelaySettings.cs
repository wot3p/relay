using System.Globalization;
using System.Text.Json.Serialization;

namespace Relay.Core.Models;

public enum AppUiLanguage
{
    English = 0,
    Russian = 1
}

public enum AppThemeMode
{
    Dark = 0,
    Light = 1,
    System = 2
}

public enum DesignPreset
{
    Obsidian = 0,
    Porcelain = 1,
    Midnight = 2,
    Espresso = 3,
    Alabaster = 4,
    Monolith = 5,
    Terminal = 6,
    Rosewood = 7
}

public enum OverlaySizeMode
{
    Compact = 0,
    Mini = 1
}

public enum BackdropStyle
{
    Mica = 0,
    Acrylic = 1,
    Solid = 2
}

public enum HotkeyAction
{
    TranslateSelection = 0,
    TranslateAndReplaceSelection = 1,
    OpenRelayWindow = 2,
    ToggleLiveTranslation = 3,
    DismissOverlay = 4,
    QuickTranslatePopup = 5
}

public sealed class HotkeyBinding
{
    public HotkeyAction Action { get; set; }
    public bool Alt { get; set; }
    public bool Control { get; set; }
    public bool Shift { get; set; }
    public bool Win { get; set; }
    public int VirtualKey { get; set; }

    [JsonIgnore]
    public string GestureDisplay
    {
        get
        {
            var parts = new List<string>(5);
            if (Control) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win) parts.Add("Win");
            parts.Add(FormatVirtualKey(VirtualKey));
            return string.Join(" + ", parts);
        }
    }

    public bool MatchesShortcut(HotkeyBinding other) =>
        Alt == other.Alt &&
        Control == other.Control &&
        Shift == other.Shift &&
        Win == other.Win &&
        VirtualKey == other.VirtualKey;

    public HotkeyBinding Clone() => new()
    {
        Action = Action,
        Alt = Alt,
        Control = Control,
        Shift = Shift,
        Win = Win,
        VirtualKey = VirtualKey
    };

    public static string FormatVirtualKey(int vk) => vk switch
    {
        0x1B => "Esc",
        0x20 => "Space",
        0x0D => "Enter",
        0x09 => "Tab",
        0x08 => "Backspace",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
        0xBA => ";",
        0xBB => "=",
        0xBC => ",",
        0xBD => "-",
        0xBE => ".",
        0xBF => "/",
        0xC0 => "`",
        0xDB => "[",
        0xDC => "\\",
        0xDD => "]",
        0xDE => "'",
        _ => $"VK_{vk:X2}"
    };

    public static List<HotkeyBinding> CreateDefaults() =>
    [
        new() { Action = HotkeyAction.TranslateSelection, Alt = true, VirtualKey = 0x54 }, // Alt + T
        new() { Action = HotkeyAction.TranslateAndReplaceSelection, Alt = true, VirtualKey = 0x47 }, // Alt + G
        new() { Action = HotkeyAction.OpenRelayWindow, Alt = true, VirtualKey = 0x52 }, // Alt + R
        new() { Action = HotkeyAction.ToggleLiveTranslation, Alt = true, VirtualKey = 0x4C }, // Alt + L
        new() { Action = HotkeyAction.QuickTranslatePopup, Alt = true, VirtualKey = 0x51 }, // Alt + Q
        new() { Action = HotkeyAction.DismissOverlay, VirtualKey = 0x1B } // Escape
    ];
}

public sealed class AppIntegrationSetting
{
    public string Id { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public bool AllowLiveUiAutomation { get; set; } = true;
    public string? OverrideTargetLanguage { get; set; }
    public TranslationStyle? OverrideStyle { get; set; }
    public bool? OverrideUseEnglishSlang { get; set; }
}

public sealed class RelaySettings
{
    public bool IsEnabled { get; set; } = true;
    public bool LiveTranslationEnabled { get; set; } = false;
    public string SourceLanguageCode { get; set; } = "auto";
    public string TargetLanguageCode { get; set; } = "en";
    public TranslationStyle Style { get; set; } = TranslationStyle.Natural;
    public TranslationProviderKind ActiveProvider { get; set; } = TranslationProviderKind.LocalMarianOnnx;

    // Appearance
    public AppUiLanguage UiLanguage { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase)
        ? AppUiLanguage.Russian
        : AppUiLanguage.English;
    public AppThemeMode Theme { get; set; } = AppThemeMode.Dark;
    public DesignPreset Design { get; set; } = DesignPreset.Obsidian;
    public OverlaySizeMode OverlaySize { get; set; } = OverlaySizeMode.Compact;
    public BackdropStyle Backdrop { get; set; } = BackdropStyle.Mica;

    // Live Translation & Overlay
    public int LiveTranslationDebounceMs { get; set; } = 280;
    public int OverlayAutoHideSeconds { get; set; } = 0; // 0 = stay until dismissed or input clears
    public bool AutoPositionOverlayNearInput { get; set; } = true;
    public bool ExpandSlangAndAbbreviations { get; set; } = true;
    public bool UseEnglishSlangOutput { get; set; } = false;
    public bool SmartLanguageDetection { get; set; } = true;
    public string NativeLanguageCode { get; set; } = "ru";

    // Game Mode & Resource Management
    public bool GameModeAutoDetect { get; set; } = true;
    public bool GameModeManualEnabled { get; set; } = false;
    public bool GameModePreferFastOnline { get; set; } = false;
    public int LocalModelIdleUnloadSeconds { get; set; } = 45;

    // System
    public bool StartWithWindows { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool CheckForUpdatesOnStartup { get; set; } = true;

    // Privacy & Security
    public bool AllowCloudProviders { get; set; } = false;
    public bool StoreTranslationHistory { get; set; } = false;
    public bool IgnorePasswordFields { get; set; } = true;
    public bool RestoreClipboardAfterAction { get; set; } = true;

    // Provider options (never contains API keys!)
    public string GeminiModel { get; set; } = "gemini-4-hydrogen";
    public string OpenAiModel { get; set; } = "gpt-4.1-mini";
    public string OpenAiBaseUrl { get; set; } = "https://api.openai.com/v1";
    public bool DeepLUseProEndpoint { get; set; } = false;
    public string LocalModelsDirectory { get; set; } = string.Empty;
    public int LocalModelIdleUnloadMinutes { get; set; } = 2;

    // Hotkeys
    public List<HotkeyBinding> Hotkeys { get; set; } = HotkeyBinding.CreateDefaults();

    // Per-app integration toggles
    public List<AppIntegrationSetting> Integrations { get; set; } =
    [
        new() { Id = "discord", Enabled = true, AllowLiveUiAutomation = true },
        new() { Id = "discord-phoenix", Enabled = true, AllowLiveUiAutomation = false },
        new() { Id = "telegram", Enabled = true, AllowLiveUiAutomation = true },
        new() { Id = "steam", Enabled = true, AllowLiveUiAutomation = true },
        new() { Id = "games", Enabled = true, AllowLiveUiAutomation = false },
        new() { Id = "universal", Enabled = true, AllowLiveUiAutomation = true }
    ];

    public HotkeyBinding GetHotkey(HotkeyAction action)
    {
        var existing = Hotkeys.FirstOrDefault(h => h.Action == action);
        if (existing != null) return existing;
        var def = HotkeyBinding.CreateDefaults().First(h => h.Action == action);
        Hotkeys.Add(def);
        return def;
    }

    public AppIntegrationSetting GetIntegration(string id)
    {
        var found = Integrations.FirstOrDefault(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (found != null) return found;
        var created = new AppIntegrationSetting { Id = id, Enabled = true, AllowLiveUiAutomation = id != "discord-phoenix" };
        Integrations.Add(created);
        return created;
    }
}
