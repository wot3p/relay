using System.Runtime.InteropServices;
using System.Windows;
using Relay.Windows.Interop;

namespace Relay.Windows.Automation;

public readonly record struct ScreenAnchor(
    double LeftPx,
    double TopPx,
    double WidthPx,
    double HeightPx,
    bool IsFromInputElement);

public static class ScreenPositionHelper
{
    public static ScreenAnchor GetCaretOrCursorAnchor(IntPtr foregroundHwnd)
    {
        if (foregroundHwnd != IntPtr.Zero)
        {
            var threadId = NativeMethods.GetWindowThreadProcessId(foregroundHwnd, out _);
            if (threadId != 0)
            {
                var gui = new NativeMethods.GUITHREADINFO
                {
                    cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>()
                };

                if (NativeMethods.GetGUIThreadInfo(threadId, ref gui) &&
                    gui.hwndCaret != IntPtr.Zero &&
                    (gui.rcCaret.Width > 0 || gui.rcCaret.Height > 0))
                {
                    var topLeft = new NativeMethods.POINT { X = gui.rcCaret.Left, Y = gui.rcCaret.Top };
                    if (NativeMethods.ClientToScreen(gui.hwndCaret, ref topLeft))
                    {
                        return new ScreenAnchor(
                            topLeft.X,
                            topLeft.Y,
                            Math.Max(gui.rcCaret.Width, 12),
                            Math.Max(gui.rcCaret.Height, 20),
                            IsFromInputElement: true);
                    }
                }
            }
        }

        if (NativeMethods.GetCursorPos(out var pt))
        {
            return new ScreenAnchor(pt.X, pt.Y, 12, 20, IsFromInputElement: false);
        }

        return new ScreenAnchor(240, 240, 12, 20, IsFromInputElement: false);
    }

    /// <summary>
    /// Computes PerMonitorV2 DPI-aware WPF (DIP) coordinates for placing the floating overlay
    /// cleanly above (preferred) or below the anchor without clipping any monitor edge.
    /// </summary>
    public static Point CalculateOverlayPositionDip(
        ScreenAnchor anchorPx,
        double overlayWidthDip,
        double overlayHeightDip)
    {
        var probe = new NativeMethods.POINT
        {
            X = (int)Math.Round(anchorPx.LeftPx + anchorPx.WidthPx / 2.0),
            Y = (int)Math.Round(anchorPx.TopPx + anchorPx.HeightPx / 2.0)
        };

        var monitor = NativeMethods.MonitorFromPoint(probe, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return new Point(120, 120);
        }

        double scaleX = 1.0;
        double scaleY = 1.0;
        if (NativeMethods.GetDpiForMonitor(monitor, 0 /* MDT_EFFECTIVE_DPI */, out var dpiX, out var dpiY) == 0 &&
            dpiX > 0 && dpiY > 0)
        {
            scaleX = dpiX / 96.0;
            scaleY = dpiY / 96.0;
        }

        double workLeft = info.rcWork.Left / scaleX;
        double workTop = info.rcWork.Top / scaleY;
        double workRight = info.rcWork.Right / scaleX;
        double workBottom = info.rcWork.Bottom / scaleY;

        double anchorLeft = anchorPx.LeftPx / scaleX;
        double anchorTop = anchorPx.TopPx / scaleY;
        double anchorBottom = (anchorPx.TopPx + anchorPx.HeightPx) / scaleY;

        const double margin = 12.0;
        const double gap = 10.0;

        double desiredLeft = anchorLeft;
        double desiredTop = anchorTop - overlayHeightDip - gap;

        // If placing above clips the top edge of the monitor, place below the input
        if (desiredTop < workTop + margin)
        {
            desiredTop = anchorBottom + gap;
        }

        // Clamp cleanly within current monitor working area
        desiredLeft = Math.Clamp(desiredLeft, workLeft + margin, Math.Max(workLeft + margin, workRight - overlayWidthDip - margin));
        desiredTop = Math.Clamp(desiredTop, workTop + margin, Math.Max(workTop + margin, workBottom - overlayHeightDip - margin));

        return new Point(desiredLeft, desiredTop);
    }

    /// <summary>
    /// Computes PerMonitorV2 DPI-aware upper-center coordinates on the monitor currently holding the cursor
    /// for Spotlight-style Quick Translate popups.
    /// </summary>
    public static Point CalculateCenteredPopupPositionDip(double popupWidthDip)
    {
        var anchor = GetCaretOrCursorAnchor(IntPtr.Zero);
        var probe = new NativeMethods.POINT { X = (int)Math.Round(anchor.LeftPx), Y = (int)Math.Round(anchor.TopPx) };
        var monitor = NativeMethods.MonitorFromPoint(probe, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
            return new Point(220, 140);

        double scaleX = 1.0, scaleY = 1.0;
        if (NativeMethods.GetDpiForMonitor(monitor, 0, out var dpiX, out var dpiY) == 0 && dpiX > 0 && dpiY > 0)
        {
            scaleX = dpiX / 96.0;
            scaleY = dpiY / 96.0;
        }

        double workLeft = info.rcWork.Left / scaleX;
        double workTop = info.rcWork.Top / scaleY;
        double workWidth = (info.rcWork.Right - info.rcWork.Left) / scaleX;
        double workHeight = (info.rcWork.Bottom - info.rcWork.Top) / scaleY;

        double left = Math.Round(workLeft + Math.Max(16, (workWidth - popupWidthDip) / 2.0));
        double top = Math.Round(workTop + Math.Max(48, workHeight * 0.22));
        return new Point(left, top);
    }
}
