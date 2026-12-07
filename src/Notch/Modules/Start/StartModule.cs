using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Notch.Config;
using Notch.Services;

namespace Notch.Modules.Start;

/// <summary>Zakładka "Start": najbliższe przypomnienie i trzy przyciski z config.json.</summary>
public sealed class StartModule : NotchModuleBase
{
    private StartView? _view;

    public override string Id => "start";
    public override string Title => "Start";
    public override double ContentHeight => 62;

    protected override FrameworkElement CreateView() => _view = new StartView();

    public override void OnConfigChanged(AppConfig config)
    {
        RebuildButtons(config);
        RefreshReminder(DateTime.Now);
    }

    public override void OnMinuteTick(DateTime now) => RefreshReminder(now);

    public override void OnShown() => RefreshReminder(DateTime.Now);

    private void RefreshReminder(DateTime now)
    {
        if (_view is null) return;
        var next = ReminderService.FindNext(Context.Config.Current.Reminders, now);
        if (next is UpcomingReminder r)
        {
            _view.ReminderText.Text = $"🔔 {ReminderService.Describe(r.When, now)} · {r.Text}";
            _view.ReminderText.ToolTip = $"{r.When:dd.MM.yyyy HH:mm}\n{r.Text}";
        }
        else
        {
            _view.ReminderText.Text = "Brak nadchodzących przypomnień";
            _view.ReminderText.ToolTip = null;
        }
    }

    private void RebuildButtons(AppConfig config)
    {
        if (_view is null) return;
        var host = _view.ButtonsHost;
        host.Children.Clear();

        var buttons = config.Buttons.Take(ConfigService.MaxButtons).ToList();
        host.Columns = Math.Max(1, buttons.Count);
        host.Visibility = buttons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var entry in buttons)
        {
            string label = string.IsNullOrWhiteSpace(entry.Label) ? "(bez nazwy)" : entry.Label!.Trim();
            var btn = new Button
            {
                Content = label,
                Style = (Style)Application.Current.FindResource("NotchButton"),
                ToolTip = string.IsNullOrWhiteSpace(entry.Target) ? "Brak celu" : entry.Target,
            };
            string? target = entry.Target;
            btn.Click += (_, _) =>
            {
                string? error = ActionLauncher.Launch(target);
                if (error is not null) Context.ReportError(error);
            };
            host.Children.Add(btn);
        }
    }
}
