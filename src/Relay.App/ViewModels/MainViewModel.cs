using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Relay.App.Services;
using Relay.Core.Models;
using Relay.Core.Providers;
using Relay.Core.Providers.LocalOnnx;
using Relay.Core.Security;
using Relay.Core.Services;
using Relay.Windows.Automation;
using Relay.Windows.Hotkeys;
using Relay.Windows.SystemIntegration;

namespace Relay.App.ViewModels;

public enum NavSection
{
    Overview = 0,
    Translator = 1,
    Integrations = 2,
    Settings = 3
}

public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private readonly SettingsStore _settingsStore;
    private readonly ISecretStore _secretStore;
    private readonly TranslationOrchestrator _orchestrator;
    private readonly MarianModelManager _modelManager;
    private readonly LocalMarianProvider _localProvider;
    private readonly GlobalHotkeyManager _hotkeyManager;
    private readonly UiAutomationInputMonitor _liveMonitor;
    private readonly GameModeService _gameMode;
    private readonly ClipboardTextService _clipboardService;
    private readonly ProcessTelemetryService _telemetry;
    private readonly AppUpdateService _updateService;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _telemetryTimer;
    private readonly DispatcherTimer _idleUnloadTimer;
    private CancellationTokenSource? _manualDebounceCts;
    private CancellationTokenSource? _quickDebounceCts;
    private CancellationTokenSource? _updateDownloadCts;
    private IntPtr _quickTargetWindowHandle;
    private ActiveAppContext? _quickTargetApp;
    private bool _isGameModeActive;
    private string _activeGameName = string.Empty;

    // Auto-update state
    private AppUpdateInfo? _availableUpdate;
    private bool _isUpdateBannerDismissed;
    private bool _isCheckingUpdates;
    private bool _isDownloadingUpdate;
    private double _updateDownloadPercent;
    private string _updateProgressDetail = string.Empty;
    private string _updateCheckNote = string.Empty;

    private RelaySettings _settings;
    private NavSection _activeSection = NavSection.Overview;

    // Translator workspace state
    private string _translatorInput = string.Empty;
    private string _translatorOutput = string.Empty;
    private string _translatorDetectedBadge = string.Empty;
    private string _translatorMeta = string.Empty;
    private string _translatorError = string.Empty;
    private string _translatorStyleNote = string.Empty;
    private TranslationResult? _lastWorkspaceResult;
    private bool _isManualTranslating;
    private bool _translatorJustCopied;
    private bool _autoTranslateInWorkspace = true;

    // Engine status & telemetry
    private string _activeEngineStatusText = LocalizationManager.Pick("Checking engine...", "Проверка движка...");
    private bool _activeEngineReady;
    private double _workingSetMb;
    private double _privateMemoryMb;
    private double _cpuPercent;
    private int _cacheEntries;
    private int _loadedOnnxSessions;

    // Settings API key editor state
    private string _apiKeyStatusMessage = string.Empty;
    private bool _isTestingProvider;
    private bool _hasSavedKeyForSelectedProvider;

    private IReadOnlyList<LanguageInfo> _sourceLanguages = LanguageCatalog.All.ToArray();
    private IReadOnlyList<LanguageInfo> _targetLanguages = LanguageCatalog.TargetLanguages.ToArray();

    public RelaySettings Settings => _settings;
    public FloatingOverlayViewModel Overlay { get; } = new();
    public QuickTranslateViewModel QuickTranslate { get; } = new();

    public IReadOnlyList<LanguageInfo> SourceLanguages => _sourceLanguages;
    public IReadOnlyList<LanguageInfo> TargetLanguages => _targetLanguages;
    public IReadOnlyList<TranslationStyleInfo> Styles => TranslationStyleCatalog.All;
    public IReadOnlyList<string> GeminiModels => GeminiTranslationProvider.SupportedModels;
    public IReadOnlyList<string> OpenAiModels => OpenAiTranslationProvider.SupportedModels;

    public ObservableCollection<IntegrationItemViewModel> Integrations { get; } = new();
    public ObservableCollection<HotkeyItemViewModel> Hotkeys { get; } = new();
    public ObservableCollection<LocalModelItemViewModel> LocalModels { get; } = new();

    public event Action<ScreenAnchor?>? ShowOverlayRequested;
    public event Action? HideOverlayRequested;
    public event Action? ActivateMainWindowRequested;
    public event Action? ShowQuickTranslateRequested;
    public event Action? HideQuickTranslateRequested;
    public event Action? ExitForUpdateRequested;

    public static Version CurrentAppVersion => AppUpdateService.NormalizeVersion(
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 1, 0));

    public string CurrentVersionLabel => $"v{CurrentAppVersion.ToString(3)}";

    public bool CheckForUpdatesOnStartup
    {
        get => _settings.CheckForUpdatesOnStartup;
        set
        {
            if (_settings.CheckForUpdatesOnStartup == value) return;
            _settings.CheckForUpdatesOnStartup = value;
            OnPropertyChanged();
            SaveSettings();
        }
    }

    public AppUpdateInfo? AvailableUpdate
    {
        get => _availableUpdate;
        private set
        {
            if (SetProperty(ref _availableUpdate, value))
                NotifyUpdateProperties();
        }
    }

    public bool IsUpdateAvailable => _availableUpdate != null;
    public bool IsUpdateBannerVisible => _availableUpdate != null && !_isUpdateBannerDismissed;
    public bool IsUpdateTitlebarButtonVisible => _availableUpdate != null && _isUpdateBannerDismissed;

    public bool IsCheckingUpdates
    {
        get => _isCheckingUpdates;
        private set
        {
            if (SetProperty(ref _isCheckingUpdates, value))
                OnPropertyChanged(nameof(UpdateStatusSummary));
        }
    }

    public bool IsDownloadingUpdate
    {
        get => _isDownloadingUpdate;
        private set
        {
            if (SetProperty(ref _isDownloadingUpdate, value))
            {
                OnPropertyChanged(nameof(CanStartUpdateInstall));
                OnPropertyChanged(nameof(UpdateDetailText));
            }
        }
    }

    public bool CanStartUpdateInstall => IsUpdateAvailable && !IsDownloadingUpdate;

    public double UpdateDownloadPercent
    {
        get => _updateDownloadPercent;
        private set => SetProperty(ref _updateDownloadPercent, value);
    }

    public string UpdateHeadline => _availableUpdate == null
        ? string.Empty
        : LocalizationManager.Pick(
            $"Update available: Relay {_availableUpdate.VersionTag}",
            $"Доступно обновление Relay {_availableUpdate.VersionTag}");

    public string UpdateTitlebarLabel => _availableUpdate == null
        ? string.Empty
        : LocalizationManager.Pick(
            $"↑ Update {_availableUpdate.VersionTag}",
            $"↑ Обновить {_availableUpdate.VersionTag}");

    public string UpdateDetailText
    {
        get
        {
            if (IsDownloadingUpdate && !string.IsNullOrWhiteSpace(_updateProgressDetail))
                return _updateProgressDetail;
            if (!string.IsNullOrWhiteSpace(_updateCheckNote) && !IsUpdateAvailable)
                return _updateCheckNote;
            if (_availableUpdate == null)
                return string.Empty;

            var mb = _availableUpdate.AssetSizeBytes > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} {1}", _availableUpdate.AssetSizeBytes / (1024.0 * 1024.0), LocalizationManager.Pick("MB", "МБ"))
                : string.Empty;
            var mode = _availableUpdate.IsIncrementalAppOnly
                ? LocalizationManager.Pick("Fast app update · preserves settings & models", "Быстрое обновление · сохраняет настройки и модели")
                : LocalizationManager.Pick("Full update · preserves settings & models", "Полное обновление · сохраняет настройки и модели");
            return string.IsNullOrEmpty(mb) ? mode : $"{mb} · {mode}";
        }
    }

    public string UpdateStatusSummary
    {
        get
        {
            if (IsCheckingUpdates)
                return LocalizationManager.Pick("Checking GitHub Releases...", "Проверка обновлений на GitHub...");
            if (IsDownloadingUpdate && !string.IsNullOrWhiteSpace(_updateProgressDetail))
                return _updateProgressDetail;
            if (_availableUpdate != null)
                return $"{UpdateHeadline} ({UpdateDetailText})";
            if (!string.IsNullOrWhiteSpace(_updateCheckNote))
                return _updateCheckNote;
            return LocalizationManager.Pick(
                $"Installed version: Relay {CurrentVersionLabel}",
                $"Установлена версия: Relay {CurrentVersionLabel}");
        }
    }

    public NavSection ActiveSection
    {
        get => _activeSection;
        set
        {
            if (SetProperty(ref _activeSection, value))
            {
                if (value == NavSection.Integrations) RefreshRunningIntegrations();
                if (value == NavSection.Settings) RefreshLocalModelsAndProviderState();
            }
        }
    }

    public bool IsEnabled
    {
        get => _settings.IsEnabled;
        set
        {
            if (_settings.IsEnabled == value) return;
            _settings.IsEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GlobalStatusBadge));
            _hotkeyManager.SetPaused(!value);
            _liveMonitor.SetEnabled(value && _settings.LiveTranslationEnabled && !_isGameModeActive);
            SaveSettings();
        }
    }

    public bool LiveTranslationEnabled
    {
        get => _settings.LiveTranslationEnabled;
        set
        {
            if (_settings.LiveTranslationEnabled == value) return;
            _settings.LiveTranslationEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GlobalStatusBadge));
            _liveMonitor.SetEnabled(_settings.IsEnabled && value && !_isGameModeActive);
            if (!value)
            {
                _orchestrator.CancelChannel(TranslationChannel.LivePreview);
                HideOverlayRequested?.Invoke();
            }
            SaveSettings();
        }
    }

    public AppUiLanguage UiLanguage
    {
        get => _settings.UiLanguage;
        set
        {
            if (_settings.UiLanguage == value) return;
            _settings.UiLanguage = value;
            LocalizationManager.ApplyLanguage(value);
            SaveSettings();
            RefreshAllLocalizedProperties();
        }
    }

    public string UiLanguageBadge => UiLanguage == AppUiLanguage.Russian ? "RU" : "EN";

    public string GlobalStatusBadge => !IsEnabled
        ? LocalizationManager.Pick("Paused", "Пауза")
        : (_isGameModeActive
            ? LocalizationManager.Pick("Game Mode", "Игровой режим")
            : (LiveTranslationEnabled
                ? LocalizationManager.Pick("Live Active", "Live активен")
                : LocalizationManager.Pick("Ready", "Готов")));

    public bool IsGameModeActive
    {
        get => _isGameModeActive;
        private set
        {
            if (SetProperty(ref _isGameModeActive, value))
            {
                OnPropertyChanged(nameof(GlobalStatusBadge));
                OnPropertyChanged(nameof(GameModeStatusBadge));
            }
        }
    }

    public string GameModeStatusBadge => !IsGameModeActive
        ? LocalizationManager.Pick("Off", "Выкл")
        : (string.IsNullOrWhiteSpace(_activeGameName)
            ? LocalizationManager.Pick("Active", "Активен")
            : $"{LocalizationManager.Pick("Active", "Активен")} · {_activeGameName}");

    public LanguageInfo SelectedSourceLanguage
    {
        get => LanguageCatalog.FindOrDefault(_settings.SourceLanguageCode, LanguageCatalog.Auto);
        set
        {
            if (value == null || _settings.SourceLanguageCode == value.Code) return;
            _settings.SourceLanguageCode = value.Code;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveRouteBadge));
            SaveSettings();
            TriggerWorkspaceAutoTranslate();
        }
    }

    public LanguageInfo SelectedTargetLanguage
    {
        get => LanguageCatalog.FindOrDefault(_settings.TargetLanguageCode, LanguageCatalog.FindOrDefault("en"));
        set
        {
            if (value == null || value.IsAuto || _settings.TargetLanguageCode == value.Code) return;
            _settings.TargetLanguageCode = value.Code;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveRouteBadge));
            SaveSettings();
            TriggerWorkspaceAutoTranslate();
        }
    }

    public TranslationStyle SelectedStyle
    {
        get => _settings.Style;
        set
        {
            if (_settings.Style == value) return;
            _settings.Style = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedStyleDescription));
            OnPropertyChanged(nameof(SelectedStyleExample));
            OnPropertyChanged(nameof(ActiveRouteBadge));
            SaveSettings();
            TriggerWorkspaceAutoTranslate();
        }
    }

    public string SelectedStyleDescription => LocalizationManager.StyleDescription(SelectedStyle);
    public string SelectedStyleExample => SelectedStyle switch
    {
        TranslationStyle.Gaming => "«го в роблокс, кста спс» → \"let's play Roblox, btw thanks\"",
        TranslationStyle.Casual => "«wyd rn? no cap» → \"что делаешь прямо сейчас? серьёзно\"",
        TranslationStyle.Professional => "«lmk when u rdy» → \"Please let me know once you are ready.\"",
        TranslationStyle.Literal => LocalizationManager.Pick(
            "Direct word-for-word rendering without slang rewriting.",
            "Дословный перевод без замены сленга и вольной переформулировки."),
        _ => "«Привет, во что сегодня будем играть?» → \"Hey, what are we playing today?\""
    };

    public string ActiveRouteBadge => UseEnglishSlangOutput && _settings.TargetLanguageCode.Equals("en", StringComparison.OrdinalIgnoreCase)
        ? $"{SelectedSourceLanguage.ShortLabel} → {SelectedTargetLanguage.ShortLabel} · {LocalizationManager.StyleName(SelectedStyle)} · {LocalizationManager.Pick("US Slang", "US-сленг")}"
        : $"{SelectedSourceLanguage.ShortLabel} → {SelectedTargetLanguage.ShortLabel} · {LocalizationManager.StyleName(SelectedStyle)}";
    public bool HasLoadedOnnxSessions => LoadedOnnxSessions > 0;

    public TranslationProviderKind ActiveProvider
    {
        get => _settings.ActiveProvider;
        set
        {
            if (_settings.ActiveProvider == value) return;
            _settings.ActiveProvider = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveProviderDisplayName));
            OnPropertyChanged(nameof(IsLocalProviderSelected));
            OnPropertyChanged(nameof(IsFastOnlineProviderSelected));
            OnPropertyChanged(nameof(IsGeminiProviderSelected));
            OnPropertyChanged(nameof(IsOpenAiProviderSelected));
            OnPropertyChanged(nameof(IsDeepLProviderSelected));
            OnPropertyChanged(nameof(IsGoogleCloudProviderSelected));
            OnPropertyChanged(nameof(SelectedProviderRequiresApiKey));
            ApiKeyStatusMessage = string.Empty;
            if (value != TranslationProviderKind.LocalMarianOnnx)
                _localProvider.UnloadAllSessions();
            SaveSettings();
            RefreshLocalModelsAndProviderState();
        }
    }

    public string ActiveProviderDisplayName => LocalizationManager.ProviderDisplayName(ActiveProvider);

    public bool IsLocalProviderSelected => ActiveProvider == TranslationProviderKind.LocalMarianOnnx;
    public bool IsFastOnlineProviderSelected => ActiveProvider == TranslationProviderKind.MyMemoryFreeOnline;
    public bool IsGeminiProviderSelected => ActiveProvider == TranslationProviderKind.Gemini;
    public bool IsOpenAiProviderSelected => ActiveProvider == TranslationProviderKind.OpenAi;
    public bool IsDeepLProviderSelected => ActiveProvider == TranslationProviderKind.DeepL;
    public bool IsGoogleCloudProviderSelected => ActiveProvider == TranslationProviderKind.GoogleCloud;
    public bool SelectedProviderRequiresApiKey => !IsLocalProviderSelected && !IsFastOnlineProviderSelected;

    public string SelectedGeminiModel
    {
        get => _settings.GeminiModel;
        set { if (_settings.GeminiModel != value) { _settings.GeminiModel = value; OnPropertyChanged(); SaveSettings(); _ = RefreshEngineStatusAsync(); } }
    }

    public string SelectedOpenAiModel
    {
        get => _settings.OpenAiModel;
        set { if (_settings.OpenAiModel != value) { _settings.OpenAiModel = value; OnPropertyChanged(); SaveSettings(); _ = RefreshEngineStatusAsync(); } }
    }

    public string OpenAiBaseUrl
    {
        get => _settings.OpenAiBaseUrl;
        set { if (_settings.OpenAiBaseUrl != value) { _settings.OpenAiBaseUrl = value; OnPropertyChanged(); SaveSettings(); } }
    }

    public bool DeepLUseProEndpoint
    {
        get => _settings.DeepLUseProEndpoint;
        set { if (_settings.DeepLUseProEndpoint != value) { _settings.DeepLUseProEndpoint = value; OnPropertyChanged(); SaveSettings(); } }
    }

    public DesignPreset ActiveDesign
    {
        get => _settings.Design;
        set
        {
            if (_settings.Design == value) return;
            _settings.Design = value;
            _settings.Theme = ThemeManager.IsPresetDark(value) ? AppThemeMode.Dark : AppThemeMode.Light;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThemeMode));
            OnPropertyChanged(nameof(IsDarkThemeActive));
            ThemeManager.ApplyDesign(_settings.Design, _settings.Theme, _settings.Backdrop);
            SaveSettings();
        }
    }

    public OverlaySizeMode OverlaySize
    {
        get => _settings.OverlaySize;
        set
        {
            if (_settings.OverlaySize == value) return;
            _settings.OverlaySize = value;
            Overlay.SizeMode = value;
            OnPropertyChanged();
            SaveSettings();
        }
    }

    public AppThemeMode ThemeMode
    {
        get => _settings.Theme;
        set
        {
            if (_settings.Theme == value) return;
            _settings.Theme = value;
            if (value == AppThemeMode.Light && ThemeManager.IsPresetDark(_settings.Design))
                _settings.Design = _settings.Design == DesignPreset.Espresso ? DesignPreset.Alabaster : DesignPreset.Porcelain;
            else if (value == AppThemeMode.Dark && !ThemeManager.IsPresetDark(_settings.Design))
                _settings.Design = _settings.Design == DesignPreset.Alabaster ? DesignPreset.Espresso : DesignPreset.Obsidian;

            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveDesign));
            OnPropertyChanged(nameof(IsDarkThemeActive));
            ThemeManager.ApplyDesign(_settings.Design, _settings.Theme, _settings.Backdrop);
            SaveSettings();
        }
    }

    public bool IsDarkThemeActive => ThemeManager.ResolveIsDark(_settings.Theme, _settings.Design);

    public BackdropStyle BackdropMode
    {
        get => _settings.Backdrop;
        set
        {
            if (_settings.Backdrop == value) return;
            _settings.Backdrop = value;
            OnPropertyChanged();
            ThemeManager.ApplyDesign(_settings.Design, _settings.Theme, _settings.Backdrop);
            SaveSettings();
        }
    }

    public int LiveTranslationDebounceMs
    {
        get => _settings.LiveTranslationDebounceMs;
        set
        {
            var clamped = Math.Clamp(value, 150, 1500);
            if (_settings.LiveTranslationDebounceMs == clamped) return;
            _settings.LiveTranslationDebounceMs = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LiveDebounceLabel));
            SaveSettings();
        }
    }

    public string LiveDebounceLabel => $"{LiveTranslationDebounceMs} {LocalizationManager.Pick("ms", "мс")}";

    public bool AutoPositionOverlayNearInput
    {
        get => _settings.AutoPositionOverlayNearInput;
        set { if (_settings.AutoPositionOverlayNearInput != value) { _settings.AutoPositionOverlayNearInput = value; OnPropertyChanged(); SaveSettings(); } }
    }

    public bool ExpandSlangAndAbbreviations
    {
        get => _settings.ExpandSlangAndAbbreviations;
        set
        {
            if (_settings.ExpandSlangAndAbbreviations == value) return;
            _settings.ExpandSlangAndAbbreviations = value;
            OnPropertyChanged();
            _orchestrator.ClearCache();
            CacheEntries = 0;
            SaveSettings();
            TriggerWorkspaceAutoTranslate();
        }
    }

    public bool UseEnglishSlangOutput
    {
        get => _settings.UseEnglishSlangOutput;
        set
        {
            if (_settings.UseEnglishSlangOutput == value) return;
            _settings.UseEnglishSlangOutput = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveRouteBadge));
            SaveSettings();
            TriggerWorkspaceAutoTranslate();
        }
    }

    public bool SmartLanguageDetection
    {
        get => _settings.SmartLanguageDetection;
        set
        {
            if (_settings.SmartLanguageDetection == value) return;
            _settings.SmartLanguageDetection = value;
            OnPropertyChanged();
            SaveSettings();
            TriggerWorkspaceAutoTranslate();
        }
    }

    public LanguageInfo SelectedNativeLanguage
    {
        get => LanguageCatalog.FindOrDefault(_settings.NativeLanguageCode, LanguageCatalog.FindOrDefault("ru"));
        set
        {
            if (value == null || value.IsAuto || _settings.NativeLanguageCode == value.Code) return;
            _settings.NativeLanguageCode = value.Code;
            OnPropertyChanged();
            SaveSettings();
        }
    }

    public bool GameModeAutoDetect
    {
        get => _settings.GameModeAutoDetect;
        set
        {
            if (_settings.GameModeAutoDetect == value) return;
            _settings.GameModeAutoDetect = value;
            OnPropertyChanged();
            SaveSettings();
            _gameMode.RefreshConfiguration();
        }
    }

    public bool GameModeManualEnabled
    {
        get => _settings.GameModeManualEnabled;
        set
        {
            if (_settings.GameModeManualEnabled == value) return;
            _settings.GameModeManualEnabled = value;
            OnPropertyChanged();
            SaveSettings();
            _gameMode.RefreshConfiguration();
        }
    }

    public bool GameModePreferFastOnline
    {
        get => _settings.GameModePreferFastOnline;
        set
        {
            if (_settings.GameModePreferFastOnline == value) return;
            _settings.GameModePreferFastOnline = value;
            OnPropertyChanged();
            SaveSettings();
        }
    }

    public int LocalModelIdleUnloadSeconds
    {
        get => _settings.LocalModelIdleUnloadSeconds;
        set
        {
            var clamped = Math.Clamp(value, 15, 300);
            if (_settings.LocalModelIdleUnloadSeconds == clamped) return;
            _settings.LocalModelIdleUnloadSeconds = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LocalModelIdleUnloadLabel));
            SaveSettings();
        }
    }

    public string LocalModelIdleUnloadLabel => LocalModelIdleUnloadSeconds >= 60
        ? $"{LocalModelIdleUnloadSeconds / 60}{LocalizationManager.Pick("m", "м")} {(LocalModelIdleUnloadSeconds % 60 > 0 ? $"{LocalModelIdleUnloadSeconds % 60}{LocalizationManager.Pick("s", "с")}" : "")}".Trim()
        : $"{LocalModelIdleUnloadSeconds} {LocalizationManager.Pick("s", "с")}";

    public bool StartWithWindows
    {
        get => _settings.StartWithWindows;
        set
        {
            if (_settings.StartWithWindows == value) return;
            if (StartupManager.SetEnabled(value))
            {
                _settings.StartWithWindows = value;
                OnPropertyChanged();
                SaveSettings();
            }
        }
    }

    public bool MinimizeToTrayOnClose
    {
        get => _settings.MinimizeToTrayOnClose;
        set { if (_settings.MinimizeToTrayOnClose != value) { _settings.MinimizeToTrayOnClose = value; OnPropertyChanged(); SaveSettings(); } }
    }

    public bool AllowCloudProviders
    {
        get => _settings.AllowCloudProviders;
        set
        {
            if (_settings.AllowCloudProviders == value) return;
            _settings.AllowCloudProviders = value;
            OnPropertyChanged();
            SaveSettings();
            _ = RefreshEngineStatusAsync();
        }
    }

    public bool StoreTranslationHistory
    {
        get => _settings.StoreTranslationHistory;
        set { if (_settings.StoreTranslationHistory != value) { _settings.StoreTranslationHistory = value; OnPropertyChanged(); SaveSettings(); } }
    }

    public bool IgnorePasswordFields
    {
        get => _settings.IgnorePasswordFields;
        set { if (_settings.IgnorePasswordFields != value) { _settings.IgnorePasswordFields = value; OnPropertyChanged(); SaveSettings(); } }
    }

    public bool RestoreClipboardAfterAction
    {
        get => _settings.RestoreClipboardAfterAction;
        set { if (_settings.RestoreClipboardAfterAction != value) { _settings.RestoreClipboardAfterAction = value; OnPropertyChanged(); SaveSettings(); } }
    }

    public string SecretStorageBackendName => _secretStore.StorageBackendName;
    public string LocalModelsDirectory => _modelManager.ModelsRoot;

    // --- Translator Workspace Properties ---
    public string TranslatorInput
    {
        get => _translatorInput;
        set
        {
            if (SetProperty(ref _translatorInput, value))
            {
                OnPropertyChanged(nameof(TranslatorCharCount));
                if (string.IsNullOrWhiteSpace(value))
                {
                    _orchestrator.CancelChannel(TranslationChannel.ManualTranslator);
                    _lastWorkspaceResult = null;
                    TranslatorOutput = string.Empty;
                    TranslatorError = string.Empty;
                    TranslatorDetectedBadge = string.Empty;
                    TranslatorMeta = string.Empty;
                    TranslatorStyleNote = string.Empty;
                }
                else if (AutoTranslateInWorkspace)
                {
                    TriggerWorkspaceAutoTranslate();
                }
            }
        }
    }

    public string TranslatorCharCount => $"{_translatorInput.Length} {LocalizationManager.Pick("chars", "симв.")}";
    public string TranslatorOutput { get => _translatorOutput; set => SetProperty(ref _translatorOutput, value); }
    public string TranslatorDetectedBadge { get => _translatorDetectedBadge; set => SetProperty(ref _translatorDetectedBadge, value); }
    public string TranslatorMeta { get => _translatorMeta; set => SetProperty(ref _translatorMeta, value); }
    public string TranslatorError { get => _translatorError; set => SetProperty(ref _translatorError, value); }
    public string TranslatorStyleNote { get => _translatorStyleNote; set => SetProperty(ref _translatorStyleNote, value); }
    public bool IsManualTranslating { get => _isManualTranslating; set => SetProperty(ref _isManualTranslating, value); }
    public bool AutoTranslateInWorkspace { get => _autoTranslateInWorkspace; set => SetProperty(ref _autoTranslateInWorkspace, value); }
    public bool TranslatorJustCopied
    {
        get => _translatorJustCopied;
        set { if (SetProperty(ref _translatorJustCopied, value)) OnPropertyChanged(nameof(TranslatorCopyLabel)); }
    }
    public string TranslatorCopyLabel => TranslatorJustCopied
        ? LocalizationManager.Pick("Copied", "Скопировано")
        : LocalizationManager.Pick("Copy result", "Копировать");

    // --- Engine & Telemetry ---
    public string ActiveEngineStatusText { get => _activeEngineStatusText; set => SetProperty(ref _activeEngineStatusText, value); }
    public bool ActiveEngineReady { get => _activeEngineReady; set => SetProperty(ref _activeEngineReady, value); }
    public double WorkingSetMb { get => _workingSetMb; set { if (SetProperty(ref _workingSetMb, value)) OnPropertyChanged(nameof(TelemetrySummary)); } }
    public double PrivateMemoryMb { get => _privateMemoryMb; set => SetProperty(ref _privateMemoryMb, value); }
    public double CpuPercent { get => _cpuPercent; set { if (SetProperty(ref _cpuPercent, value)) OnPropertyChanged(nameof(TelemetrySummary)); } }
    public int CacheEntries
    {
        get => _cacheEntries;
        set
        {
            if (SetProperty(ref _cacheEntries, value))
            {
                OnPropertyChanged(nameof(CacheEntriesLabel));
                OnPropertyChanged(nameof(CacheStatusSummary));
            }
        }
    }
    public string CacheEntriesLabel => LocalizationManager.FormatCacheCount(CacheEntries);
    public string CacheStatusSummary => LocalizationManager.Pick(
        $"Currently holding {CacheEntries} recent translations in RAM · Credentials stored in {SecretStorageBackendName}",
        $"Сейчас в RAM хранится {CacheEntries} недавних переводов · Ключи хранятся в {SecretStorageBackendName}");
    public int LoadedOnnxSessions
    {
        get => _loadedOnnxSessions;
        set
        {
            if (SetProperty(ref _loadedOnnxSessions, value))
                OnPropertyChanged(nameof(HasLoadedOnnxSessions));
        }
    }
    public string TelemetrySummary => string.Format(
        CultureInfo.InvariantCulture,
        LocalizationManager.Pick("{0:0.0} MB RAM · {1:0.0}% CPU", "{0:0.0} МБ RAM · {1:0.0}% CPU"),
        WorkingSetMb,
        CpuPercent);

    // --- Settings API Key ---
    public string ApiKeyStatusMessage { get => _apiKeyStatusMessage; set => SetProperty(ref _apiKeyStatusMessage, value); }
    public bool IsTestingProvider { get => _isTestingProvider; set => SetProperty(ref _isTestingProvider, value); }
    public bool HasSavedKeyForSelectedProvider
    {
        get => _hasSavedKeyForSelectedProvider;
        set { if (SetProperty(ref _hasSavedKeyForSelectedProvider, value)) OnPropertyChanged(nameof(SavedKeyBadgeText)); }
    }
    public string SavedKeyBadgeText => HasSavedKeyForSelectedProvider
        ? LocalizationManager.Pick($"Stored securely in {SecretStorageBackendName}", $"Защищённо хранится в {SecretStorageBackendName}")
        : LocalizationManager.Pick("No key stored", "Ключ не сохранён");

    // --- Commands ---
    public RelayCommand SwapLanguagesCommand { get; }
    public RelayCommand SetQuickRouteCommand { get; }
    public AsyncRelayCommand TranslateWorkspaceCommand { get; }
    public RelayCommand ClearWorkspaceCommand { get; }
    public RelayCommand CopyWorkspaceResultCommand { get; }
    public RelayCommand ToggleQuickThemeCommand { get; }
    public RelayCommand ToggleUiLanguageCommand { get; }
    public RelayCommand NavigateToSettingsCommand { get; }
    public RelayCommand NavigateToTranslatorCommand { get; }
    public RelayCommand RefreshIntegrationsCommand { get; }
    public RelayCommand ResetHotkeysCommand { get; }
    public RelayCommand ClearCacheCommand { get; }
    public RelayCommand UnloadLocalModelsCommand { get; }
    public RelayCommand InsertSampleTextCommand { get; }
    public RelayCommand OpenQuickTranslateCommand { get; }
    public AsyncRelayCommand PreviewOverlayCommand { get; }
    public AsyncRelayCommand TestProviderConnectionCommand { get; }
    public AsyncRelayCommand CheckForUpdatesCommand { get; }
    public AsyncRelayCommand InstallUpdateCommand { get; }
    public RelayCommand CancelUpdateCommand { get; }
    public RelayCommand DismissUpdateBannerCommand { get; }
    public RelayCommand OpenReleaseNotesCommand { get; }

    public MainViewModel(
        SettingsStore settingsStore,
        ISecretStore secretStore,
        TranslationOrchestrator orchestrator,
        MarianModelManager modelManager,
        LocalMarianProvider localProvider,
        GlobalHotkeyManager hotkeyManager,
        UiAutomationInputMonitor liveMonitor,
        GameModeService gameMode,
        ClipboardTextService clipboardService,
        ProcessTelemetryService telemetry,
        AppUpdateService updateService,
        Dispatcher dispatcher)
    {
        _settingsStore = settingsStore;
        _secretStore = secretStore;
        _orchestrator = orchestrator;
        _modelManager = modelManager;
        _localProvider = localProvider;
        _hotkeyManager = hotkeyManager;
        _liveMonitor = liveMonitor;
        _gameMode = gameMode;
        _clipboardService = clipboardService;
        _telemetry = telemetry;
        _updateService = updateService;
        _dispatcher = dispatcher;

        _settings = _settingsStore.Load();
        _settings.StartWithWindows = StartupManager.IsEnabled();
        Overlay.SizeMode = _settings.OverlaySize;

        SwapLanguagesCommand = new RelayCommand(SwapLanguages);
        SetQuickRouteCommand = new RelayCommand(SetQuickRoute);
        TranslateWorkspaceCommand = new AsyncRelayCommand(() => TranslateWorkspaceAsync());
        ClearWorkspaceCommand = new RelayCommand(() => TranslatorInput = string.Empty);
        CopyWorkspaceResultCommand = new RelayCommand(CopyWorkspaceResult);
        ToggleQuickThemeCommand = new RelayCommand(() =>
            ThemeMode = IsDarkThemeActive ? AppThemeMode.Light : AppThemeMode.Dark);
        ToggleUiLanguageCommand = new RelayCommand(() =>
            UiLanguage = UiLanguage == AppUiLanguage.Russian ? AppUiLanguage.English : AppUiLanguage.Russian);
        NavigateToSettingsCommand = new RelayCommand(() => ActiveSection = NavSection.Settings);
        NavigateToTranslatorCommand = new RelayCommand(() => ActiveSection = NavSection.Translator);
        RefreshIntegrationsCommand = new RelayCommand(RefreshRunningIntegrations);
        ResetHotkeysCommand = new RelayCommand(ResetHotkeysToDefaults);
        ClearCacheCommand = new RelayCommand(() =>
        {
            _orchestrator.ClearCache();
            CacheEntries = 0;
        });
        UnloadLocalModelsCommand = new RelayCommand(() =>
        {
            _localProvider.UnloadAllSessions();
            MemoryTrimmer.TrimWorkingSet(compactHeap: true);
            LoadedOnnxSessions = _localProvider.LoadedSessionCount;
            SampleTelemetry();
            _ = RefreshEngineStatusAsync();
        });
        InsertSampleTextCommand = new RelayCommand(param =>
        {
            if (param is string sample && !string.IsNullOrWhiteSpace(sample))
            {
                TranslatorInput = sample;
                _ = TranslateWorkspaceAsync();
            }
        });
        OpenQuickTranslateCommand = new RelayCommand(OpenQuickTranslatePopup);
        PreviewOverlayCommand = new AsyncRelayCommand(PreviewOverlayAsync);
        TestProviderConnectionCommand = new AsyncRelayCommand(TestProviderConnectionAsync);
        CheckForUpdatesCommand = new AsyncRelayCommand(() => CheckForUpdatesAsync(silentOnFailure: false));
        InstallUpdateCommand = new AsyncRelayCommand(InstallAvailableUpdateAsync);
        CancelUpdateCommand = new RelayCommand(() => _updateDownloadCts?.Cancel());
        DismissUpdateBannerCommand = new RelayCommand(() =>
        {
            _isUpdateBannerDismissed = true;
            OnPropertyChanged(nameof(IsUpdateBannerVisible));
            OnPropertyChanged(nameof(IsUpdateTitlebarButtonVisible));
        });
        OpenReleaseNotesCommand = new RelayCommand(OpenReleaseNotes);

        InitializeIntegrations();
        InitializeHotkeys();
        RefreshLocalModelsAndProviderState();

        // Wire Overlay events
        Overlay.ReplaceRequested += () => _ = HandleOverlayReplaceAsync();
        Overlay.UndoRequested += () => _ = HandleOverlayUndoAsync();
        Overlay.CopyRequested += HandleOverlayCopy;
        Overlay.OpenInTranslatorRequested += HandleOverlayOpenInTranslator;
        Overlay.DismissRequested += () => HideOverlayRequested?.Invoke();

        // Wire Quick Translate popup events
        QuickTranslate.InputChanged += _ => TriggerQuickTranslateDebounce();
        QuickTranslate.OptionsChanged += () => TriggerQuickTranslateDebounce(immediate: true);
        QuickTranslate.CopyAndCloseRequested += HandleQuickTranslateCopyAndClose;
        QuickTranslate.PasteIntoTargetRequested += () => _ = HandleQuickTranslatePasteAsync();
        QuickTranslate.DismissRequested += () => HideQuickTranslateRequested?.Invoke();

        // Wire Game Mode auto-detection + aggressive background power/RAM savings
        _gameMode.GameModeChanged += (active, gameName) => _dispatcher.BeginInvoke(() =>
        {
            _activeGameName = gameName;
            IsGameModeActive = active;
            _liveMonitor.SetEnabled(_settings.IsEnabled && _settings.LiveTranslationEnabled && !active);
            if (active)
            {
                _localProvider.UnloadIdleSessions(TimeSpan.FromSeconds(15));
                MemoryTrimmer.TrimWorkingSet(compactHeap: false);
            }
        });
        IsGameModeActive = _gameMode.IsActive;

        // Wire Global Hotkeys & Live UI Automation
        _hotkeyManager.HotkeyPressed += action => _dispatcher.BeginInvoke(() => _ = HandleHotkeyAsync(action));
        _liveMonitor.LiveInputSettled += snapshot => _dispatcher.BeginInvoke(() => _ = HandleLiveInputSettledAsync(snapshot));
        _liveMonitor.LiveInputCleared += () => _dispatcher.BeginInvoke(() =>
        {
            if (Overlay.Mode == OverlayMode.LiveOutgoing && !Overlay.IsPinned)
                HideOverlayRequested?.Invoke();
        });

        _hotkeyManager.SetPaused(!_settings.IsEnabled);
        ApplyAndRegisterHotkeys();
        _liveMonitor.SetEnabled(_settings.IsEnabled && _settings.LiveTranslationEnabled && !_isGameModeActive);

        // Low-overhead 3-second real telemetry ticker (automatically paused when hidden in tray for 0.00% CPU)
        _telemetryTimer = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (_, _) => SampleTelemetry(), _dispatcher);
        _telemetryTimer.Start();
        SampleTelemetry();

        // Smart idle ONNX model eviction (checked every 15s; 45s default, 15s in Game Mode)
        _localProvider.SessionsUnloaded += () =>
        {
            MemoryTrimmer.TrimWorkingSet(compactHeap: false);
            _dispatcher.BeginInvoke(() =>
            {
                LoadedOnnxSessions = _localProvider.LoadedSessionCount;
                _ = RefreshEngineStatusAsync();
            });
        };
        _idleUnloadTimer = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, (_, _) =>
        {
            var timeout = IsGameModeActive
                ? TimeSpan.FromSeconds(15)
                : TimeSpan.FromSeconds(_settings.LocalModelIdleUnloadSeconds);
            var unloaded = _localProvider.UnloadIdleSessions(timeout);
            if (unloaded > 0)
            {
                LoadedOnnxSessions = _localProvider.LoadedSessionCount;
                SampleTelemetry();
                _ = RefreshEngineStatusAsync();
            }
        }, _dispatcher);
        _idleUnloadTimer.Start();
    }

    public void SetTelemetryTimerActive(bool active)
    {
        if (active)
        {
            SampleTelemetry();
            if (!_telemetryTimer.IsEnabled)
                _telemetryTimer.Start();
        }
        else
        {
            if (_telemetryTimer.IsEnabled)
                _telemetryTimer.Stop();
        }
    }

    public void ArmOverlayDismissHotkey(bool visible) => _hotkeyManager.ArmDismissHotkey(visible);

    public void SaveProviderApiKey(string rawKey)
    {
        var secretKey = GetSecretKeyForProvider(ActiveProvider);
        if (secretKey == null) return;

        var trimmed = rawKey.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            ApiKeyStatusMessage = LocalizationManager.Pick("Enter a valid API key before saving.", "Введите корректный API-ключ перед сохранением.");
            return;
        }

        _secretStore.SetSecret(secretKey, trimmed);
        HasSavedKeyForSelectedProvider = true;
        ApiKeyStatusMessage = LocalizationManager.Pick(
            $"Saved securely via {_secretStore.StorageBackendName}.",
            $"Защищённо сохранено через {_secretStore.StorageBackendName}.");
        _ = RefreshEngineStatusAsync();
    }

    public void ClearProviderApiKey()
    {
        var secretKey = GetSecretKeyForProvider(ActiveProvider);
        if (secretKey == null) return;

        _secretStore.DeleteSecret(secretKey);
        HasSavedKeyForSelectedProvider = false;
        ApiKeyStatusMessage = LocalizationManager.Pick(
            "API key removed from secure storage.",
            "API-ключ удалён из защищённого хранилища.");
        _ = RefreshEngineStatusAsync();
    }

    public async Task DownloadLocalModelAsync(LocalModelItemViewModel item)
    {
        if (item.IsDownloading || item.IsInstalled)
            return;

        var ct = item.BeginDownload();
        try
        {
            var progress = new Progress<ModelDownloadProgress>(p =>
            {
                _dispatcher.BeginInvoke(() =>
                {
                    item.DownloadPercent = Math.Round(p.OverallFraction * 100.0, 1);
                    item.DownloadStatus = $"{p.FileIndex}/{p.TotalFiles} · {p.CurrentFile}";
                });
            });

            await _modelManager.DownloadModelAsync(item.Spec, progress, ct).ConfigureAwait(false);

            await _dispatcher.InvokeAsync(() =>
            {
                item.EndDownload();
                item.DownloadStatus = string.Empty;
                RefreshLocalModelsAndProviderState();
            });
        }
        catch (OperationCanceledException)
        {
            await _dispatcher.InvokeAsync(() =>
            {
                item.EndDownload();
                item.DownloadStatus = LocalizationManager.Pick("Cancelled", "Отменено");
            });
        }
        catch (Exception ex)
        {
            await _dispatcher.InvokeAsync(() =>
            {
                item.EndDownload();
                item.DownloadStatus = $"{LocalizationManager.Pick("Failed", "Ошибка")}: {ex.Message}";
            });
        }
    }

    public void DeleteLocalModel(LocalModelItemViewModel item)
    {
        _localProvider.UnloadAllSessions();
        _modelManager.DeleteModel(item.Spec);
        RefreshLocalModelsAndProviderState();
    }

    public void UpdateHotkeyBinding(HotkeyItemViewModel item, bool alt, bool ctrl, bool shift, bool win, int vk)
    {
        item.IsRecording = false;
        item.Binding = new HotkeyBinding
        {
            Action = item.Action,
            Alt = alt,
            Control = ctrl,
            Shift = shift,
            Win = win,
            VirtualKey = vk
        };

        var stored = _settings.GetHotkey(item.Action);
        stored.Alt = alt;
        stored.Control = ctrl;
        stored.Shift = shift;
        stored.Win = win;
        stored.VirtualKey = vk;

        ApplyAndRegisterHotkeys();
        SaveSettings();
    }

    private void SetQuickRoute(object? param)
    {
        if (param is not string route || !route.Contains(':'))
            return;

        var parts = route.Split(':', 2);
        var src = parts[0].Trim().ToLowerInvariant();
        var tgt = parts[1].Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(src) || string.IsNullOrEmpty(tgt) || tgt == "auto")
            return;

        _settings.SourceLanguageCode = src;
        _settings.TargetLanguageCode = tgt;
        OnPropertyChanged(nameof(SelectedSourceLanguage));
        OnPropertyChanged(nameof(SelectedTargetLanguage));
        OnPropertyChanged(nameof(ActiveRouteBadge));
        SaveSettings();
        TriggerWorkspaceAutoTranslate();
    }

    private void SwapLanguages()
    {
        if (SelectedSourceLanguage.IsAuto)
        {
            // Smart swap when source is Auto: flip target between EN and RU (or detected language)
            var currentTarget = _settings.TargetLanguageCode;
            var fallbackSource = _lastWorkspaceResult != null
                ? LanguageCatalog.FindOrDefault(_lastWorkspaceResult.DetectedSourceLanguage, LanguageCatalog.FindOrDefault("ru"))
                : LanguageCatalog.FindOrDefault(currentTarget == "en" ? "ru" : "en");

            _settings.SourceLanguageCode = currentTarget;
            _settings.TargetLanguageCode = fallbackSource.IsAuto ? "ru" : fallbackSource.Code;
        }
        else
        {
            (_settings.SourceLanguageCode, _settings.TargetLanguageCode) =
                (_settings.TargetLanguageCode, _settings.SourceLanguageCode);
        }

        OnPropertyChanged(nameof(SelectedSourceLanguage));
        OnPropertyChanged(nameof(SelectedTargetLanguage));
        SaveSettings();

        if (!string.IsNullOrWhiteSpace(TranslatorOutput))
        {
            TranslatorInput = TranslatorOutput;
        }
        else
        {
            TriggerWorkspaceAutoTranslate();
        }
    }

    private void TriggerWorkspaceAutoTranslate()
    {
        if (string.IsNullOrWhiteSpace(TranslatorInput))
            return;

        _manualDebounceCts?.Cancel();
        _manualDebounceCts?.Dispose();
        _manualDebounceCts = new CancellationTokenSource();
        var token = _manualDebounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(180, token).ConfigureAwait(false);
                await _dispatcher.InvokeAsync(() => _ = TranslateWorkspaceAsync(token, fromDebounce: true));
            }
            catch (OperationCanceledException) { }
        }, token);
    }

    public async Task TranslateWorkspaceAsync(CancellationToken ct = default, bool fromDebounce = false)
    {
        if (!fromDebounce)
        {
            // Explicit translate cancels any pending auto-translate timer so it never supersedes this run
            _manualDebounceCts?.Cancel();
            _manualDebounceCts?.Dispose();
            _manualDebounceCts = null;
        }

        var text = TranslatorInput;
        if (string.IsNullOrWhiteSpace(text))
            return;

        IsManualTranslating = true;
        TranslatorError = string.Empty;
        TranslatorStyleNote = string.Empty;

        try
        {
            var req = new TranslationRequest(
                text,
                _settings.SourceLanguageCode,
                _settings.TargetLanguageCode,
                _settings.Style,
                _settings.ActiveProvider,
                ContextAppName: "Relay Translator",
                UseEnglishSlangOutput: _settings.UseEnglishSlangOutput);

            var res = await _orchestrator.TranslateAsync(req, TranslationChannel.ManualTranslator, ct);
            _lastWorkspaceResult = res;
            TranslatorOutput = res.TranslatedText;
            UpdateWorkspaceResultBadges(res);
            CacheEntries = _orchestrator.CacheEntryCount;
            LoadedOnnxSessions = _localProvider.LoadedSessionCount;
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer edit
        }
        catch (Exception ex)
        {
            TranslatorError = ex.Message;
        }
        finally
        {
            IsManualTranslating = false;
        }
    }

    private async void CopyWorkspaceResult()
    {
        if (string.IsNullOrWhiteSpace(TranslatorOutput)) return;
        ClipboardTextService.TrySetClipboardText(TranslatorOutput);
        TranslatorJustCopied = true;
        await Task.Delay(1400);
        TranslatorJustCopied = false;
    }

    private async Task PreviewOverlayAsync()
    {
        var sampleText = !string.IsNullOrWhiteSpace(TranslatorInput)
            ? TranslatorInput
            : "Привет, во что сегодня будем играть?";

        var anchor = ScreenPositionHelper.GetCaretOrCursorAnchor(IntPtr.Zero);
        Overlay.ShowLoading(OverlayMode.LiveOutgoing, sampleText, _settings.TargetLanguageCode, _settings.Style, "Discord");
        ShowOverlayRequested?.Invoke(anchor);

        try
        {
            var req = new TranslationRequest(
                sampleText,
                _settings.SourceLanguageCode,
                _settings.TargetLanguageCode,
                _settings.Style,
                _settings.ActiveProvider,
                ContextAppName: "Discord",
                UseEnglishSlangOutput: _settings.UseEnglishSlangOutput);

            var res = await _orchestrator.TranslateAsync(req, TranslationChannel.OverlayAction);
            Overlay.ShowResult(res, OverlayMode.LiveOutgoing, sampleText, canReplace: true, canUndo: _clipboardService.CanUndo);
            CacheEntries = _orchestrator.CacheEntryCount;
            LoadedOnnxSessions = _localProvider.LoadedSessionCount;
        }
        catch (Exception ex)
        {
            Overlay.ShowError(ex.Message, sampleText);
        }
    }

    private async Task TestProviderConnectionAsync()
    {
        IsTestingProvider = true;
        ApiKeyStatusMessage = LocalizationManager.Pick("Testing translation engine...", "Проверка движка перевода...");
        try
        {
            var req = new TranslationRequest(
                "Hello, are you ready for the match?",
                "en",
                _settings.TargetLanguageCode == "en" ? "ru" : _settings.TargetLanguageCode,
                _settings.Style,
                _settings.ActiveProvider,
                "Connection Test");

            var res = await _orchestrator.TranslateAsync(req, TranslationChannel.ManualTranslator);
            ApiKeyStatusMessage = LocalizationManager.Pick(
                $"Connected · \"{res.TranslatedText}\" ({res.LatencyMs} ms)",
                $"Подключено · «{res.TranslatedText}» ({res.LatencyMs} мс)");
        }
        catch (Exception ex)
        {
            ApiKeyStatusMessage = ex.Message;
        }
        finally
        {
            IsTestingProvider = false;
            await RefreshEngineStatusAsync();
        }
    }

    private async Task HandleHotkeyAsync(HotkeyAction action)
    {
        if (action == HotkeyAction.OpenRelayWindow)
        {
            ActivateMainWindowRequested?.Invoke();
            return;
        }

        if (action == HotkeyAction.QuickTranslatePopup)
        {
            OpenQuickTranslatePopup();
            return;
        }

        if (action == HotkeyAction.DismissOverlay)
        {
            HideOverlayRequested?.Invoke();
            HideQuickTranslateRequested?.Invoke();
            return;
        }

        if (action == HotkeyAction.ToggleLiveTranslation)
        {
            LiveTranslationEnabled = !LiveTranslationEnabled;
            Overlay.ShowStatusNotice(
                LiveTranslationEnabled
                    ? LocalizationManager.Pick("LIVE ON", "LIVE ВКЛ")
                    : LocalizationManager.Pick("LIVE OFF", "LIVE ВЫКЛ"),
                LiveTranslationEnabled
                    ? LocalizationManager.Pick(
                        "Live Translation active — pause briefly while typing to preview translations.",
                        "Live-перевод включён — сделайте короткую паузу при наборе для предпросмотра.")
                    : LocalizationManager.Pick("Live Translation paused.", "Live-перевод приостановлен."));
            ShowOverlayRequested?.Invoke(null);
            await Task.Delay(1800);
            if (Overlay.Mode == OverlayMode.StatusNotice)
                HideOverlayRequested?.Invoke();
            return;
        }

        if (!IsEnabled) return;

        var activeApp = AppIntegrationRegistry.DetectForegroundApp();
        var appSettings = _settings.GetIntegration(activeApp.Descriptor.Id);
        if (!appSettings.Enabled)
            return;

        var effective = ResolveEffectiveOptions(activeApp);

        var anchor = _settings.AutoPositionOverlayNearInput
            ? ScreenPositionHelper.GetCaretOrCursorAnchor(activeApp.WindowHandle)
            : (ScreenAnchor?)null;

        if (action == HotkeyAction.TranslateSelection)
        {
            var selected = await _clipboardService.CaptureSelectedTextAsync(_settings.RestoreClipboardAfterAction);
            if (string.IsNullOrWhiteSpace(selected))
            {
                Overlay.ShowStatusNotice(
                    LocalizationManager.Pick("SELECT TEXT", "ВЫДЕЛИТЕ ТЕКСТ"),
                    LocalizationManager.Pick(
                        "Highlight a message first, then press your translate shortcut.",
                        "Сначала выделите сообщение, затем нажмите горячую клавишу перевода."));
                ShowOverlayRequested?.Invoke(anchor);
                return;
            }

            Overlay.ShowLoading(OverlayMode.Incoming, selected, effective.TargetLanguageCode, effective.Style, activeApp.Descriptor.Name);
            ShowOverlayRequested?.Invoke(anchor);

            try
            {
                // Incoming highlight always auto-detects source language cleanly so Smart Detection routes into native language
                var req = new TranslationRequest(
                    selected,
                    "auto",
                    effective.TargetLanguageCode,
                    effective.Style,
                    effective.Provider,
                    activeApp.Descriptor.Name,
                    effective.UseEnglishSlang);

                var res = await _orchestrator.TranslateAsync(req, TranslationChannel.OverlayAction);
                Overlay.ShowResult(res, OverlayMode.Incoming, selected, canReplace: false, canUndo: false);
                CacheEntries = _orchestrator.CacheEntryCount;
            }
            catch (Exception ex)
            {
                Overlay.ShowError(ex.Message, selected);
            }
        }
        else if (action == HotkeyAction.TranslateAndReplaceSelection)
        {
            // If Live Translation already prepared a preview for the focused input box, replace immediately
            if (Overlay.Mode == OverlayMode.LiveOutgoing &&
                Overlay.ActiveLiveSnapshot is { } liveSnap &&
                liveSnap.TargetWindowHandle == activeApp.WindowHandle &&
                !string.IsNullOrWhiteSpace(Overlay.TranslatedText) &&
                !Overlay.IsLoading)
            {
                await HandleOverlayReplaceAsync();
                return;
            }

            // Auto-select full draft line via Ctrl+A when nothing was manually highlighted (essential for Roblox/game chat!)
            var (selected, selectedAll) = await _clipboardService.CaptureSelectedOrDraftTextAsync(
                allowSelectAllFallback: true,
                restoreClipboard: _settings.RestoreClipboardAfterAction);

            if (string.IsNullOrWhiteSpace(selected))
            {
                Overlay.ShowStatusNotice(
                    LocalizationManager.Pick("TYPE OR SELECT", "ВВЕДИТЕ ТЕКСТ"),
                    LocalizationManager.Pick(
                        "Type in a chat box or highlight text, then press Alt+G to translate & replace.",
                        "Введите сообщение в чате или выделите текст, затем нажмите Alt+G для замены."));
                ShowOverlayRequested?.Invoke(anchor);
                return;
            }

            Overlay.ShowLoading(OverlayMode.LiveOutgoing, selected, effective.TargetLanguageCode, effective.Style, activeApp.Descriptor.Name);
            ShowOverlayRequested?.Invoke(anchor);

            try
            {
                var req = new TranslationRequest(
                    selected,
                    _settings.SourceLanguageCode,
                    effective.TargetLanguageCode,
                    effective.Style,
                    effective.Provider,
                    activeApp.Descriptor.Name,
                    effective.UseEnglishSlang);

                var res = await _orchestrator.TranslateAsync(req, TranslationChannel.OverlayAction);
                _liveMonitor.SuppressNextForText(res.TranslatedText);

                var replaced = await _clipboardService.PasteReplacementAsync(
                    activeApp.WindowHandle,
                    selected,
                    res.TranslatedText,
                    selectAllFirst: selectedAll,
                    restoreClipboard: _settings.RestoreClipboardAfterAction);

                Overlay.ShowResult(res, OverlayMode.ReplacedFeedback, selected, canReplace: false, canUndo: replaced);
                CacheEntries = _orchestrator.CacheEntryCount;
            }
            catch (Exception ex)
            {
                Overlay.ShowError(ex.Message, selected);
            }
        }
    }

    private async Task HandleLiveInputSettledAsync(LiveInputSnapshot snapshot)
    {
        if (!IsEnabled || !LiveTranslationEnabled || IsGameModeActive)
            return;

        var effective = ResolveEffectiveOptions(snapshot.AppContext);

        Overlay.ShowLoading(
            OverlayMode.LiveOutgoing,
            snapshot.Text,
            effective.TargetLanguageCode,
            effective.Style,
            snapshot.AppContext.Descriptor.Name,
            snapshot);

        ShowOverlayRequested?.Invoke(_settings.AutoPositionOverlayNearInput ? snapshot.Anchor : null);

        try
        {
            var req = new TranslationRequest(
                snapshot.Text,
                _settings.SourceLanguageCode,
                effective.TargetLanguageCode,
                effective.Style,
                effective.Provider,
                snapshot.AppContext.Descriptor.Name,
                effective.UseEnglishSlang);

            var res = await _orchestrator.TranslateAsync(req, TranslationChannel.LivePreview);

            // If detected language already matches target language, don't clutter the user's screen
            if (string.Equals(res.TranslatedText.Trim(), snapshot.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                HideOverlayRequested?.Invoke();
                return;
            }

            Overlay.ShowResult(res, OverlayMode.LiveOutgoing, snapshot.Text, canReplace: true, canUndo: _clipboardService.CanUndo);
            CacheEntries = _orchestrator.CacheEntryCount;
        }
        catch (OperationCanceledException)
        {
            // User resumed typing
        }
        catch (Exception ex)
        {
            Overlay.ShowError(ex.Message, snapshot.Text);
        }
    }

    private (string TargetLanguageCode, TranslationStyle Style, bool UseEnglishSlang, TranslationProviderKind Provider)
        ResolveEffectiveOptions(ActiveAppContext app)
    {
        var profile = _settings.GetIntegration(app.Descriptor.Id);
        var target = !string.IsNullOrWhiteSpace(profile.OverrideTargetLanguage)
            ? profile.OverrideTargetLanguage
            : _settings.TargetLanguageCode;
        var style = profile.OverrideStyle ?? _settings.Style;
        var slang = profile.OverrideUseEnglishSlang ?? _settings.UseEnglishSlangOutput;
        var provider = (IsGameModeActive && _settings.GameModePreferFastOnline && _settings.AllowCloudProviders)
            ? TranslationProviderKind.MyMemoryFreeOnline
            : _settings.ActiveProvider;
        return (target, style, slang, provider);
    }

    private void OpenQuickTranslatePopup()
    {
        var fg = AppIntegrationRegistry.DetectForegroundApp();
        _quickTargetApp = fg;
        _quickTargetWindowHandle = fg.WindowHandle;
        var effective = ResolveEffectiveOptions(fg);
        var appLabel = fg.Descriptor.Id == "universal" ? string.Empty : fg.Descriptor.Name;
        if (appLabel.Length > 18) appLabel = appLabel[..18].TrimEnd() + "…";

        QuickTranslate.ResetForSession(effective.TargetLanguageCode, effective.Style, effective.UseEnglishSlang, appLabel);
        ShowQuickTranslateRequested?.Invoke();
    }

    private void TriggerQuickTranslateDebounce(bool immediate = false)
    {
        _quickDebounceCts?.Cancel();
        _quickDebounceCts?.Dispose();
        var text = QuickTranslate.InputText;
        if (string.IsNullOrWhiteSpace(text))
        {
            QuickTranslate.OutputText = string.Empty;
            QuickTranslate.ErrorMessage = string.Empty;
            return;
        }

        _quickDebounceCts = new CancellationTokenSource();
        var token = _quickDebounceCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                if (!immediate)
                    await Task.Delay(180, token).ConfigureAwait(false);
                await _dispatcher.InvokeAsync(() => _ = TranslateQuickPopupAsync(token));
            }
            catch (OperationCanceledException) { }
        }, token);
    }

    private async Task TranslateQuickPopupAsync(CancellationToken ct)
    {
        var text = QuickTranslate.InputText;
        if (string.IsNullOrWhiteSpace(text)) return;

        var app = _quickTargetApp ?? AppIntegrationRegistry.DetectForegroundApp();
        var effective = ResolveEffectiveOptions(app);

        QuickTranslate.IsTranslating = true;
        QuickTranslate.ErrorMessage = string.Empty;
        try
        {
            var req = new TranslationRequest(
                text,
                "auto",
                effective.TargetLanguageCode,
                QuickTranslate.Style,
                effective.Provider,
                app.Descriptor.Name,
                QuickTranslate.UseEnglishSlang);

            var res = await _orchestrator.TranslateAsync(req, TranslationChannel.ManualTranslator, ct);
            QuickTranslate.SetResult(res);
            CacheEntries = _orchestrator.CacheEntryCount;
            LoadedOnnxSessions = _localProvider.LoadedSessionCount;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            QuickTranslate.IsTranslating = false;
            QuickTranslate.ErrorMessage = ex.Message;
        }
    }

    private void HandleQuickTranslateCopyAndClose()
    {
        if (string.IsNullOrWhiteSpace(QuickTranslate.OutputText)) return;
        ClipboardTextService.TrySetClipboardText(QuickTranslate.OutputText);
        QuickTranslate.JustCopied = true;
        HideQuickTranslateRequested?.Invoke();
    }

    private async Task HandleQuickTranslatePasteAsync()
    {
        if (string.IsNullOrWhiteSpace(QuickTranslate.OutputText)) return;
        var text = QuickTranslate.OutputText;
        var targetHwnd = _quickTargetWindowHandle;
        HideQuickTranslateRequested?.Invoke();
        await Task.Delay(70);
        await _clipboardService.PasteReplacementAsync(
            targetHwnd,
            QuickTranslate.InputText,
            text,
            selectAllFirst: false,
            restoreClipboard: _settings.RestoreClipboardAfterAction);
    }

    private async Task HandleOverlayReplaceAsync()
    {
        if (string.IsNullOrWhiteSpace(Overlay.TranslatedText))
            return;

        bool replaced;
        if (Overlay.ActiveLiveSnapshot is { } liveSnap)
        {
            replaced = await _liveMonitor.ReplaceLiveInputAsync(liveSnap, Overlay.TranslatedText);
        }
        else
        {
            var fg = AppIntegrationRegistry.DetectForegroundApp();
            replaced = await _clipboardService.PasteReplacementAsync(
                fg.WindowHandle,
                Overlay.SourceText,
                Overlay.TranslatedText,
                selectAllFirst: false,
                restoreClipboard: _settings.RestoreClipboardAfterAction);
        }

        if (replaced)
        {
            Overlay.Mode = OverlayMode.ReplacedFeedback;
            Overlay.CanReplace = false;
            Overlay.CanUndo = true;
        }
    }

    private async Task HandleOverlayUndoAsync()
    {
        if (await _clipboardService.UndoLastReplacementAsync(_settings.RestoreClipboardAfterAction))
        {
            Overlay.CanUndo = false;
            Overlay.ShowStatusNotice(
                LocalizationManager.Pick("UNDONE", "ОТМЕНЕНО"),
                LocalizationManager.Pick("Restored original text.", "Исходный текст восстановлен."));
            await Task.Delay(1200);
            if (Overlay.Mode == OverlayMode.StatusNotice)
                HideOverlayRequested?.Invoke();
        }
    }

    private void HandleOverlayCopy()
    {
        if (string.IsNullOrWhiteSpace(Overlay.TranslatedText))
            return;
        ClipboardTextService.TrySetClipboardText(Overlay.TranslatedText);
        Overlay.FlashCopiedAsync();
    }

    private void HandleOverlayOpenInTranslator()
    {
        if (!string.IsNullOrWhiteSpace(Overlay.SourceText))
            TranslatorInput = Overlay.SourceText;
        ActiveSection = NavSection.Translator;
        ActivateMainWindowRequested?.Invoke();
    }

    private void InitializeIntegrations()
    {
        Integrations.Clear();
        var running = AppIntegrationRegistry.DetectRunningIntegrationIds();
        foreach (var desc in AppIntegrationRegistry.All)
        {
            var setting = _settings.GetIntegration(desc.Id);
            Integrations.Add(new IntegrationItemViewModel(desc, setting, running.Contains(desc.Id), SaveIntegrations));
        }
    }

    private void RefreshRunningIntegrations()
    {
        var running = AppIntegrationRegistry.DetectRunningIntegrationIds();
        foreach (var item in Integrations)
            item.IsRunning = running.Contains(item.Id);
    }

    private void SaveIntegrations()
    {
        foreach (var item in Integrations)
            item.ApplyTo(_settings.GetIntegration(item.Id));
        SaveSettings();
    }

    private void InitializeHotkeys()
    {
        Hotkeys.Clear();
        Hotkeys.Add(new HotkeyItemViewModel(HotkeyAction.TranslateSelection, _settings.GetHotkey(HotkeyAction.TranslateSelection)));
        Hotkeys.Add(new HotkeyItemViewModel(HotkeyAction.TranslateAndReplaceSelection, _settings.GetHotkey(HotkeyAction.TranslateAndReplaceSelection)));
        Hotkeys.Add(new HotkeyItemViewModel(HotkeyAction.OpenRelayWindow, _settings.GetHotkey(HotkeyAction.OpenRelayWindow)));
        Hotkeys.Add(new HotkeyItemViewModel(HotkeyAction.QuickTranslatePopup, _settings.GetHotkey(HotkeyAction.QuickTranslatePopup)));
        Hotkeys.Add(new HotkeyItemViewModel(HotkeyAction.ToggleLiveTranslation, _settings.GetHotkey(HotkeyAction.ToggleLiveTranslation)));
        Hotkeys.Add(new HotkeyItemViewModel(HotkeyAction.DismissOverlay, _settings.GetHotkey(HotkeyAction.DismissOverlay)));
    }

    private void UpdateWorkspaceResultBadges(TranslationResult res)
    {
        var detectedName = LanguageCatalog.FindOrDefault(res.DetectedSourceLanguage).LocalizedName;
        TranslatorDetectedBadge = $"{LocalizationManager.Pick("Detected", "Определён")} {detectedName} → {res.TargetLanguage.ToUpperInvariant()}";

        var provider = LocalizationManager.ProviderDisplayName(res.ProviderKind);
        if (res.ProviderName.Contains("Instant", StringComparison.OrdinalIgnoreCase))
            provider = LocalizationManager.Pick("Local Instant", "Мгновенный словарь");

        TranslatorMeta = res.FromCache
            ? $"{provider} · {LocalizationManager.Pick("Cached", "Кэш")}"
            : $"{provider} · {res.LatencyMs} {LocalizationManager.Pick("ms", "мс")}";

        if (string.IsNullOrWhiteSpace(res.StyleNote))
        {
            TranslatorStyleNote = string.Empty;
        }
        else if (LocalizationManager.IsRussian)
        {
            TranslatorStyleNote = res.ProviderKind == TranslationProviderKind.LocalMarianOnnx
                ? $"Локальный ONNX · для стиля «{LocalizationManager.StyleName(res.Style)}» используйте Gemini или OpenAI"
                : $"Нейроперевод · для стиля «{LocalizationManager.StyleName(res.Style)}» используйте Gemini или OpenAI";
        }
        else
        {
            TranslatorStyleNote = res.StyleNote;
        }
    }

    private void RefreshAllLocalizedProperties()
    {
        _sourceLanguages = LanguageCatalog.All.ToArray();
        _targetLanguages = LanguageCatalog.TargetLanguages.ToArray();

        OnPropertyChanged(nameof(UiLanguage));
        OnPropertyChanged(nameof(UiLanguageBadge));
        OnPropertyChanged(nameof(SourceLanguages));
        OnPropertyChanged(nameof(TargetLanguages));
        OnPropertyChanged(nameof(SelectedSourceLanguage));
        OnPropertyChanged(nameof(SelectedTargetLanguage));
        OnPropertyChanged(nameof(SelectedNativeLanguage));
        OnPropertyChanged(nameof(GlobalStatusBadge));
        OnPropertyChanged(nameof(GameModeStatusBadge));
        OnPropertyChanged(nameof(SelectedStyleDescription));
        OnPropertyChanged(nameof(SelectedStyleExample));
        OnPropertyChanged(nameof(ActiveRouteBadge));
        OnPropertyChanged(nameof(ActiveProviderDisplayName));
        OnPropertyChanged(nameof(LiveDebounceLabel));
        OnPropertyChanged(nameof(LocalModelIdleUnloadLabel));
        OnPropertyChanged(nameof(TranslatorCharCount));
        OnPropertyChanged(nameof(TranslatorCopyLabel));
        OnPropertyChanged(nameof(CacheEntriesLabel));
        OnPropertyChanged(nameof(CacheStatusSummary));
        OnPropertyChanged(nameof(TelemetrySummary));
        OnPropertyChanged(nameof(SavedKeyBadgeText));

        if (_lastWorkspaceResult != null && !string.IsNullOrWhiteSpace(TranslatorOutput))
            UpdateWorkspaceResultBadges(_lastWorkspaceResult);

        foreach (var hotkey in Hotkeys)
            hotkey.RefreshLocalization();
        foreach (var integration in Integrations)
            integration.RefreshLocalization();
        foreach (var model in LocalModels)
            model.RefreshLocalization();

        Overlay.RefreshLocalization();
        QuickTranslate.RefreshLocalization();
        NotifyUpdateProperties();
        _ = RefreshEngineStatusAsync();
    }

    public async Task CheckForUpdatesOnStartupAsync()
    {
        if (!_settings.CheckForUpdatesOnStartup)
            return;

        await Task.Delay(2400).ConfigureAwait(false);
        await _dispatcher.InvokeAsync(() => _ = CheckForUpdatesAsync(silentOnFailure: true));
    }

    public async Task CheckForUpdatesAsync(bool silentOnFailure)
    {
        if (IsCheckingUpdates || IsDownloadingUpdate)
            return;

        IsCheckingUpdates = true;
        if (!silentOnFailure)
            _updateCheckNote = string.Empty;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var result = await _updateService.CheckForUpdatesAsync(
                CurrentAppVersion,
                AppContext.BaseDirectory,
                cts.Token);

            if (result.IsUpdateAvailable && result.AvailableUpdate != null)
            {
                _isUpdateBannerDismissed = false;
                _updateCheckNote = string.Empty;
                AvailableUpdate = result.AvailableUpdate;
            }
            else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                if (!silentOnFailure)
                {
                    _updateCheckNote = LocalizationManager.Pick(
                        $"Could not check updates: {result.ErrorMessage}",
                        $"Не удалось проверить обновления: {result.ErrorMessage}");
                }
            }
            else
            {
                AvailableUpdate = null;
                if (!silentOnFailure)
                {
                    _updateCheckNote = LocalizationManager.Pick(
                        $"You're on the latest version (Relay {CurrentVersionLabel}).",
                        $"У вас установлена последняя версия (Relay {CurrentVersionLabel}).");
                }
            }
        }
        catch (Exception ex)
        {
            if (!silentOnFailure)
            {
                _updateCheckNote = LocalizationManager.Pick(
                    $"Could not check updates: {ex.Message}",
                    $"Не удалось проверить обновления: {ex.Message}");
            }
        }
        finally
        {
            IsCheckingUpdates = false;
            NotifyUpdateProperties();
        }
    }

    private async Task InstallAvailableUpdateAsync()
    {
        var update = _availableUpdate;
        if (update == null || IsDownloadingUpdate)
            return;

        _isUpdateBannerDismissed = false;
        OnPropertyChanged(nameof(IsUpdateBannerVisible));

        _updateDownloadCts?.Cancel();
        _updateDownloadCts?.Dispose();
        _updateDownloadCts = new CancellationTokenSource();
        var ct = _updateDownloadCts.Token;

        IsDownloadingUpdate = true;
        UpdateDownloadPercent = 0;
        _updateProgressDetail = LocalizationManager.Pick("Connecting to GitHub...", "Подключение к GitHub...");
        NotifyUpdateProperties();

        try
        {
            var progress = new Progress<UpdateDownloadProgress>(p =>
            {
                _dispatcher.BeginInvoke(() =>
                {
                    UpdateDownloadPercent = Math.Round(p.Fraction * 100.0, 1);
                    if (p.Stage == "extracting")
                    {
                        _updateProgressDetail = LocalizationManager.Pick(
                            "Extracting update and preparing restart...",
                            "Распаковка обновления и подготовка перезапуска...");
                    }
                    else
                    {
                        var dlMb = p.BytesDownloaded / (1024.0 * 1024.0);
                        var totMb = p.TotalBytes / (1024.0 * 1024.0);
                        var unit = LocalizationManager.Pick("MB", "МБ");
                        _updateProgressDetail = p.TotalBytes > 0
                            ? string.Format(
                                CultureInfo.InvariantCulture,
                                LocalizationManager.Pick("Downloading {0:0}% · {1:0.0} / {2:0.0} {3}", "Скачивание {0:0}% · {1:0.0} / {2:0.0} {3}"),
                                p.Fraction * 100.0, dlMb, totMb, unit)
                            : string.Format(
                                CultureInfo.InvariantCulture,
                                LocalizationManager.Pick("Downloading {0:0.0} {1}...", "Скачивание {0:0.0} {1}..."),
                                dlMb, unit);
                    }
                    OnPropertyChanged(nameof(UpdateDetailText));
                    OnPropertyChanged(nameof(UpdateStatusSummary));
                });
            });

            var stagingDir = await _updateService.DownloadAndExtractUpdateAsync(update, progress, ct);

            _localProvider.UnloadAllSessions();
            AppUpdateService.LaunchUpdateApplier(
                stagingDir,
                AppContext.BaseDirectory,
                update.ParsedVersion.ToString(3),
                Environment.ProcessId);

            ExitForUpdateRequested?.Invoke();
        }
        catch (OperationCanceledException)
        {
            _updateProgressDetail = string.Empty;
            _updateCheckNote = LocalizationManager.Pick("Update cancelled.", "Обновление отменено.");
        }
        catch (Exception ex)
        {
            _updateProgressDetail = string.Empty;
            _updateCheckNote = LocalizationManager.Pick(
                $"Update failed: {ex.Message}",
                $"Ошибка обновления: {ex.Message}");
        }
        finally
        {
            IsDownloadingUpdate = false;
            _updateDownloadCts?.Dispose();
            _updateDownloadCts = null;
            NotifyUpdateProperties();
        }
    }

    private void OpenReleaseNotes()
    {
        var url = _availableUpdate?.ReleasePageUrl ?? "https://github.com/wot3p/relay/releases/latest";
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    public void SetSimulatedUpdateForAudit(AppUpdateInfo? simulated)
    {
        _isUpdateBannerDismissed = false;
        _updateCheckNote = string.Empty;
        _updateProgressDetail = string.Empty;
        AvailableUpdate = simulated;
    }

    private void NotifyUpdateProperties()
    {
        OnPropertyChanged(nameof(IsUpdateAvailable));
        OnPropertyChanged(nameof(IsUpdateBannerVisible));
        OnPropertyChanged(nameof(IsUpdateTitlebarButtonVisible));
        OnPropertyChanged(nameof(CanStartUpdateInstall));
        OnPropertyChanged(nameof(UpdateHeadline));
        OnPropertyChanged(nameof(UpdateTitlebarLabel));
        OnPropertyChanged(nameof(UpdateDetailText));
        OnPropertyChanged(nameof(UpdateStatusSummary));
    }

    private void ApplyAndRegisterHotkeys()
    {
        var statuses = _hotkeyManager.ApplyBindings(_settings.Hotkeys);
        var map = statuses.ToDictionary(s => s.Action);
        foreach (var vm in Hotkeys)
        {
            if (map.TryGetValue(vm.Action, out var st))
                vm.ApplyStatus(st);
        }
    }

    private void ResetHotkeysToDefaults()
    {
        _settings.Hotkeys = HotkeyBinding.CreateDefaults();
        foreach (var vm in Hotkeys)
        {
            vm.IsRecording = false;
            vm.Binding = _settings.GetHotkey(vm.Action).Clone();
        }
        ApplyAndRegisterHotkeys();
        SaveSettings();
    }

    private void RefreshLocalModelsAndProviderState()
    {
        var infos = _modelManager.ListModels();
        if (LocalModels.Count == 0)
        {
            foreach (var info in infos)
                LocalModels.Add(new LocalModelItemViewModel(info));
        }
        else
        {
            for (int i = 0; i < infos.Count && i < LocalModels.Count; i++)
            {
                LocalModels[i].IsInstalled = infos[i].IsInstalled;
                LocalModels[i].SizeOnDiskBytes = infos[i].SizeOnDiskBytes;
            }
        }

        var secretKey = GetSecretKeyForProvider(ActiveProvider);
        HasSavedKeyForSelectedProvider = secretKey != null && _secretStore.HasSecret(secretKey);
        LoadedOnnxSessions = _localProvider.LoadedSessionCount;
        _ = RefreshEngineStatusAsync();
    }

    private async Task RefreshEngineStatusAsync()
    {
        try
        {
            var provider = _orchestrator.GetProvider(_settings.ActiveProvider);
            var status = await provider.GetStatusAsync();
            var installedLocalCount = _modelManager.ListModels().Count(m => m.IsInstalled);
            var formatted = LocalizationManager.FormatEngineStatus(
                _settings.ActiveProvider,
                status,
                installedLocalCount,
                _localProvider.LoadedSessionCount,
                _settings.GeminiModel,
                _settings.OpenAiModel);
            await _dispatcher.InvokeAsync(() =>
            {
                ActiveEngineReady = status.IsReady;
                ActiveEngineStatusText = formatted;
            });
        }
        catch (Exception ex)
        {
            ActiveEngineReady = false;
            ActiveEngineStatusText = ex.Message;
        }
    }

    private void SampleTelemetry()
    {
        var snap = _telemetry.Sample();
        WorkingSetMb = snap.WorkingSetMb;
        PrivateMemoryMb = snap.PrivateMemoryMb;
        CpuPercent = snap.CpuPercent;
        CacheEntries = _orchestrator.CacheEntryCount;
        LoadedOnnxSessions = _localProvider.LoadedSessionCount;
    }

    private void SaveSettings() => _settingsStore.Save(_settings);

    private static string? GetSecretKeyForProvider(TranslationProviderKind kind) => kind switch
    {
        TranslationProviderKind.Gemini => SecretKeys.GeminiApiKey,
        TranslationProviderKind.OpenAi => SecretKeys.OpenAiApiKey,
        TranslationProviderKind.DeepL => SecretKeys.DeepLApiKey,
        TranslationProviderKind.GoogleCloud => SecretKeys.GoogleCloudApiKey,
        _ => null
    };

    public void Dispose()
    {
        _telemetryTimer.Stop();
        _idleUnloadTimer.Stop();
        _manualDebounceCts?.Cancel();
        _manualDebounceCts?.Dispose();
        _quickDebounceCts?.Cancel();
        _quickDebounceCts?.Dispose();
        _updateDownloadCts?.Cancel();
        _updateDownloadCts?.Dispose();
    }
}
