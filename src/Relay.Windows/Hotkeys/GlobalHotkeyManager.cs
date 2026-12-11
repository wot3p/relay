using System.Runtime.InteropServices;
using System.Windows.Interop;
using Relay.Core.Models;
using Relay.Windows.Interop;

namespace Relay.Windows.Hotkeys;

public enum HotkeyRegistrationState
{
    Registered,
    OnDemandWhenOverlayVisible,
    DuplicateConflict,
    SystemConflict,
    InvalidBinding
}

public sealed record HotkeyRegistrationStatus(
    HotkeyAction Action,
    string GestureDisplay,
    HotkeyRegistrationState State,
    string Message);

/// <summary>
/// Manages global Windows hotkeys via RegisterHotKey on a hidden message-only window,
/// detects internal duplicates and OS-level shortcut conflicts, and arms DismissOverlay (Esc)
/// only while the Floating Overlay is open so it never blocks Escape in games or apps.
/// </summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private readonly HwndSource _messageWindow;
    private readonly Dictionary<int, HotkeyAction> _registeredIds = new();
    private readonly Dictionary<HotkeyAction, HotkeyRegistrationStatus> _statuses = new();
    private HotkeyBinding? _dismissBinding;
    private bool _dismissArmed;
    private bool _isPaused;
    private IReadOnlyList<HotkeyBinding> _currentBindings = Array.Empty<HotkeyBinding>();

    public event Action<HotkeyAction>? HotkeyPressed;

    public GlobalHotkeyManager()
    {
        var parameters = new HwndSourceParameters("RelayHotkeySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _messageWindow = new HwndSource(parameters);
        _messageWindow.AddHook(WndProc);
    }

    public IReadOnlyDictionary<HotkeyAction, HotkeyRegistrationStatus> Statuses => _statuses;

    public static IReadOnlyList<(HotkeyAction First, HotkeyAction Second)> FindDuplicateConflicts(
        IReadOnlyList<HotkeyBinding> bindings)
    {
        var conflicts = new List<(HotkeyAction, HotkeyAction)>();
        for (int i = 0; i < bindings.Count; i++)
        {
            for (int j = i + 1; j < bindings.Count; j++)
            {
                if (bindings[i].VirtualKey != 0 && bindings[i].MatchesShortcut(bindings[j]))
                    conflicts.Add((bindings[i].Action, bindings[j].Action));
            }
        }
        return conflicts;
    }

    public IReadOnlyList<HotkeyRegistrationStatus> ApplyBindings(IReadOnlyList<HotkeyBinding> bindings)
    {
        _currentBindings = bindings.Select(b => b.Clone()).ToList();
        UnregisterAll();
        _statuses.Clear();

        var duplicates = FindDuplicateConflicts(_currentBindings);
        var duplicatedActions = new HashSet<HotkeyAction>(
            duplicates.SelectMany(pair => new[] { pair.First, pair.Second }));

        foreach (var binding in _currentBindings)
        {
            if (binding.VirtualKey <= 0)
            {
                _statuses[binding.Action] = new HotkeyRegistrationStatus(
                    binding.Action,
                    binding.GestureDisplay,
                    HotkeyRegistrationState.InvalidBinding,
                    "No key assigned.");
                continue;
            }

            if (duplicatedActions.Contains(binding.Action))
            {
                _statuses[binding.Action] = new HotkeyRegistrationStatus(
                    binding.Action,
                    binding.GestureDisplay,
                    HotkeyRegistrationState.DuplicateConflict,
                    $"Conflicts with another Relay shortcut ({binding.GestureDisplay}).");
                continue;
            }

            if (binding.Action == HotkeyAction.DismissOverlay)
            {
                _dismissBinding = binding.Clone();
                _statuses[binding.Action] = new HotkeyRegistrationStatus(
                    binding.Action,
                    binding.GestureDisplay,
                    HotkeyRegistrationState.OnDemandWhenOverlayVisible,
                    "Active only while the floating overlay is visible.");
                continue;
            }

            if (_isPaused)
            {
                _statuses[binding.Action] = new HotkeyRegistrationStatus(
                    binding.Action,
                    binding.GestureDisplay,
                    HotkeyRegistrationState.OnDemandWhenOverlayVisible,
                    "Relay is paused.");
                continue;
            }

            var id = GetHotkeyId(binding.Action);
            var mods = ToNativeModifiers(binding) | NativeMethods.MOD_NOREPEAT;
            if (NativeMethods.RegisterHotKey(_messageWindow.Handle, id, mods, (uint)binding.VirtualKey))
            {
                _registeredIds[id] = binding.Action;
                _statuses[binding.Action] = new HotkeyRegistrationStatus(
                    binding.Action,
                    binding.GestureDisplay,
                    HotkeyRegistrationState.Registered,
                    "Active");
            }
            else
            {
                var err = Marshal.GetLastWin32Error();
                var reason = err == NativeMethods.ERROR_HOTKEY_ALREADY_REGISTERED
                    ? $"{binding.GestureDisplay} is already used by Windows or another app."
                    : $"Could not register {binding.GestureDisplay} (Win32 error {err}).";

                _statuses[binding.Action] = new HotkeyRegistrationStatus(
                    binding.Action,
                    binding.GestureDisplay,
                    HotkeyRegistrationState.SystemConflict,
                    reason);
            }
        }

        if (_dismissArmed && !_isPaused)
            ArmDismissHotkey(true);

        return _statuses.Values.ToList();
    }

    public void SetPaused(bool paused)
    {
        if (_isPaused == paused) return;
        _isPaused = paused;
        if (_currentBindings.Count > 0)
            ApplyBindings(_currentBindings);
    }

    /// <summary>
    /// Dynamically registers/unregisters the Escape (DismissOverlay) hotkey strictly around overlay visibility.
    /// </summary>
    public void ArmDismissHotkey(bool armed)
    {
        _dismissArmed = armed;
        var id = GetHotkeyId(HotkeyAction.DismissOverlay);

        if (_registeredIds.ContainsKey(id))
        {
            NativeMethods.UnregisterHotKey(_messageWindow.Handle, id);
            _registeredIds.Remove(id);
        }

        if (!armed || _isPaused || _dismissBinding == null || _dismissBinding.VirtualKey <= 0)
            return;

        var mods = ToNativeModifiers(_dismissBinding) | NativeMethods.MOD_NOREPEAT;
        if (NativeMethods.RegisterHotKey(_messageWindow.Handle, id, mods, (uint)_dismissBinding.VirtualKey))
        {
            _registeredIds[id] = HotkeyAction.DismissOverlay;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            var id = wParam.ToInt32();
            if (_registeredIds.TryGetValue(id, out var action))
            {
                handled = true;
                HotkeyPressed?.Invoke(action);
            }
        }
        return IntPtr.Zero;
    }

    private void UnregisterAll()
    {
        foreach (var id in _registeredIds.Keys.ToList())
            NativeMethods.UnregisterHotKey(_messageWindow.Handle, id);
        _registeredIds.Clear();
    }

    private static int GetHotkeyId(HotkeyAction action) => 0x5200 + (int)action;

    private static uint ToNativeModifiers(HotkeyBinding b)
    {
        uint mods = NativeMethods.MOD_NONE;
        if (b.Alt) mods |= NativeMethods.MOD_ALT;
        if (b.Control) mods |= NativeMethods.MOD_CONTROL;
        if (b.Shift) mods |= NativeMethods.MOD_SHIFT;
        if (b.Win) mods |= NativeMethods.MOD_WIN;
        return mods;
    }

    public void Dispose()
    {
        UnregisterAll();
        _messageWindow.RemoveHook(WndProc);
        _messageWindow.Dispose();
    }
}
