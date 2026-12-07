using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Notch.Config;
using Notch.Services;

namespace Notch.Modules.Disk;

public sealed class DiskSettings
{
    [JsonPropertyName("litera")]
    public string Letter { get; set; } = "C";

    [JsonPropertyName("progGB")]
    public double ThresholdGb { get; set; } = 30;
}

/// <summary>
/// Zakładka "Dysk": wolne miejsce i ostrzeżenie poniżej progu.
/// Na razie prosty przykład modułu, który sprawdza architekturę zakładek.
/// </summary>
public sealed class DiskModule : NotchModuleBase
{
    private DiskSettings _settings = new();
    private string? _settingsError;
    private TextBlock? _main, _side, _hint;
    private Border? _barFill;
    private Grid? _bar;

    public override string Id => "dysk";
    public override string Title => "Dysk";
    public override double ContentHeight => _hint?.Visibility == Visibility.Visible ? 90 : 72;

    private string Letter => (_settings.Letter ?? "C").Trim().TrimEnd(':', '\\').ToUpperInvariant() is { Length: > 0 } l ? l[..1] : "C";

    protected override FrameworkElement CreateView()
    {
        var root = new StackPanel();

        var top = new DockPanel { LastChildFill = true };
        _side = new TextBlock { FontSize = 13, Foreground = (Brush)Application.Current.FindResource("MutedBrush"), VerticalAlignment = VerticalAlignment.Bottom };
        DockPanel.SetDock(_side, Dock.Right);
        _main = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = (Brush)Application.Current.FindResource("TextBrush") };
        top.Children.Add(_side);
        top.Children.Add(_main);

        _bar = new Grid { Height = 6, Margin = new Thickness(0, 6, 0, 0) };
        _bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = (Brush)Application.Current.FindResource("SurfaceBrush") });
        _barFill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
        _bar.Children.Add(_barFill);
        _bar.SizeChanged += (_, _) => Refresh();

        var actions = new UniformGrid { Rows = 1, Columns = 2, Margin = new Thickness(-4, 8, -4, 0) };
        actions.Children.Add(MakeButton("Otwórz dysk", () => ActionLauncher.Launch(Letter + @":\")));
        actions.Children.Add(MakeButton("Oczyszczanie dysku", StartCleanup));

        _hint = new TextBlock { FontSize = 12, Margin = new Thickness(0, 4, 0, 0), Foreground = (Brush)Application.Current.FindResource("WarnBrush"), Visibility = Visibility.Collapsed };

        root.Children.Add(top);
        root.Children.Add(_bar);
        root.Children.Add(actions);
        root.Children.Add(_hint);
        return root;
    }

    private Button MakeButton(string label, Func<string?> action)
    {
        var b = new Button { Content = label, Style = (Style)Application.Current.FindResource("NotchButton") };
        b.Click += (_, _) =>
        {
            string? error = action();
            if (error is not null) Context.ReportError(error);
        };
        return b;
    }

    private string? StartCleanup()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("cleanmgr.exe") { ArgumentList = { "/d", Letter }, UseShellExecute = false });
            return null;
        }
        catch (Exception ex)
        {
            return $"Nie udało się uruchomić Oczyszczania dysku:\n{ex.Message}";
        }
    }

    public override void OnConfigChanged(AppConfig config)
    {
        _settings = Context.GetSettings<DiskSettings>(Id, out _settingsError);
        Refresh();
    }

    public override void OnMinuteTick(DateTime now) => Refresh();
    public override void OnShown() => Refresh();

    private void Refresh()
    {
        DriveInfo drive;
        try
        {
            drive = new DriveInfo(Letter);
            if (!drive.IsReady) throw new IOException("Dysk niegotowy.");
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Badge = null;
            if (_main is not null) _main.Text = $"{Letter}: niedostępny";
            if (_side is not null) _side.Text = "";
            if (_barFill is not null) _barFill.Width = 0;
            return;
        }

        double freeGb = drive.AvailableFreeSpace / 1024d / 1024d / 1024d;
        double totalGb = drive.TotalSize / 1024d / 1024d / 1024d;
        bool low = freeGb < _settings.ThresholdGb;

        // Ostrzeżenie widać obok godziny nawet przy zwiniętej wysepce.
        Badge = low ? $"{Letter}: {freeGb:0} GB" : null;

        if (_main is null || _side is null || _barFill is null || _bar is null || _hint is null) return;

        _main.Text = $"{Letter}: {freeGb:0} GB wolne";
        _side.Text = $"z {totalGb:0} GB";
        double used = totalGb > 0 ? 1 - freeGb / totalGb : 0;
        _barFill.Width = Math.Max(0, _bar.ActualWidth * used);
        _barFill.Background = (Brush)Application.Current.FindResource(low ? "WarnBrush" : "TextBrush");

        string? hint = _settingsError ?? (low ? $"Mniej niż {_settings.ThresholdGb:0} GB wolnego miejsca." : null);
        _hint.Text = hint ?? "";
        var visibility = hint is null ? Visibility.Collapsed : Visibility.Visible;
        if (_hint.Visibility != visibility)
        {
            _hint.Visibility = visibility;
            RaiseStateChanged(); // zmieniła się wysokość treści
        }
    }
}
