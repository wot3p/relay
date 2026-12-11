using System.Runtime.InteropServices;
using System.Windows;
using Relay.Windows.Interop;

namespace Relay.Windows.Automation;

public sealed record UndoReplacementSnapshot(
    IntPtr TargetWindowHandle,
    string OriginalText,
    string ReplacedText,
    bool ReplacedEntireField,
    DateTime ReplacedAtUtc);

/// <summary>
/// Safe explicit-action clipboard and text replacement helper.
/// Only invokes Ctrl+C / Ctrl+V when the user explicitly presses a Relay hotkey or clicks Replace/Undo.
/// Never presses Enter, never auto-sends messages, and restores the user's original clipboard content.
/// </summary>
public sealed class ClipboardTextService
{
    private UndoReplacementSnapshot? _lastUndo;

    public UndoReplacementSnapshot? LastUndo => _lastUndo;
    public bool CanUndo => _lastUndo != null && (DateTime.UtcNow - _lastUndo.ReplacedAtUtc) < TimeSpan.FromMinutes(10);

    public async Task<(string? Text, bool SelectedEntireField)> CaptureSelectedOrDraftTextAsync(
        bool allowSelectAllFallback,
        bool restoreClipboard,
        CancellationToken ct = default)
    {
        var selected = await CaptureSelectedTextAsync(restoreClipboard, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(selected))
            return (selected, false);

        if (!allowSelectAllFallback)
            return (null, false);

        // In games (Roblox, Minecraft, etc.) and chat bars, users often press Alt+G right after typing
        // without highlighting first: select the active input line with Ctrl+A, then copy via Ctrl+C.
        var backup = restoreClipboard ? TrySnapshotClipboardText() : null;
        var seqBefore = NativeMethods.GetClipboardSequenceNumber();

        await WaitForModifiersReleasedAsync(ct).ConfigureAwait(false);
        SendCtrlKeyChord(NativeMethods.VK_A);
        await Task.Delay(55, ct).ConfigureAwait(false);
        SendCtrlKeyChord(NativeMethods.VK_C);

        bool updated = false;
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(18, ct).ConfigureAwait(false);
            if (NativeMethods.GetClipboardSequenceNumber() != seqBefore)
            {
                updated = true;
                break;
            }
        }

        string? captured = updated ? TryReadClipboardText() : null;

        if (restoreClipboard && backup != null && updated)
            TryWriteClipboardText(backup);

        return (captured, !string.IsNullOrWhiteSpace(captured));
    }

    public async Task<string?> CaptureSelectedTextAsync(bool restoreClipboard, CancellationToken ct = default)
    {
        var backup = TrySnapshotClipboardText();
        var seqBefore = NativeMethods.GetClipboardSequenceNumber();

        await WaitForModifiersReleasedAsync(ct).ConfigureAwait(false);
        SendCtrlKeyChord(NativeMethods.VK_C);

        // Wait up to 260ms for target app to update clipboard
        bool updated = false;
        for (int i = 0; i < 18; i++)
        {
            await Task.Delay(15, ct).ConfigureAwait(false);
            if (NativeMethods.GetClipboardSequenceNumber() != seqBefore)
            {
                updated = true;
                break;
            }
        }

        string? captured = null;
        if (updated)
        {
            captured = TryReadClipboardText();
        }
        else
        {
            // Some Electron/CEF apps write identical text without bumping sequence if it matched previous clipboard
            var current = TryReadClipboardText();
            if (!string.IsNullOrEmpty(current) && current == backup)
                captured = current;
        }

        if (restoreClipboard && backup != null && updated)
        {
            TryWriteClipboardText(backup);
        }

        return captured;
    }

    public async Task<bool> PasteReplacementAsync(
        IntPtr targetHwnd,
        string originalText,
        string translatedText,
        bool selectAllFirst,
        bool restoreClipboard,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(translatedText))
            return false;

        var backup = restoreClipboard ? TrySnapshotClipboardText() : null;

        if (!TryWriteClipboardText(translatedText))
            return false;

        if (targetHwnd != IntPtr.Zero && NativeMethods.GetForegroundWindow() != targetHwnd)
        {
            NativeMethods.SetForegroundWindow(targetHwnd);
            await Task.Delay(45, ct).ConfigureAwait(false);
        }

        await WaitForModifiersReleasedAsync(ct).ConfigureAwait(false);

        if (selectAllFirst)
        {
            SendCtrlKeyChord(NativeMethods.VK_A);
            await Task.Delay(35, ct).ConfigureAwait(false);
        }

        // Paste translated text ONLY — never press Enter / never auto-send
        SendCtrlKeyChord(NativeMethods.VK_V);
        await Task.Delay(90, ct).ConfigureAwait(false);

        _lastUndo = new UndoReplacementSnapshot(
            targetHwnd,
            originalText,
            translatedText,
            selectAllFirst,
            DateTime.UtcNow);

        if (restoreClipboard && backup != null)
        {
            await Task.Delay(60, ct).ConfigureAwait(false);
            TryWriteClipboardText(backup);
        }

        return true;
    }

    public async Task<bool> UndoLastReplacementAsync(bool restoreClipboard, CancellationToken ct = default)
    {
        var undo = _lastUndo;
        if (undo == null)
            return false;

        if (undo.TargetWindowHandle != IntPtr.Zero && NativeMethods.GetForegroundWindow() != undo.TargetWindowHandle)
        {
            NativeMethods.SetForegroundWindow(undo.TargetWindowHandle);
            await Task.Delay(45, ct).ConfigureAwait(false);
        }

        await WaitForModifiersReleasedAsync(ct).ConfigureAwait(false);

        if (undo.ReplacedEntireField)
        {
            var backup = restoreClipboard ? TrySnapshotClipboardText() : null;
            if (TryWriteClipboardText(undo.OriginalText))
            {
                SendCtrlKeyChord(NativeMethods.VK_A);
                await Task.Delay(35, ct).ConfigureAwait(false);
                SendCtrlKeyChord(NativeMethods.VK_V);
                await Task.Delay(90, ct).ConfigureAwait(false);
                if (restoreClipboard && backup != null)
                    TryWriteClipboardText(backup);
            }
        }
        else
        {
            // Standard native undo restores exact selection replacement in Discord/Telegram/Steam/browsers
            SendCtrlKeyChord(NativeMethods.VK_Z);
            await Task.Delay(50, ct).ConfigureAwait(false);
        }

        _lastUndo = null;
        return true;
    }

    public void RecordExternalUndo(IntPtr targetHwnd, string originalText, string translatedText, bool entireField)
    {
        _lastUndo = new UndoReplacementSnapshot(targetHwnd, originalText, translatedText, entireField, DateTime.UtcNow);
    }

    public void ClearUndo() => _lastUndo = null;

    public static bool TrySetClipboardText(string text) => TryWriteClipboardText(text);

    private static async Task WaitForModifiersReleasedAsync(CancellationToken ct)
    {
        // Wait briefly for user to release Alt/Shift/Win from the hotkey trigger, or explicitly synthesize key-up
        for (int i = 0; i < 8; i++)
        {
            bool altDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0;
            bool shiftDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0;
            if (!altDown && !shiftDown)
                break;
            await Task.Delay(20, ct).ConfigureAwait(false);
        }

        // Guarantee Alt is up before sending Ctrl+C / Ctrl+V so apps never receive Alt+Ctrl+C
        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0)
        {
            var up = new[]
            {
                CreateKeyInput(NativeMethods.VK_MENU, keyUp: true)
            };
            NativeMethods.SendInput((uint)up.Length, up, Marshal.SizeOf<NativeMethods.INPUT>());
        }
    }

    private static void SendCtrlKeyChord(ushort keyVk)
    {
        // Send hardware scan codes (MapVirtualKey) with small realistic press interval so
        // DirectInput/RawInput games (Roblox, Minecraft, Unity/Unreal/Source2) accept the chord reliably.
        var downCtrl = new[] { CreateKeyInput(NativeMethods.VK_CONTROL, keyUp: false) };
        var downKey = new[] { CreateKeyInput(keyVk, keyUp: false) };
        var upKey = new[] { CreateKeyInput(keyVk, keyUp: true) };
        var upCtrl = new[] { CreateKeyInput(NativeMethods.VK_CONTROL, keyUp: true) };
        var sz = Marshal.SizeOf<NativeMethods.INPUT>();

        NativeMethods.SendInput(1, downCtrl, sz);
        Thread.Sleep(12);
        NativeMethods.SendInput(1, downKey, sz);
        Thread.Sleep(18);
        NativeMethods.SendInput(1, upKey, sz);
        Thread.Sleep(10);
        NativeMethods.SendInput(1, upCtrl, sz);
    }

    private static NativeMethods.INPUT CreateKeyInput(ushort vk, bool keyUp) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        U = new NativeMethods.InputUnion
        {
            ki = new NativeMethods.KEYBDINPUT
            {
                wVk = vk,
                wScan = (ushort)NativeMethods.MapVirtualKey(vk, 0),
                dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0
            }
        }
    };

    private static string? TrySnapshotClipboardText() => TryReadClipboardText();

    private static string? TryReadClipboardText()
    {
        string? result = null;
        RunOnStaThread(() =>
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    if (Clipboard.ContainsText())
                        result = Clipboard.GetText();
                    return;
                }
                catch
                {
                    Thread.Sleep(15);
                }
            }
        });
        return result;
    }

    private static bool TryWriteClipboardText(string text)
    {
        bool ok = false;
        RunOnStaThread(() =>
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.SetDataObject(text, true);
                    ok = true;
                    return;
                }
                catch
                {
                    Thread.Sleep(15);
                }
            }
        });
        return ok;
    }

    private static void RunOnStaThread(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null)
        {
            if (dispatcher.CheckAccess())
                action();
            else
                dispatcher.Invoke(action);
            return;
        }

        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            action();
            return;
        }

        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(500);
        if (captured != null)
            throw captured;
    }
}
