using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Notch.Config;
using Notch.Interop;
using Notch.Services;

namespace Notch;

public partial class MainWindow : Window
{
    private const double CollapsedWidth = 150, CollapsedHeight = 34;
    private const double ExpandedWidth = 420, ExpandedHeight = 166;
    private static readonly Duration AnimDuration = new(TimeSpan.FromMilliseconds(170));
    private static readonly CultureInfo Pl = CultureInfo.GetCultureInfo("pl-PL");

    private readonly ConfigService _config;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _collapseTimer;
    private IntPtr _hwnd;
    private bool _expanded;
    private string? _transientError;
    private DateTime _transientErrorUntil;

    public MainWindow(ConfigService config)
    {
        _config = config;
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;

        // Zegar budzi się tylko na początku każdej minuty, żeby nie obciążać procesora.
        _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
        _clockTimer.Tick += (_, _) => { RefreshContent(); ScheduleNextClockTick(); };

        _collapseTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(250) };
        _collapseTimer.Tick += (_, _) => { _collapseTimer.Stop(); SetExpanded(false); };

        _config.Changed += (_, _) => { RebuildButtons(); RefreshContent(); };

        RebuildButtons();
        RefreshContent();
        ScheduleNextClockTick();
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

    public IntPtr Handle => _hwnd;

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

    // ---------- Położenie ----------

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

    // ---------- Rozwijanie ----------

    private void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        SetExpanded(true);
    }

    private void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        _collapseTimer.Start();
    }

    /// <summary>Natychmiast zwija wysepkę (np. przy ukrywaniu na pełnym ekranie).</summary>
    public void CollapseNow()
    {
        _collapseTimer.Stop();
        SetExpanded(false, animate: false);
    }

    private void SetExpanded(bool expand, bool animate = true)
    {
        if (_expanded == expand && animate) return;
        _expanded = expand;

        if (expand) RefreshContent();

        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        Duration d = animate ? AnimDuration : new Duration(TimeSpan.Zero);

        Island.BeginAnimation(WidthProperty, new DoubleAnimation(expand ? ExpandedWidth : CollapsedWidth, d) { EasingFunction = ease });
        Island.BeginAnimation(HeightProperty, new DoubleAnimation(expand ? ExpandedHeight : CollapsedHeight, d) { EasingFunction = ease });

        if (expand)
        {
            CollapsedPanel.Visibility = Visibility.Collapsed;
            ExpandedPanel.Visibility = Visibility.Visible;
            ExpandedPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, d));
        }
        else
        {
            ExpandedPanel.BeginAnimation(OpacityProperty, null);
            ExpandedPanel.Opacity = 0;
            ExpandedPanel.Visibility = Visibility.Collapsed;
            CollapsedPanel.Visibility = Visibility.Visible;
        }
    }

    // ---------- Treść ----------

    private void ScheduleNextClockTick()
    {
        DateTime now = DateTime.Now;
        DateTime next = now.Date.AddHours(now.Hour).AddMinutes(now.Minute + 1);
        _clockTimer.Stop();
        _clockTimer.Interval = (next - now) + TimeSpan.FromMilliseconds(30);
        _clockTimer.Start();
    }

    /// <summary>Wywoływane po wybudzeniu systemu lub zmianie czasu.</summary>
    public void OnTimeChanged()
    {
        RefreshContent();
        ScheduleNextClockTick();
    }

    private void RefreshContent()
    {
        DateTime now = DateTime.Now;
        string time = now.ToString("HH:mm", Pl);
        CollapsedClock.Text = time;
        ExpandedClock.Text = time;

        string date = now.ToString("dddd, d MMMM", Pl);
        DateText.Text = date.Length > 0 ? char.ToUpper(date[0], Pl) + date[1..] : date;

        var next = ReminderService.FindNext(_config.Current.Reminders, now);
        if (next is UpcomingReminder r)
        {
            ReminderText.Text = $"🔔 {ReminderService.Describe(r.When, now)} · {r.Text}";
            ReminderText.ToolTip = $"{r.When:dd.MM.yyyy HH:mm}\n{r.Text}";
        }
        else
        {
            ReminderText.Text = "Brak nadchodzących przypomnień";
            ReminderText.ToolTip = null;
        }

        var errors = new List<string>();
        if (_transientError is not null && now < _transientErrorUntil) errors.Add(_transientError);
        else _transientError = null;
        errors.AddRange(_config.Errors);

        if (errors.Count > 0)
        {
            ErrorText.Text = "⚠ " + errors[0] + (errors.Count > 1 ? $" (+{errors.Count - 1})" : "");
            ErrorText.ToolTip = string.Join("\n", errors);
            ErrorText.Visibility = Visibility.Visible;
            CollapsedWarn.Visibility = Visibility.Visible;
        }
        else
        {
            ErrorText.Visibility = Visibility.Collapsed;
            CollapsedWarn.Visibility = Visibility.Collapsed;
        }
    }

    private void RebuildButtons()
    {
        ButtonsHost.Children.Clear();
        var buttons = _config.Current.Buttons.Take(ConfigService.MaxButtons).ToList();
        ButtonsHost.Columns = Math.Max(1, buttons.Count);
        ButtonsHost.Visibility = buttons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var entry in buttons)
        {
            string label = string.IsNullOrWhiteSpace(entry.Label) ? "(bez nazwy)" : entry.Label!.Trim();
            var btn = new Button
            {
                Content = label,
                Style = (Style)FindResource("NotchButton"),
                ToolTip = string.IsNullOrWhiteSpace(entry.Target) ? "Brak celu" : entry.Target,
            };
            string? target = entry.Target;
            btn.Click += (_, _) => OnButtonClick(target);
            ButtonsHost.Children.Add(btn);
        }
    }

    private void OnButtonClick(string? target)
    {
        string? error = ActionLauncher.Launch(target);
        if (error is null) return;

        _transientError = error.Replace('\n', ' ');
        _transientErrorUntil = DateTime.Now.AddMinutes(1);
        RefreshContent();
        MessageBox.Show(error, "Notch", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
