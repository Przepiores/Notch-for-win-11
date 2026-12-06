using System;
using System.Windows;
using Notch.Config;

namespace Notch;

public partial class App : Application
{
    private ConfigService? _config;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _config = new ConfigService(Dispatcher);
        _config.Load();
        _config.StartWatching();

        _window = new MainWindow(_config);
        _window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _config?.Dispose();
        base.OnExit(e);
    }
}
