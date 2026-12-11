using System.Globalization;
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
    private ProfileChoice<string?> _selectedTargetLanguage;
    private ProfileChoice<TranslationStyle?> _selectedStyle;
    private ProfileChoice<bool?> _selectedSlangMode;

    public static IReadOnlyList<ProfileChoice<string?>> TargetLanguageChoices { get; } = BuildTargetLanguageChoices();

    public static IReadOnlyList<ProfileChoice<TranslationStyle?>> StyleChoices { get; } =
    [
        new("Global default", null),
        new("Natural", TranslationStyle.Natural),
        new("Casual", TranslationStyle.Casual),
        new("Gaming", TranslationStyle.Gaming),
        new("Professional", TranslationStyle.Professional),
        new("Literal", TranslationStyle.Literal)
    ];

    public static IReadOnlyList<ProfileChoice<bool?>> SlangChoices { get; } =
    [
        new("Global default", null),
        new("US Slang On", true),
        new("US Slang Off", false)
    ];

    private static IReadOnlyList<ProfileChoice<string?>> BuildTargetLanguageChoices()
    {
        var list = new List<ProfileChoice<string?>> { new("Global default", null) };
        foreach (var lang in LanguageCatalog.TargetLanguages)
            list.Add(new ProfileChoice<string?>(lang.EnglishName, lang.Code));
        return list;
    }

    public AppIntegrationDescriptor Descriptor { get; }

    public string Id => Descriptor.Id;
    public string Name => Descriptor.Name;
    public string Category => Descriptor.Category;
    public string MechanismLabel => Descriptor.MechanismLabel;
    public string CapabilitiesSummary => Descriptor.CapabilitiesSummary;
    public string TechnicalBoundaryNote => Descriptor.TechnicalBoundaryNote;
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
        ? "Always available"
        : (IsRunning ? "Running" : "Not running");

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
                parts.Add(SelectedStyle.Value.Value.ToString());
            if (SelectedSlangMode.Value == true)
                parts.Add("US Slang");
            else if (SelectedSlangMode.Value == false)
                parts.Add("Standard EN");
            return parts.Count > 0 ? string.Join(" · ", parts) : "Global defaults";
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

        _selectedTargetLanguage = TargetLanguageChoices.FirstOrDefault(c =>
            string.Equals(c.Value, setting.OverrideTargetLanguage, StringComparison.OrdinalIgnoreCase)) ?? TargetLanguageChoices[0];
        _selectedStyle = StyleChoices.FirstOrDefault(c => c.Value == setting.OverrideStyle) ?? StyleChoices[0];
        _selectedSlangMode = SlangChoices.FirstOrDefault(c => c.Value == setting.OverrideUseEnglishSlang) ?? SlangChoices[0];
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
    public string Title { get; }
    public string Description { get; }

    public HotkeyBinding Binding
    {
        get => _binding;
        set
        {
            if (SetProperty(ref _binding, value))
                OnPropertyChanged(nameof(GestureDisplay));
        }
    }

    public string GestureDisplay => IsRecording ? "Press keys..." : Binding.GestureDisplay;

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

    public HotkeyItemViewModel(HotkeyAction action, string title, string description, HotkeyBinding binding)
    {
        Action = action;
        Title = title;
        Description = description;
        _binding = binding.Clone();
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
    public string DisplayName => Spec.DisplayName;
    public string RepoName => Spec.HuggingFaceRepo;
    public string EstimatedSizeLabel => IsInstalled && SizeOnDiskBytes > 0
        ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB on disk", SizeOnDiskBytes / (1024.0 * 1024.0))
        : $"~{Spec.EstimatedSizeMb} MB quantized ONNX";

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

    public CancellationToken BeginDownload()
    {
        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        IsDownloading = true;
        DownloadPercent = 0;
        DownloadStatus = "Connecting...";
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
