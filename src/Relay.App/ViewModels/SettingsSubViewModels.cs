using System.Globalization;
using Relay.App.Services;
using Relay.Core.Models;
using Relay.Core.Providers.LocalOnnx;
using Relay.Windows.Automation;
using Relay.Windows.Hotkeys;

namespace Relay.App.ViewModels;

public sealed record ProfileChoice<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

public sealed class IntegrationItemViewModel : ViewModelBase
{
    private readonly Action _onChanged;
    private bool _isRunning;
    private bool _enabled;
    private bool _allowLiveUiAutomation;
    private IReadOnlyList<ProfileChoice<string?>> _targetLanguageChoices;
    private IReadOnlyList<ProfileChoice<TranslationStyle?>> _styleChoices;
    private IReadOnlyList<ProfileChoice<bool?>> _slangChoices;
    private ProfileChoice<string?> _selectedTargetLanguage;
    private ProfileChoice<TranslationStyle?> _selectedStyle;
    private ProfileChoice<bool?> _selectedSlangMode;

    public IReadOnlyList<ProfileChoice<string?>> TargetLanguageChoices => _targetLanguageChoices;
    public IReadOnlyList<ProfileChoice<TranslationStyle?>> StyleChoices => _styleChoices;
    public IReadOnlyList<ProfileChoice<bool?>> SlangChoices => _slangChoices;

    private static IReadOnlyList<ProfileChoice<string?>> BuildTargetLanguageChoices()
    {
        var list = new List<ProfileChoice<string?>> { new(LocalizationManager.Pick("Global default", "По умолчанию"), null) };
        foreach (var lang in LanguageCatalog.TargetLanguages)
            list.Add(new ProfileChoice<string?>(lang.LocalizedName, lang.Code));
        return list;
    }

    private static IReadOnlyList<ProfileChoice<TranslationStyle?>> BuildStyleChoices() =>
    [
        new(LocalizationManager.Pick("Global default", "По умолчанию"), null),
        new(LocalizationManager.StyleName(TranslationStyle.Natural), TranslationStyle.Natural),
        new(LocalizationManager.StyleName(TranslationStyle.Casual), TranslationStyle.Casual),
        new(LocalizationManager.StyleName(TranslationStyle.Gaming), TranslationStyle.Gaming),
        new(LocalizationManager.StyleName(TranslationStyle.Professional), TranslationStyle.Professional),
        new(LocalizationManager.StyleName(TranslationStyle.Literal), TranslationStyle.Literal)
    ];

    private static IReadOnlyList<ProfileChoice<bool?>> BuildSlangChoices() =>
    [
        new(LocalizationManager.Pick("Global default", "По умолчанию"), null),
        new(LocalizationManager.Pick("US Slang On", "US-сленг вкл."), true),
        new(LocalizationManager.Pick("US Slang Off", "US-сленг выкл."), false)
    ];

    public AppIntegrationDescriptor Descriptor { get; }

    private (string Name, string Category, string Mechanism, string Capabilities, string Boundary) Meta =>
        LocalizationManager.IntegrationMeta(
            Descriptor.Id,
            Descriptor.Name,
            Descriptor.Category,
            Descriptor.MechanismLabel,
            Descriptor.CapabilitiesSummary,
            Descriptor.TechnicalBoundaryNote);

    public string Id => Descriptor.Id;
    public string Name => Meta.Name;
    public string Category => Meta.Category;
    public string MechanismLabel => Meta.Mechanism;
    public string CapabilitiesSummary => Meta.Capabilities;
    public string TechnicalBoundaryNote => Meta.Boundary;
    public bool SupportsDirectLiveUiAutomation => Descriptor.SupportsDirectLiveUiAutomation;

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (SetProperty(ref _isRunning, value))
                OnPropertyChanged(nameof(RunningStatusLabel));
        }
    }

    public string RunningStatusLabel => Id == "universal"
        ? LocalizationManager.Pick("Always available", "Всегда доступен")
        : (IsRunning
            ? LocalizationManager.Pick("Running", "Запущено")
            : LocalizationManager.Pick("Not running", "Не запущено"));

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value))
                _onChanged();
        }
    }

    public bool AllowLiveUiAutomation
    {
        get => _allowLiveUiAutomation;
        set
        {
            var clamped = SupportsDirectLiveUiAutomation && value;
            if (SetProperty(ref _allowLiveUiAutomation, clamped))
                _onChanged();
        }
    }

    public ProfileChoice<string?> SelectedTargetLanguage
    {
        get => _selectedTargetLanguage;
        set
        {
            if (value != null && SetProperty(ref _selectedTargetLanguage, value))
            {
                OnPropertyChanged(nameof(HasCustomProfile));
                OnPropertyChanged(nameof(ProfileSummaryBadge));
                _onChanged();
            }
        }
    }

    public ProfileChoice<TranslationStyle?> SelectedStyle
    {
        get => _selectedStyle;
        set
        {
            if (value != null && SetProperty(ref _selectedStyle, value))
            {
                OnPropertyChanged(nameof(HasCustomProfile));
                OnPropertyChanged(nameof(ProfileSummaryBadge));
                _onChanged();
            }
        }
    }

    public ProfileChoice<bool?> SelectedSlangMode
    {
        get => _selectedSlangMode;
        set
        {
            if (value != null && SetProperty(ref _selectedSlangMode, value))
            {
                OnPropertyChanged(nameof(HasCustomProfile));
                OnPropertyChanged(nameof(ProfileSummaryBadge));
                _onChanged();
            }
        }
    }

    public bool HasCustomProfile =>
        !string.IsNullOrWhiteSpace(SelectedTargetLanguage.Value) ||
        SelectedStyle.Value.HasValue ||
        SelectedSlangMode.Value.HasValue;

    public string ProfileSummaryBadge
    {
        get
        {
            var parts = new List<string>(3);
            if (!string.IsNullOrWhiteSpace(SelectedTargetLanguage.Value))
                parts.Add($"→ {SelectedTargetLanguage.Value.ToUpperInvariant()}");
            if (SelectedStyle.Value.HasValue)
                parts.Add(LocalizationManager.StyleName(SelectedStyle.Value.Value));
            if (SelectedSlangMode.Value == true)
                parts.Add(LocalizationManager.Pick("US Slang", "US-сленг"));
            else if (SelectedSlangMode.Value == false)
                parts.Add(LocalizationManager.Pick("Standard EN", "Обычный EN"));
            return parts.Count > 0 ? string.Join(" · ", parts) : LocalizationManager.Pick("Global defaults", "По умолчанию");
        }
    }

    public IntegrationItemViewModel(
        AppIntegrationDescriptor descriptor,
        AppIntegrationSetting setting,
        bool isRunning,
        Action onChanged)
    {
        Descriptor = descriptor;
        _enabled = setting.Enabled;
        _allowLiveUiAutomation = descriptor.SupportsDirectLiveUiAutomation && setting.AllowLiveUiAutomation;
        _isRunning = isRunning;
        _onChanged = onChanged;

        _targetLanguageChoices = BuildTargetLanguageChoices();
        _styleChoices = BuildStyleChoices();
        _slangChoices = BuildSlangChoices();

        _selectedTargetLanguage = _targetLanguageChoices.FirstOrDefault(c =>
            string.Equals(c.Value, setting.OverrideTargetLanguage, StringComparison.OrdinalIgnoreCase)) ?? _targetLanguageChoices[0];
        _selectedStyle = _styleChoices.FirstOrDefault(c => c.Value == setting.OverrideStyle) ?? _styleChoices[0];
        _selectedSlangMode = _slangChoices.FirstOrDefault(c => c.Value == setting.OverrideUseEnglishSlang) ?? _slangChoices[0];
    }

    public void RefreshLocalization()
    {
        var langVal = _selectedTargetLanguage.Value;
        var styleVal = _selectedStyle.Value;
        var slangVal = _selectedSlangMode.Value;

        _targetLanguageChoices = BuildTargetLanguageChoices();
        _styleChoices = BuildStyleChoices();
        _slangChoices = BuildSlangChoices();

        _selectedTargetLanguage = _targetLanguageChoices.FirstOrDefault(c =>
            string.Equals(c.Value, langVal, StringComparison.OrdinalIgnoreCase)) ?? _targetLanguageChoices[0];
        _selectedStyle = _styleChoices.FirstOrDefault(c => c.Value == styleVal) ?? _styleChoices[0];
        _selectedSlangMode = _slangChoices.FirstOrDefault(c => c.Value == slangVal) ?? _slangChoices[0];

        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Category));
        OnPropertyChanged(nameof(MechanismLabel));
        OnPropertyChanged(nameof(CapabilitiesSummary));
        OnPropertyChanged(nameof(TechnicalBoundaryNote));
        OnPropertyChanged(nameof(RunningStatusLabel));
        OnPropertyChanged(nameof(TargetLanguageChoices));
        OnPropertyChanged(nameof(StyleChoices));
        OnPropertyChanged(nameof(SlangChoices));
        OnPropertyChanged(nameof(SelectedTargetLanguage));
        OnPropertyChanged(nameof(SelectedStyle));
        OnPropertyChanged(nameof(SelectedSlangMode));
        OnPropertyChanged(nameof(ProfileSummaryBadge));
    }

    public void ApplyTo(AppIntegrationSetting setting)
    {
        setting.Enabled = Enabled;
        setting.AllowLiveUiAutomation = SupportsDirectLiveUiAutomation && AllowLiveUiAutomation;
        setting.OverrideTargetLanguage = SelectedTargetLanguage.Value;
        setting.OverrideStyle = SelectedStyle.Value;
        setting.OverrideUseEnglishSlang = SelectedSlangMode.Value;
    }
}

public sealed class HotkeyItemViewModel : ViewModelBase
{
    private HotkeyBinding _binding;
    private HotkeyRegistrationState _state = HotkeyRegistrationState.Registered;
    private string _statusMessage = "Active";
    private bool _isRecording;

    public HotkeyAction Action { get; }
    public string Title => LocalizationManager.HotkeyMeta(Action).Title;
    public string Description => LocalizationManager.HotkeyMeta(Action).Description;

    public HotkeyBinding Binding
    {
        get => _binding;
        set
        {
            if (SetProperty(ref _binding, value))
                OnPropertyChanged(nameof(GestureDisplay));
        }
    }

    public string GestureDisplay => IsRecording
        ? LocalizationManager.Pick("Press keys...", "Нажмите клавиши...")
        : Binding.GestureDisplay;

    public HotkeyRegistrationState State
    {
        get => _state;
        set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(HasConflict));
                OnPropertyChanged(nameof(IsActive));
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsRecording
    {
        get => _isRecording;
        set
        {
            if (SetProperty(ref _isRecording, value))
                OnPropertyChanged(nameof(GestureDisplay));
        }
    }

    public bool HasConflict => State is HotkeyRegistrationState.DuplicateConflict or HotkeyRegistrationState.SystemConflict or HotkeyRegistrationState.InvalidBinding;
    public bool IsActive => State is HotkeyRegistrationState.Registered or HotkeyRegistrationState.OnDemandWhenOverlayVisible;

    public HotkeyItemViewModel(HotkeyAction action, HotkeyBinding binding)
    {
        Action = action;
        _binding = binding.Clone();
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(GestureDisplay));
    }

    public void ApplyStatus(HotkeyRegistrationStatus status)
    {
        State = status.State;
        StatusMessage = status.Message;
    }
}

public sealed class LocalModelItemViewModel : ViewModelBase
{
    private bool _isInstalled;
    private long _sizeOnDiskBytes;
    private bool _isDownloading;
    private double _downloadPercent;
    private string _downloadStatus = string.Empty;
    private CancellationTokenSource? _downloadCts;

    public MarianModelSpec Spec { get; }
    public string PairId => Spec.PairId;
    public string DisplayName => LocalizationManager.LocalModelDisplayName(Spec.SourceCode, Spec.TargetCode, Spec.DisplayName);
    public string RepoName => Spec.HuggingFaceRepo;
    public string EstimatedSizeLabel => IsInstalled && SizeOnDiskBytes > 0
        ? string.Format(
            CultureInfo.InvariantCulture,
            LocalizationManager.Pick("{0:0.0} MB on disk", "{0:0.0} МБ на диске"),
            SizeOnDiskBytes / (1024.0 * 1024.0))
        : LocalizationManager.Pick($"~{Spec.EstimatedSizeMb} MB quantized ONNX", $"~{Spec.EstimatedSizeMb} МБ ONNX");

    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (SetProperty(ref _isInstalled, value))
            {
                OnPropertyChanged(nameof(EstimatedSizeLabel));
                OnPropertyChanged(nameof(CanDownload));
            }
        }
    }

    public long SizeOnDiskBytes
    {
        get => _sizeOnDiskBytes;
        set
        {
            if (SetProperty(ref _sizeOnDiskBytes, value))
                OnPropertyChanged(nameof(EstimatedSizeLabel));
        }
    }

    public bool IsDownloading
    {
        get => _isDownloading;
        set
        {
            if (SetProperty(ref _isDownloading, value))
                OnPropertyChanged(nameof(CanDownload));
        }
    }

    public bool CanDownload => !IsInstalled && !IsDownloading;

    public double DownloadPercent
    {
        get => _downloadPercent;
        set => SetProperty(ref _downloadPercent, value);
    }

    public string DownloadStatus
    {
        get => _downloadStatus;
        set => SetProperty(ref _downloadStatus, value);
    }

    public LocalModelItemViewModel(InstalledModelInfo info)
    {
        Spec = info.Spec;
        _isInstalled = info.IsInstalled;
        _sizeOnDiskBytes = info.SizeOnDiskBytes;
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(EstimatedSizeLabel));
    }

    public CancellationToken BeginDownload()
    {
        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        IsDownloading = true;
        DownloadPercent = 0;
        DownloadStatus = LocalizationManager.Pick("Connecting...", "Подключение...");
        return _downloadCts.Token;
    }

    public void CancelDownload()
    {
        _downloadCts?.Cancel();
    }

    public void EndDownload()
    {
        IsDownloading = false;
        _downloadCts?.Dispose();
        _downloadCts = null;
    }
}
