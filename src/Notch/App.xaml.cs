using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Notch.Config;
using Notch.Services;

namespace Notch;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstance;
    private ConfigService? _config;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private DispatcherTimer? _fullscreenTimer;
    private bool _hiddenForFullscreen;
    private string _lastReportedErrors = "";
    private bool _crashDialogShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log(args.ExceptionObject?.ToString() ?? "nieznany błąd");

        _singleInstance = new Mutex(initiallyOwned: true, @"Local\Notch-Przepiores-SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show("Notch już działa. Znajdziesz go w zasobniku obok zegara.", "Notch",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _config = new ConfigService(Dispatcher);
        _config.Load();
        _config.StartWatching();

        try { AutostartService.RepairPathIfMoved(); } catch (Exception ex) { Log("Autostart: " + ex); }

        _tray = new TrayIcon(_config);
        _tray.ExitRequested += (_, _) => Shutdown();

        _config.Changed += (_, _) => ReportConfigErrors();
        ReportConfigErrors();

        _window = new MainWindow(_config);
        _window.Show();

        // Sprawdzanie pełnego ekranu raz na sekundę: kilka wywołań WinAPI, pomijalny koszt.
        _fullscreenTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
            (_, _) => CheckFullscreen(), Dispatcher);
        _fullscreenTimer.Start();

        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.TimeChanged += OnTimeChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    private void CheckFullscreen()
    {
        if (_window is null) return;
        bool fullscreen;
        try { fullscreen = FullscreenDetector.IsFullscreenOnPrimary(_window.Handle); }
        catch { fullscreen = false; }

        if (fullscreen && !_hiddenForFullscreen)
        {
            _hiddenForFullscreen = true;
            _window.CollapseNow();
            _window.Hide();
        }
        else if (!fullscreen && _hiddenForFullscreen)
        {
            _hiddenForFullscreen = false;
            _window.Show();
            _window.PlaceAtTopOfPrimaryScreen();
            _window.BringToTopWithoutFocus();
        }
    }

    private void ReportConfigErrors()
    {
        if (_config is null || _tray is null) return;
        string joined = string.Join("\n", _config.Errors);
        if (joined == _lastReportedErrors) return;
        _lastReportedErrors = joined;
        if (_config.Errors.Count > 0)
            _tray.ShowWarning("Problem z config.json", string.Join("\n", _config.Errors.Take(3)));
    }

    private void OnDisplayChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => _window?.PlaceAtTopOfPrimaryScreen());

    private void OnTimeChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => _window?.OnTimeChanged());

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
            Dispatcher.BeginInvoke(() => { _window?.OnTimeChanged(); _window?.PlaceAtTopOfPrimaryScreen(); });
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log(e.Exception.ToString());
        e.Handled = true;
        if (_crashDialogShown) return;
        _crashDialogShown = true;
        MessageBox.Show($"Wystąpił nieoczekiwany błąd, ale Notch działa dalej.\n\n{e.Exception.Message}\n\nSzczegóły zapisano w:\n{LogPath}",
            "Notch", MessageBoxButton.OK, MessageBoxImage.Warning);
        _crashDialogShown = false;
    }

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Notch", "notch.log");

    private static void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}{Environment.NewLine}");
        }
        catch
        {
            // Logowanie nie może samo wywołać awarii.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.TimeChanged -= OnTimeChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _fullscreenTimer?.Stop();
        _tray?.Dispose();
        _config?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
