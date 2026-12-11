using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Relay.Windows.Interop;

namespace Relay.Windows.SystemIntegration;

/// <summary>
/// Pure Win32 Shell_NotifyIconW system tray icon with native WPF ContextMenu —
/// avoids loading System.Windows.Forms to keep idle memory footprint low.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly HwndSource _traySink;
    private readonly ContextMenu _contextMenu;
    private IntPtr _iconHandle;
    private bool _added;
    private string _tooltip = "Relay — Real-time Desktop Translator";

    public event Action? OpenRequested;

    public TrayIconService(ContextMenu contextMenu, string? iconPath)
    {
        _contextMenu = contextMenu;

        var parameters = new HwndSourceParameters("RelayTraySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _traySink = new HwndSource(parameters);
        _traySink.AddHook(WndProc);

        if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
        {
            _iconHandle = NativeMethods.LoadImage(
                IntPtr.Zero,
                iconPath,
                NativeMethods.IMAGE_ICON,
                32,
                32,
                NativeMethods.LR_LOADFROMFILE);
        }

        AddIcon();
    }

    public void UpdateTooltip(string tooltip)
    {
        _tooltip = tooltip.Length > 120 ? tooltip[..120] : tooltip;
        if (!_added) return;

        var data = CreateData(NativeMethods.NIF_TIP);
        NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_MODIFY, ref data);
    }

    private void AddIcon()
    {
        var flags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_TIP;
        if (_iconHandle != IntPtr.Zero)
            flags |= NativeMethods.NIF_ICON;

        var data = CreateData(flags);
        _added = NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_ADD, ref data);
    }

    private NativeMethods.NOTIFYICONDATA CreateData(uint flags) => new()
    {
        cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
        hWnd = _traySink.Handle,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = NativeMethods.WM_APP_TRAY,
        hIcon = _iconHandle,
        szTip = _tooltip
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_APP_TRAY)
        {
            var mouseMsg = lParam.ToInt32() & 0xFFFF;
            if (mouseMsg == NativeMethods.WM_LBUTTONUP || mouseMsg == NativeMethods.WM_LBUTTONDBLCLK)
            {
                handled = true;
                OpenRequested?.Invoke();
            }
            else if (mouseMsg == NativeMethods.WM_RBUTTONUP)
            {
                handled = true;
                ShowContextMenu();
            }
        }
        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        NativeMethods.SetForegroundWindow(_traySink.Handle);
        _contextMenu.IsOpen = true;
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = CreateData(0);
            NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_DELETE, ref data);
            _added = false;
        }

        if (_iconHandle != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(_iconHandle);
            _iconHandle = IntPtr.Zero;
        }

        _traySink.RemoveHook(WndProc);
        _traySink.Dispose();
    }
}
