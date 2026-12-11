using System.Windows;
using Relay.Core.Models;
using Relay.Windows.Automation;

namespace Relay.App.ViewModels;

public enum OverlayMode
{
    Incoming = 0,
    LiveOutgoing = 1,
    ReplacedFeedback = 2,
    StatusNotice = 3
}

public sealed class FloatingOverlayViewModel : ViewModelBase
{
    private OverlayMode _mode = OverlayMode.Incoming;
    private string _sourceText = string.Empty;
    private string _translatedText = string.Empty;
    private string _sourceLangCode = "AUTO";
    private string _targetLangCode = "EN";
    private string _styleLabel = "Natural";
    private string _metaBadge = string.Empty;
    private string _errorMessage = string.Empty;
    private string _styleNote = string.Empty;
    private string _appContextName = string.Empty;
    private bool _isLoading;
    private bool _isPinned;
    private bool _canReplace;
    private bool _canUndo;
    private bool _justCopied;
    private OverlaySizeMode _sizeMode = OverlaySizeMode.Compact;
    private LiveInputSnapshot? _activeLiveSnapshot;

    public OverlayMode Mode { get => _mode; set { if (SetProperty(ref _mode, value)) NotifyDerived(); } }
    public string SourceText
    {
        get => _sourceText;
        set
        {
            if (SetProperty(ref _sourceText, value))
            {
                OnPropertyChanged(nameof(HasSourcePreview));
                OnPropertyChanged(nameof(ShowCompactSourcePreview));
            }
        }
    }
    public string TranslatedText { get => _translatedText; set => SetProperty(ref _translatedText, value); }
    public string SourceLangCode { get => _sourceLangCode; set => SetProperty(ref _sourceLangCode, value); }
    public string TargetLangCode { get => _targetLangCode; set => SetProperty(ref _targetLangCode, value); }
    public string StyleLabel { get => _styleLabel; set => SetProperty(ref _styleLabel, value); }
    public string MetaBadge { get => _metaBadge; set => SetProperty(ref _metaBadge, value); }
    public string ErrorMessage { get => _errorMessage; set { if (SetProperty(ref _errorMessage, value)) OnPropertyChanged(nameof(HasError)); } }
    public string StyleNote { get => _styleNote; set => SetProperty(ref _styleNote, value); }
    public string AppContextName { get => _appContextName; set => SetProperty(ref _appContextName, value); }
    public bool IsLoading { get => _isLoading; set => SetProperty(ref _isLoading, value); }
    public bool IsPinned { get => _isPinned; set => SetProperty(ref _isPinned, value); }
    public bool CanReplace { get => _canReplace; set => SetProperty(ref _canReplace, value); }
    public bool CanUndo { get => _canUndo; set => SetProperty(ref _canUndo, value); }
    public bool JustCopied { get => _justCopied; set { if (SetProperty(ref _justCopied, value)) OnPropertyChanged(nameof(CopyButtonLabel)); } }

    public OverlaySizeMode SizeMode
    {
        get => _sizeMode;
        set
        {
            if (SetProperty(ref _sizeMode, value))
            {
                OnPropertyChanged(nameof(OverlayWidth));
                OnPropertyChanged(nameof(ShowCompactSourcePreview));
            }
        }
    }

    public double OverlayWidth => SizeMode == OverlaySizeMode.Mini ? 268.0 : 316.0;
    public bool ShowCompactSourcePreview => HasSourcePreview && SizeMode != OverlaySizeMode.Mini;

    public LiveInputSnapshot? ActiveLiveSnapshot
    {
        get => _activeLiveSnapshot;
        set => _activeLiveSnapshot = value;
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasSourcePreview => !string.IsNullOrWhiteSpace(SourceText) && Mode != OverlayMode.StatusNotice;
    public string CopyButtonLabel => JustCopied ? "Copied" : "Copy";
    public string ModeHeaderLabel => Mode switch
    {
        OverlayMode.LiveOutgoing => "Live Preview",
        OverlayMode.ReplacedFeedback => "Replaced",
        OverlayMode.StatusNotice => "Relay",
        _ => "Translation"
    };

    public event Action? ReplaceRequested;
    public event Action? UndoRequested;
    public event Action? CopyRequested;
    public event Action? OpenInTranslatorRequested;
    public event Action? DismissRequested;

    public RelayCommand ReplaceCommand { get; }
    public RelayCommand UndoCommand { get; }
    public RelayCommand CopyCommand { get; }
    public RelayCommand OpenInTranslatorCommand { get; }
    public RelayCommand DismissCommand { get; }
    public RelayCommand TogglePinCommand { get; }

    public FloatingOverlayViewModel()
    {
        ReplaceCommand = new RelayCommand(() => ReplaceRequested?.Invoke());
        UndoCommand = new RelayCommand(() => UndoRequested?.Invoke());
        CopyCommand = new RelayCommand(() => CopyRequested?.Invoke());
        OpenInTranslatorCommand = new RelayCommand(() => OpenInTranslatorRequested?.Invoke());
        DismissCommand = new RelayCommand(() => DismissRequested?.Invoke());
        TogglePinCommand = new RelayCommand(() => IsPinned = !IsPinned);
    }

    public void ShowLoading(OverlayMode mode, string sourceText, string targetCode, TranslationStyle style, string appName, LiveInputSnapshot? liveSnapshot = null)
    {
        Mode = mode;
        SourceText = sourceText;
        TranslatedText = string.Empty;
        SourceLangCode = "...";
        TargetLangCode = targetCode.ToUpperInvariant();
        StyleLabel = style.ToString();
        AppContextName = appName;
        MetaBadge = "Translating...";
        ErrorMessage = string.Empty;
        StyleNote = string.Empty;
        IsLoading = true;
        CanReplace = false;
        CanUndo = false;
        JustCopied = false;
        ActiveLiveSnapshot = liveSnapshot;
    }

    public void ShowResult(
        TranslationResult result,
        OverlayMode mode,
        string sourceText,
        bool canReplace,
        bool canUndo)
    {
        Mode = mode;
        SourceText = sourceText;
        TranslatedText = result.TranslatedText;
        SourceLangCode = result.DetectedSourceLanguage.ToUpperInvariant();
        TargetLangCode = result.TargetLanguage.ToUpperInvariant();
        StyleLabel = result.Style.ToString();
        MetaBadge = result.FromCache
            ? $"{ShortProvider(result.ProviderName)} · Cached"
            : $"{ShortProvider(result.ProviderName)} · {result.LatencyMs} ms";
        StyleNote = result.StyleNote ?? string.Empty;
        ErrorMessage = string.Empty;
        IsLoading = false;
        CanReplace = canReplace;
        CanUndo = canUndo;
        JustCopied = false;
    }

    public void ShowError(string message, string? sourceText = null)
    {
        if (sourceText != null) SourceText = sourceText;
        TranslatedText = string.Empty;
        ErrorMessage = message;
        MetaBadge = "Unavailable";
        IsLoading = false;
        CanReplace = false;
    }

    public void ShowStatusNotice(string title, string detail)
    {
        Mode = OverlayMode.StatusNotice;
        SourceText = string.Empty;
        TranslatedText = detail;
        SourceLangCode = "RELAY";
        TargetLangCode = title.ToUpperInvariant();
        StyleLabel = string.Empty;
        MetaBadge = string.Empty;
        ErrorMessage = string.Empty;
        StyleNote = string.Empty;
        IsLoading = false;
        CanReplace = false;
        CanUndo = false;
        JustCopied = false;
    }

    public async void FlashCopiedAsync()
    {
        JustCopied = true;
        await Task.Delay(1400);
        JustCopied = false;
    }

    private void NotifyDerived()
    {
        OnPropertyChanged(nameof(ModeHeaderLabel));
        OnPropertyChanged(nameof(HasSourcePreview));
        OnPropertyChanged(nameof(ShowCompactSourcePreview));
    }

    private static string ShortProvider(string providerName)
    {
        if (providerName.StartsWith("Local Instant", StringComparison.OrdinalIgnoreCase)) return "Instant";
        if (providerName.StartsWith("Local MarianMT", StringComparison.OrdinalIgnoreCase)) return "ONNX";
        if (providerName.StartsWith("Fast Online", StringComparison.OrdinalIgnoreCase)) return "Fast Online";
        if (providerName.StartsWith("Gemini", StringComparison.OrdinalIgnoreCase)) return "Gemini";
        if (providerName.StartsWith("OpenAI", StringComparison.OrdinalIgnoreCase)) return "OpenAI";
        if (providerName.StartsWith("DeepL", StringComparison.OrdinalIgnoreCase)) return "DeepL";
        if (providerName.StartsWith("Google Cloud", StringComparison.OrdinalIgnoreCase)) return "Cloud";
        return providerName;
    }
}
