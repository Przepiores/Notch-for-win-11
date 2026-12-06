using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Notch.Config;
using Notch.Interop;
using Notch.Services;

namespace Notch;

/// <summary>Ikona w zasobniku: ustawienia, autostart, wyjście.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly Icon _iconImage;
    private readonly ConfigService _config;
    private readonly ToolStripMenuItem _autostartItem;

    public event EventHandler? ExitRequested;

    public TrayIcon(ConfigService config)
    {
        _config = config;
        _iconImage = CreateIcon();

        _autostartItem = new ToolStripMenuItem("Uruchamiaj przy logowaniu") { CheckOnClick = false };
        _autostartItem.Click += (_, _) => ToggleAutostart();

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Notch") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Ustawienia (config.json)", null, (_, _) => OpenConfig());
        menu.Items.Add("Przeładuj ustawienia", null, (_, _) => _config.Load());
        menu.Items.Add(_autostartItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Zakończ", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));
        menu.Opening += (_, _) => _autostartItem.Checked = SafeIsAutostartEnabled();

        _icon = new NotifyIcon
        {
            Icon = _iconImage,
            Text = "Notch",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => OpenConfig();
    }

    public void ShowWarning(string title, string text)
    {
        _icon.BalloonTipTitle = title;
        _icon.BalloonTipText = text.Length > 250 ? text[..250] + "…" : text;
        _icon.BalloonTipIcon = ToolTipIcon.Warning;
        _icon.ShowBalloonTip(5000);
    }

    private void OpenConfig()
    {
        try
        {
            if (!System.IO.File.Exists(_config.FilePath)) _config.Load();
            try
            {
                using var _ = Process.Start(new ProcessStartInfo(_config.FilePath) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                // Brak programu skojarzonego z .json – otwieramy w Notatniku.
                using var _ = Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { _config.FilePath } });
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Nie udało się otworzyć ustawień:\n{_config.FilePath}\n\n{ex.Message}",
                "Notch", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
    }

    private void ToggleAutostart()
    {
        try
        {
            bool enable = !SafeIsAutostartEnabled();
            AutostartService.SetEnabled(enable);
            _autostartItem.Checked = enable;
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Nie udało się zmienić autostartu:\n{ex.Message}",
                "Notch", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
    }

    private static bool SafeIsAutostartEnabled()
    {
        try { return AutostartService.IsEnabled(); } catch { return false; }
    }

    /// <summary>Rysuje prostą ikonę: czarna "wysepka" z białą kreską.</summary>
    private static Icon CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var path = new GraphicsPath();
            var rect = new Rectangle(2, 8, 28, 16);
            int r = 8;
            path.AddArc(rect.X, rect.Y, r * 2, r * 2, 180, 90);
            path.AddArc(rect.Right - r * 2, rect.Y, r * 2, r * 2, 270, 90);
            path.AddArc(rect.Right - r * 2, rect.Bottom - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(rect.X, rect.Bottom - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            using var fill = new SolidBrush(Color.FromArgb(255, 20, 20, 20));
            using var pen = new Pen(Color.FromArgb(255, 200, 200, 200), 1.5f);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
            using var white = new SolidBrush(Color.White);
            g.FillEllipse(white, 20, 13, 6, 6);
        }
        IntPtr h = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(h).Clone(); }
        finally { NativeMethods.DestroyIcon(h); }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _iconImage.Dispose();
    }
}
