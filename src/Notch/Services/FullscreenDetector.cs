using System;
using System.Text;
using Notch.Interop;

namespace Notch.Services;

/// <summary>Sprawdza, czy na ekranie głównym działa aplikacja pełnoekranowa (gra, film, prezentacja).</summary>
public static class FullscreenDetector
{
    private static readonly StringBuilder ClassBuffer = new(64);

    public static bool IsFullscreenOnPrimary(IntPtr ownWindow)
    {
        // 1. Ekskluzywny pełny ekran Direct3D, tryb prezentacji itp. – zgłaszane przez system.
        if (NativeMethods.SHQueryUserNotificationState(out var state) == 0 &&
            state is NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                  or NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE
                  or NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY)
        {
            return true;
        }

        // 2. Okno bez ramki zakrywające cały ekran główny (większość współczesnych gier, F11 w przeglądarce).
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == ownWindow) return false;
        if (fg == NativeMethods.GetShellWindow() || fg == NativeMethods.GetDesktopWindow()) return false;
        if (!NativeMethods.IsWindowVisible(fg)) return false;

        ClassBuffer.Clear();
        NativeMethods.GetClassName(fg, ClassBuffer, ClassBuffer.Capacity);
        string cls = ClassBuffer.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;

        IntPtr fgMonitor = NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONULL);
        IntPtr primary = NativeMethods.MonitorFromPoint(new NativeMethods.POINT { X = 0, Y = 0 }, NativeMethods.MONITOR_DEFAULTTOPRIMARY);
        if (fgMonitor == IntPtr.Zero || fgMonitor != primary) return false;

        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(primary, ref info)) return false;
        if (!NativeMethods.GetWindowRect(fg, out var r)) return false;

        var m = info.rcMonitor;
        bool covers = r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
        if (!covers) return false;

        // Zmaksymalizowane zwykłe okno (np. przy autoukrywaniu paska zadań) wystaje poza ekran
        // o niewidoczne ramki, ale ma pasek tytułu – takiego nie traktujemy jak pełnego ekranu.
        bool exact = r.Left == m.Left && r.Top == m.Top && r.Right == m.Right && r.Bottom == m.Bottom;
        long style = NativeMethods.GetWindowLongPtr(fg, NativeMethods.GWL_STYLE).ToInt64();
        bool hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
        return exact || !hasCaption;
    }
}
