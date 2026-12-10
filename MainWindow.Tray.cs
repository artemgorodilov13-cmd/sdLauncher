using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace GameLauncher;

public partial class MainWindow
{
    private WinForms.NotifyIcon? _tray;
    private WinForms.ToolStripMenuItem? _miOpen, _miAuto, _miExit, _miRu, _miEn;
    private bool _reallyExit;
    private bool _hintShown;

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "SDLauncher";

    private void InitTray()
    {
        var menu = new WinForms.ContextMenuStrip();

        _miOpen = new WinForms.ToolStripMenuItem(Loc.T("TrayOpen"), null, (_, _) => ShowFromTray());
        menu.Items.Add(_miOpen);

        var auto = new WinForms.ToolStripMenuItem(Loc.T("TrayAutostart"))
        {
            CheckOnClick = true,
            Checked = IsAutostart()
        };
        auto.CheckedChanged += (_, _) => SetAutostart(auto.Checked);
        _miAuto = auto;
        menu.Items.Add(auto);

        _miRu = new WinForms.ToolStripMenuItem("Русский", null, (_, _) => Loc.SetLanguage("ru"));
        _miEn = new WinForms.ToolStripMenuItem("English", null, (_, _) => Loc.SetLanguage("en"));
        var lang = new WinForms.ToolStripMenuItem("Язык / Language");
        lang.DropDownItems.Add(_miRu);
        lang.DropDownItems.Add(_miEn);
        menu.Items.Add(lang);

        menu.Items.Add(new WinForms.ToolStripSeparator());

        _miExit = new WinForms.ToolStripMenuItem(Loc.T("TrayExit"), null, (_, _) => ExitApp());
        menu.Items.Add(_miExit);

        _tray = new WinForms.NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = "SDLauncher",
            ContextMenuStrip = menu,
            Visible = true
        };
        _tray.DoubleClick += (_, _) => ShowFromTray();

        UpdateTrayTexts();

        Application.Current.SessionEnding += (_, _) =>
        {
            _reallyExit = true;
            FlushSessions();
        };
    }

    private void UpdateTrayTexts()
    {
        if (_miOpen != null) _miOpen.Text = Loc.T("TrayOpen");
        if (_miAuto != null) _miAuto.Text = Loc.T("TrayAutostart");
        if (_miExit != null) _miExit.Text = Loc.T("TrayExit");
        if (_miRu != null) _miRu.Checked = Loc.Language == "ru";
        if (_miEn != null) _miEn.Checked = Loc.Language == "en";
    }

    public void RequestExit()
    {
        FlushSessions();
        _reallyExit = true;
        _tray?.Dispose();
        Application.Current.Shutdown();
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_reallyExit)
        {
            e.Cancel = true;
            Hide();

            if (!_hintShown && _tray != null)
            {
                _hintShown = true;
                _tray.ShowBalloonTip(2500, "SDLauncher", Loc.T("TrayHint"),
                    WinForms.ToolTipIcon.Info);
            }

            GC.Collect();
            return;
        }

        _tray?.Dispose();
        base.OnClosing(e);
    }

    private void ExitApp()
    {
        if (_sessions.Count > 0)
        {
            var answer = MessageBox.Show(
                Loc.T("ExitGameRunning"),
                Loc.T("ExitTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;
        }

        RequestExit();
    }


    private static bool IsAutostart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) != null;
    }

    private static void SetAutostart(bool on)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (key == null) return;

        if (on) key.SetValue(RunName, $"\"{Environment.ProcessPath}\" --tray");
        else key.DeleteValue(RunName, false);
    }


    private static Drawing.Icon CreateTrayIcon()
    {
        using var bmp = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            using var brush = new Drawing.Drawing2D.LinearGradientBrush(
                new Drawing.Rectangle(0, 0, 32, 32),
                Drawing.Color.FromArgb(91, 140, 255),
                Drawing.Color.FromArgb(76, 76, 245), 45f);
            using var path = RoundedRect(new Drawing.Rectangle(0, 0, 31, 31), 10);
            g.FillPath(brush, path);

            using var font = new Drawing.Font("Segoe UI", 18, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
            using var fmt = new Drawing.StringFormat
            {
                Alignment = Drawing.StringAlignment.Center,
                LineAlignment = Drawing.StringAlignment.Center
            };
            g.DrawString("S", font, Drawing.Brushes.White, new Drawing.RectangleF(0, 0, 32, 33), fmt);
        }
        return Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    private static Drawing.Drawing2D.GraphicsPath RoundedRect(Drawing.Rectangle r, int d)
    {
        var p = new Drawing.Drawing2D.GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
