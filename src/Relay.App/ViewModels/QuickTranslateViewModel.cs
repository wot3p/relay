using Relay.App.Services;
using Relay.Core.Models;

namespace Relay.App.ViewModels;

public sealed class QuickTranslateViewModel : ViewModelBase
{
    private string _inputText = string.Empty;
    private string _outputText = string.Empty;
    private string _routeBadge = "AUTO → EN";
    private string _metaBadge = "Alt+Q · Type to translate";
    private string _errorMessage = string.Empty;
    private string _appContextLabel = string.Empty;
    private bool _isTranslating;
    private bool _useEnglishSlang;
    private bool _justCopied;
    private TranslationStyle _style = TranslationStyle.Natural;
    private TranslationResult? _lastResult;

    public bool HasOutput => !string.IsNullOrWhiteSpace(OutputText);
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasAppContext => !string.IsNullOrWhiteSpace(AppContextLabel);

    public string InputText
    {
        get => _inputText;
        set
        {
            if (SetProperty(ref _inputText, value))
                InputChanged?.Invoke(value);
        }
    }

    public string OutputText
    {
        get => _outputText;
        set
        {
            if (SetProperty(ref _outputText, value))
                OnPropertyChanged(nameof(HasOutput));
        }
    }

    public string RouteBadge { get => _routeBadge; set => SetProperty(ref _routeBadge, value); }
    public string MetaBadge { get => _metaBadge; set => SetProperty(ref _metaBadge, value); }
    public string ErrorMessage { get => _errorMessage; set { if (SetProperty(ref _errorMessage, value)) OnPropertyChanged(nameof(HasError)); } }
    public string AppContextLabel { get => _appContextLabel; set { if (SetProperty(ref _appContextLabel, value)) OnPropertyChanged(nameof(HasAppContext)); } }
    public bool IsTranslating { get => _isTranslating; set => SetProperty(ref _isTranslating, value); }
    public bool JustCopied { get => _justCopied; set { if (SetProperty(ref _justCopied, value)) OnPropertyChanged(nameof(CopyLabel)); } }
    public string CopyLabel => JustCopied
        ? LocalizationManager.Pick("Copied", "Скопировано")
        : LocalizationManager.Pick("Copy (Enter)", "Копировать (Enter)");

    public bool UseEnglishSlang
    {
        get => _useEnglishSlang;
        set
        {
            if (SetProperty(ref _useEnglishSlang, value))
                OptionsChanged?.Invoke();
        }
    }

    public TranslationStyle Style
    {
        get => _style;
        set
        {
            if (SetProperty(ref _style, value))
            {
                OnPropertyChanged(nameof(StyleLabel));
                OptionsChanged?.Invoke();
            }
        }
    }

    public string StyleLabel => LocalizationManager.StyleName(Style);

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(CopyLabel));
        OnPropertyChanged(nameof(StyleLabel));
        if (_lastResult != null)
        {
            MetaBadge = FormatMeta(_lastResult);
        }
        else
        {
            MetaBadge = LocalizationManager.Pick(
                "Type or paste · Enter copies · Ctrl+Enter pastes",
                "Введите текст · Enter копирует · Ctrl+Enter вставляет");
        }
    }

    public event Action<string>? InputChanged;
    public event Action? OptionsChanged;
    public event Action? CopyAndCloseRequested;
    public event Action? PasteIntoTargetRequested;
    public event Action? DismissRequested;

    public RelayCommand CopyCommand { get; }
    public RelayCommand PasteCommand { get; }
    public RelayCommand CycleStyleCommand { get; }
    public RelayCommand ToggleSlangCommand { get; }
    public RelayCommand DismissCommand { get; }
    public RelayCommand ClearCommand { get; }

    public QuickTranslateViewModel()
    {
        CopyCommand = new RelayCommand(() => CopyAndCloseRequested?.Invoke());
        PasteCommand = new RelayCommand(() => PasteIntoTargetRequested?.Invoke());
        CycleStyleCommand = new RelayCommand(() =>
        {
            Style = Style switch
            {
                TranslationStyle.Natural => TranslationStyle.Casual,
                TranslationStyle.Casual => TranslationStyle.Gaming,
                TranslationStyle.Gaming => TranslationStyle.Professional,
                TranslationStyle.Professional => TranslationStyle.Literal,
                _ => TranslationStyle.Natural
            };
        });
        ToggleSlangCommand = new RelayCommand(() => UseEnglishSlang = !UseEnglishSlang);
        DismissCommand = new RelayCommand(() => DismissRequested?.Invoke());
        ClearCommand = new RelayCommand(() =>
        {
            InputText = string.Empty;
            OutputText = string.Empty;
            ErrorMessage = string.Empty;
        });
    }

    public void ResetForSession(string targetLangCode, TranslationStyle style, bool useSlang, string appContextLabel)
    {
        _lastResult = null;
        _inputText = string.Empty;
        OnPropertyChanged(nameof(InputText));
        OutputText = string.Empty;
        ErrorMessage = string.Empty;
        RouteBadge = $"{LocalizationManager.Pick("AUTO", "АВТО")} → {targetLangCode.ToUpperInvariant()}";
        MetaBadge = LocalizationManager.Pick(
            "Type or paste · Enter copies · Ctrl+Enter pastes",
            "Введите текст · Enter копирует · Ctrl+Enter вставляет");
        AppContextLabel = appContextLabel;
        _style = style;
        OnPropertyChanged(nameof(Style));
        OnPropertyChanged(nameof(StyleLabel));
        _useEnglishSlang = useSlang;
        OnPropertyChanged(nameof(UseEnglishSlang));
        IsTranslating = false;
        JustCopied = false;
    }

    public void SetPreviewForAudit(string input, TranslationResult res)
    {
        _inputText = input;
        OnPropertyChanged(nameof(InputText));
        SetResult(res);
    }

    public void SetResult(TranslationResult res)
    {
        _lastResult = res;
        OutputText = res.TranslatedText;
        ErrorMessage = string.Empty;
        RouteBadge = $"{res.DetectedSourceLanguage.ToUpperInvariant()} → {res.TargetLanguage.ToUpperInvariant()}";
        MetaBadge = FormatMeta(res);
        IsTranslating = false;
    }

    private static string FormatMeta(TranslationResult res)
    {
        var provider = res.ProviderName.Contains("Instant", StringComparison.OrdinalIgnoreCase)
            ? LocalizationManager.Pick("Instant", "Словарь")
            : res.ProviderKind switch
            {
                TranslationProviderKind.LocalMarianOnnx => "ONNX",
                TranslationProviderKind.MyMemoryFreeOnline => LocalizationManager.Pick("Fast Online", "Онлайн"),
                TranslationProviderKind.Gemini => "Gemini",
                TranslationProviderKind.OpenAi => "OpenAI",
                TranslationProviderKind.DeepL => "DeepL",
                TranslationProviderKind.GoogleCloud => "Cloud",
                _ => res.ProviderName
            };

        return res.FromCache
            ? $"{provider} · {LocalizationManager.Pick("Cached", "Кэш")}"
            : $"{provider} · {res.LatencyMs} {LocalizationManager.Pick("ms", "мс")}";
    }
}
