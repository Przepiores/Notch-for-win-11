using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Notch.Interop;

namespace Notch;

public partial class MainWindow : Window
{
    private IntPtr _hwnd;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;

        // Okno narzędziowe (bez paska zadań i Alt+Tab), które nigdy nie przejmuje fokusu.
        long ex = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));

        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        PlaceAtTopOfPrimaryScreen();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        PlaceAtTopOfPrimaryScreen();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    /// <summary>Wyśrodkowuje okno u góry ekranu głównego (w pikselach fizycznych).</summary>
    public void PlaceAtTopOfPrimaryScreen()
    {
        if (_hwnd == IntPtr.Zero) return;

        IntPtr monitor = NativeMethods.MonitorFromPoint(new NativeMethods.POINT { X = 0, Y = 0 },
            NativeMethods.MONITOR_DEFAULTTOPRIMARY);
        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info)) return;

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        int widthPx = (int)Math.Round(Width * dpi.DpiScaleX);
        int heightPx = (int)Math.Round(Height * dpi.DpiScaleY);
        int x = info.rcMonitor.Left + (info.rcMonitor.Width - widthPx) / 2;
        int y = info.rcMonitor.Top;

        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, x, y, widthPx, heightPx,
            NativeMethods.SWP_NOACTIVATE);
    }

    /// <summary>Przywraca okno na wierzch bez aktywowania go.</summary>
    public void BringToTopWithoutFocus()
    {
        if (_hwnd == IntPtr.Zero) return;
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }
}
