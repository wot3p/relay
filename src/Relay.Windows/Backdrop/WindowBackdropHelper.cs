using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Relay.Core.Models;
using Relay.Windows.Interop;

namespace Relay.Windows.Backdrop;

/// <summary>
/// Configures native Windows 11 DWM Mica / Acrylic backdrops, immersive dark mode,
/// rounded corners, and non-activating overlay styles with clean Windows 10 fallbacks.
/// </summary>
public static class WindowBackdropHelper
{
    public static bool IsWindows11OrGreater => Environment.OSVersion.Version.Build >= 22000;
    public static bool SupportsSystemBackdrop => Environment.OSVersion.Version.Build >= 22621;

    public static void ApplyBackdrop(Window window, bool isDarkTheme, BackdropStyle style)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;

        int darkValue = isDarkTheme ? 1 : 0;
        _ = NativeMethods.DwmSetWindowAttribute(
            handle,
            NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE,
            ref darkValue,
            Marshal.SizeOf<int>());

        if (IsWindows11OrGreater)
        {
            int cornerPref = NativeMethods.DWMWCP_ROUND;
            _ = NativeMethods.DwmSetWindowAttribute(
                handle,
                NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref cornerPref,
                Marshal.SizeOf<int>());

            // Subtle hairline border tuned to the theme
            int borderColor = isDarkTheme ? 0x00382D27 : 0x00EAE1DC; // COLORREF 0x00BBGGRR
            _ = NativeMethods.DwmSetWindowAttribute(
                handle,
                NativeMethods.DWMWA_BORDER_COLOR,
                ref borderColor,
                Marshal.SizeOf<int>());
        }

        if (SupportsSystemBackdrop)
        {
            var margins = style == BackdropStyle.Solid
                ? new NativeMethods.MARGINS { Left = 0, Right = 0, Top = 0, Bottom = 0 }
                : new NativeMethods.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };

            _ = NativeMethods.DwmExtendFrameIntoClientArea(handle, ref margins);

            int backdropType = style switch
            {
                BackdropStyle.Mica => NativeMethods.DWMSBT_MAINWINDOW,
                BackdropStyle.Acrylic => NativeMethods.DWMSBT_TRANSIENTWINDOW,
                _ => NativeMethods.DWMSBT_NONE
            };

            _ = NativeMethods.DwmSetWindowAttribute(
                handle,
                NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE,
                ref backdropType,
                Marshal.SizeOf<int>());

            if (style != BackdropStyle.Solid)
            {
                window.Background = Brushes.Transparent;
                if (PresentationSource.FromVisual(window) is HwndSource source && source.CompositionTarget != null)
                    source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }
        }
    }

    /// <summary>
    /// Configures a floating overlay window so it never steals keyboard focus or taskbar space
    /// from the user's active chat or game window.
    /// </summary>
    public static void ConfigureNonActivatingOverlay(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;

        var exStyle = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        _ = NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

        if (HwndSource.FromHwnd(handle) is { } source)
        {
            source.AddHook(OverlayWndProc);
        }
    }

    private static IntPtr OverlayWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }
}
