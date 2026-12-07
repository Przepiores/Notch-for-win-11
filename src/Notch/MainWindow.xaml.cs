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
using Notch.Modules;

namespace Notch;

public partial class MainWindow : Window
{
    private const double CollapsedWidth = 150, CollapsedWidthWithBadge = 230, CollapsedHeight = 34;
    private const double ExpandedWidth = 420;
    // Stałe elementy rozwiniętej wysepki (patrz MainWindow.xaml).
    private const double PaddingTop = 8, HeaderHeight = 36, TabsHeight = 30, ErrorHeight = 18, ContentGap = 8, PaddingBottom = 12;
    private static readonly Duration AnimDuration = new(TimeSpan.FromMilliseconds(170));
    private static readonly CultureInfo Pl = CultureInfo.GetCultureInfo("pl-PL");

    private readonly ConfigService _config;
    private readonly ModuleContext _moduleContext;
    private readonly List<INotchModule> _modules = new();
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _collapseTimer;
    private INotchModule? _active;
    private IntPtr _hwnd;
    private bool _expanded;
    private string? _transientError;
    private DateTime _transientErrorUntil;

    public MainWindow(ConfigService config)
    {
        _config = config;
        _moduleContext = new ModuleContext(config, Dispatcher, ReportError);
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;

        // Zegar budzi się tylko na początku każdej minuty, żeby nie obciążać procesora.
        _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
        _clockTimer.Tick += (_, _) => { OnMinute(); ScheduleNextClockTick(); };

        _collapseTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(250) };
        _collapseTimer.Tick += (_, _) => { _collapseTimer.Stop(); SetExpanded(false); };

        _config.Changed += (_, _) => ApplyConfig();

        ApplyConfig();
        ScheduleNextClockTick();
        Closed += (_, _) => { foreach (var m in _modules) SafeCall(m, () => m.Dispose()); };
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

    // ---------- Moduły i zakładki ----------

    private void ApplyConfig()
    {
        var wanted = _config.Current.Modules ?? ModuleRegistry.DefaultEnabled.ToList();

        // Usuń moduły, które wyłączono.
        foreach (var m in _modules.Where(m => !wanted.Contains(m.Id, StringComparer.OrdinalIgnoreCase)).ToList())
        {
            if (m == _active && _expanded) SafeCall(m, m.OnHidden);
            m.StateChanged -= OnModuleStateChanged;
            SafeCall(m, m.Dispose);
            _modules.Remove(m);
            if (m == _active) { _active = null; ModuleHost.Content = null; }
        }

        // Dodaj nowe i ułóż w kolejności z config.json.
        var ordered = new List<INotchModule>();
        foreach (string id in wanted)
        {
            var existing = _modules.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));
            if (existing is null && ModuleRegistry.TryCreate(id, out var created))
            {
                existing = created;
                SafeCall(existing, () =>
                {
                    existing.Initialize(_moduleContext);
                    _ = existing.View; // utwórz widok od razu
                });
                existing.StateChanged += OnModuleStateChanged;
            }
            if (existing is not null) ordered.Add(existing);
        }
        _modules.Clear();
        _modules.AddRange(ordered);

        foreach (var m in _modules) SafeCall(m, () => m.OnConfigChanged(_config.Current));

        if (_active is null || !_modules.Contains(_active))
            SelectModule(_modules.FirstOrDefault(), notify: true);

        RebuildTabs();
        RefreshHeader();
        ApplySize(animate: false);
    }

    private void RebuildTabs()
    {
        TabStrip.Children.Clear();
        TabStrip.Visibility = _modules.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_modules.Count <= 1) return;

        foreach (var m in _modules)
        {
            var tab = new Button
            {
                Content = m.Title,
                Style = (Style)FindResource("NotchTab"),
                Tag = m == _active ? "active" : null,
            };
            var module = m;
            tab.Click += (_, _) => SelectModule(module, notify: true);
            TabStrip.Children.Add(tab);
        }
    }

    private void SelectModule(INotchModule? module, bool notify)
    {
        if (module == _active) return;
        if (notify && _expanded && _active is not null) SafeCall(_active, _active.OnHidden);

        _active = module;
        ModuleHost.Content = module?.View;
        if (notify && _expanded && module is not null) SafeCall(module, module.OnShown);

        for (int i = 0; i < TabStrip.Children.Count && i < _modules.Count; i++)
            ((Button)TabStrip.Children[i]).Tag = _modules[i] == _active ? "active" : null;

        if (_expanded) ApplySize(animate: true);
    }

    private void OnModuleStateChanged(object? sender, EventArgs e)
    {
        RefreshHeader();
        ApplySize(animate: _expanded);
    }

    private void SafeCall(INotchModule module, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ReportError($"Moduł \"{module.Title}\" zgłosił błąd: {ex.Message}", showDialog: false);
        }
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
        if (_expanded == expand) { if (!animate) ApplySize(false); return; }
        _expanded = expand;

        if (expand)
        {
            RefreshHeader();
            if (_active is not null) SafeCall(_active, _active.OnShown);
            CollapsedPanel.Visibility = Visibility.Collapsed;
            ExpandedPanel.Visibility = Visibility.Visible;
            ExpandedPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, animate ? AnimDuration : new Duration(TimeSpan.Zero)));
        }
        else
        {
            if (_active is not null) SafeCall(_active, _active.OnHidden);
            ExpandedPanel.BeginAnimation(OpacityProperty, null);
            ExpandedPanel.Opacity = 0;
            ExpandedPanel.Visibility = Visibility.Collapsed;
            CollapsedPanel.Visibility = Visibility.Visible;
        }
        ApplySize(animate);
    }

    private void ApplySize(bool animate)
    {
        double width, height;
        if (_expanded)
        {
            width = ExpandedWidth;
            height = PaddingTop + HeaderHeight
                     + (TabStrip.Visibility == Visibility.Visible ? TabsHeight : 0)
                     + (ErrorText.Visibility == Visibility.Visible ? ErrorHeight : 0)
                     + ContentGap + (_active?.ContentHeight ?? 0) + PaddingBottom;
            height = Math.Min(height, Height - 2);
        }
        else
        {
            width = CollapsedBadge.Visibility == Visibility.Visible ? CollapsedWidthWithBadge : CollapsedWidth;
            height = CollapsedHeight;
        }

        Duration d = animate ? AnimDuration : new Duration(TimeSpan.Zero);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        Island.BeginAnimation(WidthProperty, new DoubleAnimation(width, d) { EasingFunction = ease });
        Island.BeginAnimation(HeightProperty, new DoubleAnimation(height, d) { EasingFunction = ease });
    }

    // ---------- Zegar, nagłówek, błędy ----------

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
        OnMinute();
        ScheduleNextClockTick();
    }

    private void OnMinute()
    {
        DateTime now = DateTime.Now;
        foreach (var m in _modules) SafeCall(m, () => m.OnMinuteTick(now));
        RefreshHeader();
    }

    private void RefreshHeader()
    {
        DateTime now = DateTime.Now;
        string time = now.ToString("HH:mm", Pl);
        CollapsedClock.Text = time;
        ExpandedClock.Text = time;

        string date = now.ToString("dddd, d MMMM", Pl);
        DateText.Text = date.Length > 0 ? char.ToUpper(date[0], Pl) + date[1..] : date;

        string? badge = _modules.Select(m => m.Badge).FirstOrDefault(b => !string.IsNullOrWhiteSpace(b));
        CollapsedBadge.Text = badge ?? "";
        bool badgeVisible = badge is not null;
        bool badgeChanged = (CollapsedBadge.Visibility == Visibility.Visible) != badgeVisible;
        CollapsedBadge.Visibility = badgeVisible ? Visibility.Visible : Visibility.Collapsed;

        var errors = new List<string>();
        if (_transientError is not null && now < _transientErrorUntil) errors.Add(_transientError);
        else _transientError = null;
        errors.AddRange(_config.Errors);

        bool errorsVisible = errors.Count > 0;
        bool errorsChanged = (ErrorText.Visibility == Visibility.Visible) != errorsVisible;
        if (errorsVisible)
        {
            ErrorText.Text = "⚠ " + errors[0] + (errors.Count > 1 ? $" (+{errors.Count - 1})" : "");
            ErrorText.ToolTip = string.Join("\n", errors);
        }
        ErrorText.Visibility = errorsVisible ? Visibility.Visible : Visibility.Collapsed;
        CollapsedWarn.Visibility = errorsVisible ? Visibility.Visible : Visibility.Collapsed;

        if (badgeChanged || errorsChanged) ApplySize(animate: true);
    }

    private void ReportError(string message) => ReportError(message, showDialog: true);

    private void ReportError(string message, bool showDialog)
    {
        _transientError = message.Replace('\n', ' ');
        _transientErrorUntil = DateTime.Now.AddMinutes(1);
        RefreshHeader();
        if (showDialog) MessageBox.Show(message, "Notch", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
