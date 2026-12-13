using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Relay.App.Services;
using Relay.App.ViewModels;
using Relay.App.Windows;
using Relay.Core.Caching;
using Relay.Core.Models;
using Relay.Core.Providers;
using Relay.Core.Providers.LocalOnnx;
using Relay.Core.Security;
using Relay.Core.Services;
using Relay.Windows.Automation;
using Relay.Windows.Hotkeys;
using Relay.Windows.SystemIntegration;

namespace Relay.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private HttpClient? _httpClient;
    private HttpClient? _updateHttpClient;
    private LocalMarianProvider? _localProvider;
    private TranslationOrchestrator? _orchestrator;
    private GlobalHotkeyManager? _hotkeyManager;
    private UiAutomationInputMonitor? _liveMonitor;
    private GameModeService? _gameModeService;
    private TrayIconService? _trayIcon;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private FloatingOverlayWindow? _overlayWindow;
    private QuickTranslateWindow? _quickTranslateWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
            TryLogStartupError(ex.ExceptionObject?.ToString() ?? "Unknown unhandled exception");
        DispatcherUnhandledException += (_, ex) =>
        {
            TryLogStartupError(ex.Exception.ToString());
            ex.Handled = true;
            Shutdown(1);
        };

        base.OnStartup(e);

        var captureIndex = Array.IndexOf(e.Args, "--capture-ui");
        string? captureDir = captureIndex >= 0 && captureIndex + 1 < e.Args.Length
            ? e.Args[captureIndex + 1]
            : null;
        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        if (captureDir == null)
        {
            _singleInstanceMutex = new Mutex(true, "Local\\RelayDesktopTranslatorSingleInstance", out bool createdNew);
            if (!createdNew)
            {
                Shutdown(0);
                return;
            }
        }

        // Compose application services
        var settingsStore = captureDir != null
            ? new SettingsStore(Path.Combine(captureDir, ".audit-data"))
            : new SettingsStore();
        var initialSettings = settingsStore.Load();

        var secretStore = new WindowsCredentialSecretStore(settingsStore.DataDirectory);
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("RelayDesktopTranslator/1.1");
        _updateHttpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        var updateService = new AppUpdateService(_updateHttpClient);

        Func<RelaySettings> settingsAccessor = () => _mainViewModel?.Settings ?? initialSettings;
        var modelManager = new MarianModelManager(() => _mainViewModel?.Settings.LocalModelsDirectory ?? initialSettings.LocalModelsDirectory);
        _localProvider = new LocalMarianProvider(modelManager, settingsAccessor);

        var providers = new ITranslationProvider[]
        {
            _localProvider,
            new MyMemoryTranslationProvider(_httpClient, settingsAccessor),
            new GeminiTranslationProvider(_httpClient, secretStore, settingsAccessor),
            new OpenAiTranslationProvider(_httpClient, secretStore, settingsAccessor),
            new DeepLTranslationProvider(_httpClient, secretStore, settingsAccessor),
            new GoogleCloudTranslationProvider(_httpClient, secretStore, settingsAccessor)
        };

        var cache = new TranslationCache(capacity: 512);
        _orchestrator = new TranslationOrchestrator(providers, cache, settingsAccessor);

        _hotkeyManager = new GlobalHotkeyManager();
        var clipboardService = new ClipboardTextService();
        _liveMonitor = new UiAutomationInputMonitor(settingsAccessor, clipboardService);
        _gameModeService = new GameModeService(settingsAccessor);
        var telemetry = new ProcessTelemetryService();

        ThemeManager.ApplyDesign(initialSettings.Design, initialSettings.Theme, initialSettings.Backdrop);
        LocalizationManager.ApplyLanguage(initialSettings.UiLanguage);

        _mainViewModel = new MainViewModel(
            settingsStore,
            secretStore,
            _orchestrator,
            modelManager,
            _localProvider,
            _hotkeyManager,
            _liveMonitor,
            _gameModeService,
            clipboardService,
            telemetry,
            updateService,
            Dispatcher);

        _mainViewModel.ExitForUpdateRequested += ExitApplication;

        _mainWindow = new MainWindow(_mainViewModel);
        _overlayWindow = new FloatingOverlayWindow(_mainViewModel.Overlay);

        _overlayWindow.OverlayVisibilityChanged += visible => _mainViewModel.ArmOverlayDismissHotkey(visible);
        _mainViewModel.ShowOverlayRequested += anchor => _overlayWindow.ShowAtAnchor(anchor);
        _mainViewModel.HideOverlayRequested += () => _overlayWindow.DismissAnimated();
        _mainViewModel.ActivateMainWindowRequested += () => _mainWindow.RestoreAndFocus();
        _mainViewModel.ShowQuickTranslateRequested += () =>
        {
            _quickTranslateWindow ??= new QuickTranslateWindow(_mainViewModel.QuickTranslate);
            _quickTranslateWindow.OpenCenteredNearCursor();
        };
        _mainViewModel.HideQuickTranslateRequested += () => _quickTranslateWindow?.ClosePopup();

        // System tray icon & menu
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "relay.ico");
        _trayIcon = new TrayIconService(BuildTrayMenu(), iconPath);
        _trayIcon.UpdateTooltip(LocalizationManager.Pick("Relay — Real-time Desktop Translator", "Relay — Переводчик реального времени"));
        LocalizationManager.LanguageChanged += OnUiLanguageChanged;
        _trayIcon.OpenRequested += () => _mainWindow.RestoreAndFocus();

        MainWindow = _mainWindow;

        if (captureDir != null)
        {
            _ = RunVisualAuditCaptureAsync(captureDir);
            return;
        }

        if (!startMinimized && !initialSettings.StartMinimizedToTray)
        {
            _mainWindow.Show();
        }
        else
        {
            _mainViewModel.SetTelemetryTimerActive(false);
            // Trim initial working set immediately when starting directly in the system tray
            _ = Task.Run(async () =>
            {
                await Task.Delay(500).ConfigureAwait(false);
                MemoryTrimmer.TrimWorkingSet(compactHeap: true);
            });
        }

        // Background GitHub Releases update check (zero startup blocking; shows Update button when newer release exists)
        _ = _mainViewModel.CheckForUpdatesOnStartupAsync();
    }

    private void OnUiLanguageChanged()
    {
        _trayIcon?.UpdateTooltip(LocalizationManager.Pick(
            "Relay — Real-time Desktop Translator",
            "Relay — Переводчик реального времени"));
    }

    private ContextMenu BuildTrayMenu()
    {
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("RelayContextMenu"),
            DataContext = _mainViewModel
        };

        var updateItem = new MenuItem();
        updateItem.SetBinding(HeaderedItemsControl.HeaderProperty, new Binding(nameof(MainViewModel.UpdateTitlebarLabel)));
        updateItem.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(MainViewModel.IsUpdateAvailable))
        {
            Converter = (IValueConverter)FindResource("BoolToVis")
        });
        updateItem.Click += (_, _) =>
        {
            _mainWindow?.RestoreAndFocus();
            _mainViewModel?.InstallUpdateCommand.Execute(null);
        };

        var openItem = new MenuItem { InputGestureText = "Alt+R" };
        openItem.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Str_Tray_Open");
        openItem.Click += (_, _) => _mainWindow?.RestoreAndFocus();

        var quickItem = new MenuItem { InputGestureText = "Alt+Q" };
        quickItem.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Str_Tray_Quick");
        quickItem.Click += (_, _) => _mainViewModel?.OpenQuickTranslateCommand.Execute(null);

        var translatorItem = new MenuItem();
        translatorItem.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Str_Tray_Translator");
        translatorItem.Click += (_, _) =>
        {
            if (_mainViewModel != null) _mainViewModel.ActiveSection = NavSection.Translator;
            _mainWindow?.RestoreAndFocus();
        };

        var liveItem = new MenuItem { InputGestureText = "Alt+L" };
        liveItem.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Str_Tray_Live");
        liveItem.Click += (_, _) =>
        {
            if (_mainViewModel != null)
                _mainViewModel.LiveTranslationEnabled = !_mainViewModel.LiveTranslationEnabled;
        };

        var gameItem = new MenuItem();
        gameItem.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Str_Tray_GameMode");
        gameItem.Click += (_, _) =>
        {
            if (_mainViewModel != null)
                _mainViewModel.GameModeManualEnabled = !_mainViewModel.GameModeManualEnabled;
        };

        var pauseItem = new MenuItem();
        pauseItem.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Str_Tray_Pause");
        pauseItem.Click += (_, _) =>
        {
            if (_mainViewModel != null)
                _mainViewModel.IsEnabled = !_mainViewModel.IsEnabled;
        };

        var exitItem = new MenuItem();
        exitItem.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Str_Tray_Exit");
        exitItem.Click += (_, _) => ExitApplication();

        menu.Items.Add(updateItem);
        menu.Items.Add(openItem);
        menu.Items.Add(quickItem);
        menu.Items.Add(translatorItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(liveItem);
        menu.Items.Add(gameItem);
        menu.Items.Add(pauseItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);

        return menu;
    }

    private void ExitApplication()
    {
        if (_mainWindow != null)
            _mainWindow.AllowActualClose = true;
        Shutdown(0);
    }

    /// <summary>
    /// Captures crisp live visual renders of every screen, theme, and the floating overlay
    /// for automated visual quality verification.
    /// </summary>
    private async Task RunVisualAuditCaptureAsync(string outDir)
    {
        try
        {
            Directory.CreateDirectory(outDir);
            if (_mainWindow == null || _mainViewModel == null || _overlayWindow == null)
                return;

            // Use Solid backdrop for deterministic offscreen bitmap rendering while keeping full styling
            _mainViewModel.UiLanguage = AppUiLanguage.English;
            _mainViewModel.BackdropMode = BackdropStyle.Solid;
            _mainViewModel.ThemeMode = AppThemeMode.Dark;
            _mainWindow.Show();
            await Task.Delay(350);

            // 1. Overview (Dark)
            _mainViewModel.ActiveSection = NavSection.Overview;
            await Task.Delay(200);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "01-overview-dark.png"));

            // 2. Translator (Dark) with real game-name & slang translation
            _mainViewModel.ActiveSection = NavSection.Translator;
            _mainViewModel.SelectedSourceLanguage = LanguageCatalog.FindOrDefault("ru");
            _mainViewModel.SelectedTargetLanguage = LanguageCatalog.FindOrDefault("en");
            _mainViewModel.SelectedStyle = TranslationStyle.Gaming;
            _mainViewModel.TranslatorInput = "го в роблокс или майнкрафт, у меня есть робуксы 🎮 @alex";
            await _mainViewModel.TranslateWorkspaceAsync();
            await Task.Delay(250);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "02-translator-dark.png"));

            // 3. Integrations (Dark)
            _mainViewModel.ActiveSection = NavSection.Integrations;
            await Task.Delay(200);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "03-integrations-dark.png"));

            // Measure <1ms Instant fast-path + warm ONNX KV-Cache latency BEFORE switching away from Local ONNX
            var instantRes = await _orchestrator!.TranslateAsync(
                new TranslationRequest(
                    "го в роблокс",
                    "ru",
                    "en",
                    TranslationStyle.Gaming,
                    TranslationProviderKind.LocalMarianOnnx,
                    "Discord",
                    UseEnglishSlangOutput: true),
                TranslationChannel.OverlayAction);

            var warmRes = await _orchestrator!.TranslateAsync(
                new TranslationRequest(
                    "Заходи в лобби, начинаем через минуту!",
                    "auto",
                    "en",
                    TranslationStyle.Gaming,
                    TranslationProviderKind.LocalMarianOnnx,
                    "Discord"),
                TranslationChannel.OverlayAction);
            var warmMs = warmRes.LatencyMs;

            // Sample true active ONNX footprint right after warm translation
            var activeSnap = new ProcessTelemetryService().Sample();

            // 4. Settings (Obsidian - 8-Design Gallery & Local ONNX)
            _mainViewModel.ActiveSection = NavSection.Settings;
            await Task.Delay(220);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "04-settings-obsidian.png"));

            // 4b. Settings (Fast Online - Free Zero-Key Panel; switching unloads ONNX cleanly!)
            _mainViewModel.ActiveProvider = TranslationProviderKind.MyMemoryFreeOnline;
            await Task.Delay(200);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "04b-settings-fast-online.png"));
            _mainViewModel.ActiveProvider = TranslationProviderKind.LocalMarianOnnx;

            // 5. Floating Overlay (Obsidian - Outgoing Live Preview)
            var resultText = string.IsNullOrWhiteSpace(_mainViewModel.TranslatorOutput)
                ? warmRes.TranslatedText
                : _mainViewModel.TranslatorOutput;
            _mainViewModel.Overlay.ShowResult(
                new TranslationResult(
                    resultText,
                    "ru",
                    "en",
                    TranslationStyle.Gaming,
                    _mainViewModel.ActiveProviderDisplayName,
                    _mainViewModel.ActiveProvider,
                    warmMs),
                OverlayMode.LiveOutgoing,
                _mainViewModel.TranslatorInput,
                canReplace: true,
                canUndo: true);
            _overlayWindow.ShowAtAnchor(null);
            await Task.Delay(320);
            SaveVisualPng(_overlayWindow, Path.Combine(outDir, "05-overlay-obsidian.png"));

            // 5b. Clean Incoming Overlay
            _mainViewModel.Overlay.ShowResult(
                new TranslationResult(
                    "Что делаешь сейчас? Погнали в Roblox?",
                    "en",
                    "ru",
                    TranslationStyle.Gaming,
                    _mainViewModel.ActiveProviderDisplayName,
                    _mainViewModel.ActiveProvider,
                    warmMs),
                OverlayMode.Incoming,
                "wyd rn? wanna hop on Roblox?",
                canReplace: false,
                canUndo: false);
            await Task.Delay(220);
            SaveVisualPng(_overlayWindow, Path.Combine(outDir, "05b-overlay-incoming.png"));

            // 5c. Quick Translate Mini Popup (Alt+Q)
            _quickTranslateWindow ??= new QuickTranslateWindow(_mainViewModel.QuickTranslate);
            _mainViewModel.QuickTranslate.ResetForSession("en", TranslationStyle.Gaming, true, "Discord");
            _mainViewModel.QuickTranslate.SetPreviewForAudit(
                "wyd rn? wanna hop on Roblox?",
                new TranslationResult(
                    "Что делаешь сейчас? Погнали в Roblox?",
                    "en",
                    "ru",
                    TranslationStyle.Gaming,
                    "Local MarianMT (ONNX)",
                    TranslationProviderKind.LocalMarianOnnx,
                    warmMs));
            _quickTranslateWindow.OpenCenteredNearCursor();
            await Task.Delay(220);
            SaveVisualPng(_quickTranslateWindow, Path.Combine(outDir, "05c-quick-translate.png"));
            _quickTranslateWindow.ClosePopup();

            // Write real measured benchmark telemetry (active ONNX vs unloaded)
            _localProvider!.UnloadAllSessions();
            MemoryTrimmer.TrimWorkingSet(compactHeap: true);
            await Task.Delay(300);
            var unloadedSnap = new ProcessTelemetryService().Sample();
            File.WriteAllText(
                Path.Combine(outDir, "telemetry.txt"),
                $"InstantInput: го в роблокс (US Slang)\n" +
                $"InstantOutput: {instantRes.TranslatedText}\n" +
                $"InstantProvider: {instantRes.ProviderName}\n" +
                $"InstantLatencyMs: {instantRes.LatencyMs}\n" +
                $"RobloxInput: {_mainViewModel.TranslatorInput}\n" +
                $"RobloxOutput: {_mainViewModel.TranslatorOutput}\n" +
                $"WarmTranslationInput: Заходи в лобби, начинаем через минуту!\n" +
                $"WarmTranslationOutput: {warmRes.TranslatedText}\n" +
                $"WarmOnnxLatencyMs: {warmMs}\n" +
                $"ActiveOnnxWorkingSetMb: {activeSnap.WorkingSetMb}\n" +
                $"ActiveOnnxPrivateMb: {activeSnap.PrivateMemoryMb}\n" +
                $"AfterUnloadWorkingSetMb: {unloadedSnap.WorkingSetMb}\n" +
                $"AfterUnloadPrivateMb: {unloadedSnap.PrivateMemoryMb}\n");

            // 6. Responsive stress test at minimum window size (860x560) in widest monospace Terminal theme!
            _mainViewModel.ActiveDesign = DesignPreset.Terminal;
            _mainWindow.Width = 860;
            _mainWindow.Height = 560;
            _mainViewModel.ActiveSection = NavSection.Overview;
            await Task.Delay(260);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "14-narrow-overview-terminal.png"));

            _mainViewModel.ActiveSection = NavSection.Translator;
            await Task.Delay(220);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "15-narrow-translator-terminal.png"));

            _mainViewModel.ActiveSection = NavSection.Integrations;
            await Task.Delay(220);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "16-narrow-integrations-terminal.png"));

            _mainViewModel.ActiveSection = NavSection.Settings;
            await Task.Delay(220);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "17-narrow-settings-terminal.png"));

            // 7. Full Russian UI visual audit (all 8 themes 1040x680 + Overlay + Quick Translate + Narrow 860x560 Terminal)
            MemoryTrimmer.TrimWorkingSet(compactHeap: true);
            await Task.Delay(250);
            var cleanSnap = new ProcessTelemetryService().Sample();
            _mainViewModel.WorkingSetMb = cleanSnap.WorkingSetMb;
            _mainViewModel.CpuPercent = cleanSnap.CpuPercent;
            _mainWindow.Width = 1040;
            _mainWindow.Height = 680;
            _mainViewModel.UiLanguage = AppUiLanguage.Russian;
            _mainViewModel.SelectedStyle = TranslationStyle.Casual;
            _mainViewModel.ActiveSection = NavSection.Overview;

            var allRuThemes = new (DesignPreset Preset, string FileName)[]
            {
                (DesignPreset.Obsidian, "ru-theme-obsidian.png"),
                (DesignPreset.Midnight, "ru-theme-midnight.png"),
                (DesignPreset.Monolith, "ru-theme-monolith.png"),
                (DesignPreset.Espresso, "ru-theme-espresso.png"),
                (DesignPreset.Rosewood, "ru-theme-rosewood.png"),
                (DesignPreset.Terminal, "ru-theme-terminal.png"),
                (DesignPreset.Porcelain, "ru-theme-porcelain.png"),
                (DesignPreset.Alabaster, "ru-theme-alabaster.png"),
            };
            foreach (var (preset, fileName) in allRuThemes)
            {
                _mainViewModel.ActiveDesign = preset;
                await Task.Delay(220);
                SaveVisualPng(_mainWindow, Path.Combine(outDir, fileName));
            }

            _mainViewModel.ActiveDesign = DesignPreset.Obsidian;
            await Task.Delay(240);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "18-ru-overview-obsidian.png"));

            _mainViewModel.ActiveSection = NavSection.Translator;
            await Task.Delay(240);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "19-ru-translator-obsidian.png"));

            _mainViewModel.ActiveSection = NavSection.Integrations;
            await Task.Delay(240);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "20-ru-integrations-obsidian.png"));

            _mainViewModel.ActiveSection = NavSection.Settings;
            await Task.Delay(240);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "21-ru-settings-obsidian.png"));

            // Russian Overlay & Quick Translate
            _mainViewModel.Overlay.ShowResult(
                new TranslationResult(
                    "joining vc in 2 mins, just making coffee",
                    "ru",
                    "en",
                    TranslationStyle.Gaming,
                    _mainViewModel.ActiveProviderDisplayName,
                    _mainViewModel.ActiveProvider,
                    warmMs),
                OverlayMode.LiveOutgoing,
                "Ща зайду в войс через 2 мин, только кофе сделаю",
                canReplace: true,
                canUndo: true);
            _overlayWindow.ShowAtAnchor(null);
            await Task.Delay(280);
            SaveVisualPng(_overlayWindow, Path.Combine(outDir, "22-ru-overlay-obsidian.png"));
            _overlayWindow.DismissAnimated();

            _mainViewModel.QuickTranslate.ResetForSession("en", TranslationStyle.Gaming, true, "Discord");
            _mainViewModel.QuickTranslate.SetPreviewForAudit(
                "yo we need 1 for mirage premier, u down?",
                new TranslationResult(
                    "Эй, нужен +1 на Mirage в Премьер, пойдёшь?",
                    "en",
                    "ru",
                    TranslationStyle.Gaming,
                    _mainViewModel.ActiveProviderDisplayName,
                    TranslationProviderKind.LocalMarianOnnx,
                    warmMs));
            _quickTranslateWindow.OpenCenteredNearCursor();
            await Task.Delay(240);
            SaveVisualPng(_quickTranslateWindow, Path.Combine(outDir, "23-ru-quick-translate.png"));
            _quickTranslateWindow.ClosePopup();

            // Narrow 860x560 Terminal stress test in Russian
            _mainViewModel.ActiveDesign = DesignPreset.Terminal;
            _mainWindow.Width = 860;
            _mainWindow.Height = 560;
            _mainViewModel.ActiveSection = NavSection.Overview;
            await Task.Delay(260);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "24-ru-narrow-overview-terminal.png"));

            _mainViewModel.ActiveSection = NavSection.Settings;
            await Task.Delay(240);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "25-ru-narrow-settings-terminal.png"));

            // 8. Visual verification of Auto-Update banner & titlebar Update button in Russian
            _mainWindow.Width = 1040;
            _mainWindow.Height = 680;
            _mainViewModel.ActiveDesign = DesignPreset.Obsidian;
            _mainViewModel.ActiveSection = NavSection.Overview;
            _mainViewModel.SetSimulatedUpdateForAudit(new AppUpdateInfo(
                VersionTag: "v1.2.0",
                ParsedVersion: new Version(1, 2, 0),
                ReleaseTitle: "Relay 1.2.0",
                ReleaseNotes: "Update preview",
                ReleasePageUrl: "https://github.com/wot3p/relay/releases/latest",
                DownloadUrl: "https://github.com/wot3p/relay/releases/download/v1.2.0/Relay-1.2.0-win-x64-update.zip",
                AssetFileName: "Relay-1.2.0-win-x64-update.zip",
                AssetSizeBytes: 54_800_000,
                IsIncrementalAppOnly: true));
            await Task.Delay(260);
            SaveVisualPng(_mainWindow, Path.Combine(outDir, "26-ru-update-banner.png"));
            _mainViewModel.SetSimulatedUpdateForAudit(null);

            // Restore defaults cleanly
            _mainWindow.Width = 1040;
            _mainWindow.Height = 680;
            _mainViewModel.ActiveDesign = DesignPreset.Obsidian;
            _mainViewModel.BackdropMode = BackdropStyle.Mica;
            _mainViewModel.SelectedSourceLanguage = LanguageCatalog.Auto;
            _mainViewModel.TranslatorInput = string.Empty;
        }
        catch (Exception ex)
        {
            TryLogStartupError(ex.ToString());
        }
        finally
        {
            ExitApplication();
        }
    }

    private static void TryLogStartupError(string message)
    {
        try
        {
            var logPath = Path.Combine(AppContext.BaseDirectory, "relay-error.log");
            File.AppendAllText(logPath, $"[{DateTime.UtcNow:O}] {message}{Environment.NewLine}");
        }
        catch { }
    }

    private static void SaveVisualPng(Window window, string filePath)
    {
        window.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(window);
        int width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX));
        int height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY));

        var rtb = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        rtb.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        encoder.Save(fs);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        LocalizationManager.LanguageChanged -= OnUiLanguageChanged;
        _quickTranslateWindow?.Close();
        _trayIcon?.Dispose();
        _gameModeService?.Dispose();
        _liveMonitor?.Dispose();
        _hotkeyManager?.Dispose();
        _mainViewModel?.Dispose();
        _orchestrator?.Dispose();
        _localProvider?.Dispose();
        _updateHttpClient?.Dispose();
        _httpClient?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
