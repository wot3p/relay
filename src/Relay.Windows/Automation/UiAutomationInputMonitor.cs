using System.Windows;
using System.Windows.Automation;
using Relay.Core.Models;
using Relay.Windows.Interop;

namespace Relay.Windows.Automation;

public sealed record LiveInputSnapshot(
    string Text,
    ScreenAnchor Anchor,
    IntPtr TargetWindowHandle,
    ActiveAppContext AppContext,
    bool SupportsDirectValueSet);

/// <summary>
/// Privacy-first Windows UI Automation live-input monitor.
/// - Zero global keyboard hooks (never logs keystrokes).
/// - Completely inactive (0% CPU) unless Live Translation is explicitly enabled by the user.
/// - Strictly refuses password, PIN, OTP, and secret fields.
/// - Reads ONLY the currently focused editable input control — never scrapes chat threads or background windows.
/// </summary>
public sealed class UiAutomationInputMonitor : IDisposable
{
    private static readonly string[] SensitiveKeywords =
    [
        "password", "passwd", "passcode", "pin", "otp", "2fa", "mfa",
        "secret", "token", "cvv", "cvc", "credit card", "card number",
        "пароль", "пин", "код подтверждения", "секрет"
    ];

    private readonly Func<RelaySettings> _settingsAccessor;
    private readonly ClipboardTextService _clipboard;
    private readonly int _ownProcessId = Environment.ProcessId;
    private readonly object _gate = new();

    private Timer? _pollTimer;
    private volatile bool _isRunning;
    private volatile bool _isBusy;

    private AutomationElement? _trackedElement;
    private IntPtr _trackedHwnd;
    private ActiveAppContext? _trackedApp;
    private string _lastObservedText = string.Empty;
    private string _lastEmittedText = string.Empty;
    private DateTime _lastChangedUtc = DateTime.MinValue;
    private bool _pendingEmit;
    private string? _suppressedText; // Prevents re-triggering right after Replace

    public event Action<LiveInputSnapshot>? LiveInputSettled;
    public event Action? LiveInputCleared;

    public UiAutomationInputMonitor(
        Func<RelaySettings> settingsAccessor,
        ClipboardTextService clipboard)
    {
        _settingsAccessor = settingsAccessor;
        _clipboard = clipboard;
    }

    public bool IsRunning => _isRunning;

    public void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            if (enabled == _isRunning)
                return;

            if (enabled)
            {
                _isRunning = true;
                _lastObservedText = string.Empty;
                _lastEmittedText = string.Empty;
                _pendingEmit = false;
                _pollTimer = new Timer(OnTick, null, 250, 220);
            }
            else
            {
                _isRunning = false;
                _pollTimer?.Dispose();
                _pollTimer = null;
                _trackedElement = null;
                _lastObservedText = string.Empty;
                _lastEmittedText = string.Empty;
                _pendingEmit = false;
            }
        }
    }

    public void SuppressNextForText(string text)
    {
        lock (_gate)
        {
            _suppressedText = text;
            _lastObservedText = text;
            _lastEmittedText = text;
            _pendingEmit = false;
        }
    }

    /// <summary>
    /// Replaces text in the currently focused live input field without sending the message.
    /// Uses ValuePattern.SetValue when natively supported and verified, otherwise falls back to
    /// safe clipboard Select-All + Paste (never presses Enter).
    /// </summary>
    public async Task<bool> ReplaceLiveInputAsync(
        LiveInputSnapshot snapshot,
        string translatedText,
        CancellationToken ct = default)
    {
        SuppressNextForText(translatedText);
        var settings = _settingsAccessor();

        if (snapshot.SupportsDirectValueSet && _trackedElement != null)
        {
            try
            {
                if (_trackedElement.TryGetCurrentPattern(ValuePattern.Pattern, out var vpObj) &&
                    vpObj is ValuePattern vp &&
                    !vp.Current.IsReadOnly)
                {
                    vp.SetValue(translatedText);
                    // Verify the target app actually accepted the programmatic value set
                    await Task.Delay(30, ct).ConfigureAwait(false);
                    var verified = TryReadElementText(_trackedElement, out _);
                    if (string.Equals(verified?.Trim(), translatedText.Trim(), StringComparison.Ordinal))
                    {
                        _clipboard.RecordExternalUndo(
                            snapshot.TargetWindowHandle,
                            snapshot.Text,
                            translatedText,
                            entireField: true);
                        return true;
                    }
                }
            }
            catch
            {
                // Fall back to safe clipboard replacement
            }
        }

        return await _clipboard.PasteReplacementAsync(
            snapshot.TargetWindowHandle,
            snapshot.Text,
            translatedText,
            selectAllFirst: true,
            restoreClipboard: settings.RestoreClipboardAfterAction,
            ct).ConfigureAwait(false);
    }

    private void OnTick(object? state)
    {
        if (!_isRunning || _isBusy)
            return;

        _isBusy = true;
        try
        {
            InspectFocusedElement();
        }
        catch
        {
            // UIA elements can vanish between calls while user switches windows; safely ignore
        }
        finally
        {
            _isBusy = false;
        }
    }

    private void InspectFocusedElement()
    {
        var settings = _settingsAccessor();
        if (!settings.IsEnabled || !settings.LiveTranslationEnabled)
            return;

        var appContext = AppIntegrationRegistry.DetectForegroundApp();
        if (appContext.WindowHandle == IntPtr.Zero || appContext.ProcessId == _ownProcessId)
            return;

        var integrationSetting = settings.GetIntegration(appContext.Descriptor.Id);
        if (!integrationSetting.Enabled || !integrationSetting.AllowLiveUiAutomation)
            return;

        AutomationElement? focused;
        try
        {
            focused = AutomationElement.FocusedElement;
        }
        catch
        {
            return;
        }

        if (focused == null)
            return;

        if (!IsSafeEditableInput(focused, settings.IgnorePasswordFields))
        {
            ClearIfNeeded();
            return;
        }

        var text = TryReadElementText(focused, out var canSetValue);
        if (text == null)
            return;

        // Ignore excessively large documents (e.g. a full code editor file) — Live Translation is for messages
        if (text.Length > 1200)
            return;

        var trimmed = text.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            ClearIfNeeded();
            return;
        }

        if (_suppressedText != null && string.Equals(trimmed, _suppressedText.Trim(), StringComparison.Ordinal))
            return;

        _suppressedText = null;
        _trackedElement = focused;
        _trackedHwnd = appContext.WindowHandle;
        _trackedApp = appContext;

        if (!string.Equals(trimmed, _lastObservedText, StringComparison.Ordinal))
        {
            _lastObservedText = trimmed;
            _lastChangedUtc = DateTime.UtcNow;
            _pendingEmit = true;
            return;
        }

        if (_pendingEmit &&
            !string.Equals(trimmed, _lastEmittedText, StringComparison.Ordinal) &&
            (DateTime.UtcNow - _lastChangedUtc).TotalMilliseconds >= settings.LiveTranslationDebounceMs)
        {
            _pendingEmit = false;
            _lastEmittedText = trimmed;

            var anchor = ResolveElementAnchor(focused, appContext.WindowHandle);
            LiveInputSettled?.Invoke(new LiveInputSnapshot(
                trimmed,
                anchor,
                appContext.WindowHandle,
                appContext,
                canSetValue));
        }
    }

    private void ClearIfNeeded()
    {
        if (!string.IsNullOrEmpty(_lastEmittedText))
        {
            _lastObservedText = string.Empty;
            _lastEmittedText = string.Empty;
            _pendingEmit = false;
            LiveInputCleared?.Invoke();
        }
    }

    internal static bool IsSafeEditableInput(AutomationElement element, bool ignorePasswords)
    {
        try
        {
            var current = element.Current;
            if (!current.IsEnabled)
                return false;

            if (ignorePasswords && current.IsPassword)
                return false;

            var controlType = current.ControlType;
            if (controlType != ControlType.Edit && controlType != ControlType.Document)
                return false;

            if (ignorePasswords && LooksLikeSensitiveField(current.Name, current.AutomationId, current.HelpText, current.ClassName))
                return false;

            // Ensure control is writable (not a read-only chat transcript pane)
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var vpObj) && vpObj is ValuePattern vp)
            {
                if (vp.Current.IsReadOnly)
                    return false;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool LooksLikeSensitiveField(params string?[] fields)
    {
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field))
                continue;
            foreach (var kw in SensitiveKeywords)
            {
                if (field.Contains(kw, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static string? TryReadElementText(AutomationElement element, out bool supportsDirectSet)
    {
        supportsDirectSet = false;
        try
        {
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var vpObj) && vpObj is ValuePattern vp)
            {
                supportsDirectSet = !vp.Current.IsReadOnly;
                return vp.Current.Value ?? string.Empty;
            }

            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var tpObj) && tpObj is TextPattern tp)
            {
                return tp.DocumentRange.GetText(1201) ?? string.Empty;
            }
        }
        catch
        {
            // Element does not expose readable text pattern
        }

        return null;
    }

    private static ScreenAnchor ResolveElementAnchor(AutomationElement element, IntPtr hwnd)
    {
        try
        {
            var rect = element.Current.BoundingRectangle;
            if (!rect.IsEmpty && rect.Width > 8 && rect.Height > 8 &&
                !double.IsInfinity(rect.Left) && !double.IsInfinity(rect.Top))
            {
                return new ScreenAnchor(rect.Left, rect.Top, rect.Width, rect.Height, IsFromInputElement: true);
            }
        }
        catch
        {
            // Fall back to caret / cursor
        }

        return ScreenPositionHelper.GetCaretOrCursorAnchor(hwnd);
    }

    public void Dispose()
    {
        SetEnabled(false);
    }
}
