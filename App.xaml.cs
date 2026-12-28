using System.Drawing;
using System.Net.Http;
using System.Windows;
using LyricsDesktopWidget.Models;
using LyricsDesktopWidget.Services;
using Forms = System.Windows.Forms;

namespace LyricsDesktopWidget;

public partial class App : System.Windows.Application
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private SettingsService _settingsService = null!;
    private SpotifyService _spotifyService = null!;
    private SmtcPlaybackService _smtcService = null!;
    private LyricsService _lyricsService = null!;
    private AppSettings _settings = null!;

    private MainWindow? _widgetWindow;
    private SettingsWindow? _settingsWindow;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ContextMenuStrip? _trayMenu;
    private Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "LyricsDesktopWidget_SingleInstance_Mutex", out var isNew);
        if (!isNew)
        {
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _settings = _settingsService.Load();
        _settings.StartWithWindows = StartupService.IsEnabled();
        ThemeService.ApplyAppTheme(_settings.AppTheme);

        _spotifyService = new SpotifyService(_http, _settingsService);
        _smtcService = new SmtcPlaybackService();
        _lyricsService = new LyricsService(_http);

        _widgetWindow = new MainWindow(
            _settings,
            _settingsService,
            _spotifyService,
            _smtcService,
            _lyricsService,
            OpenSettingsWindow,
            ShutdownApp);

        SetupTrayIcon();
        _widgetWindow.Show();
    }

    private void SetupTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Открыть настройки", null, (_, _) => OpenSettingsWindow());

        var opacityMenu = new Forms.ToolStripMenuItem("Прозрачность фона");
        opacityMenu.DropDownItems.Add("0% (полностью прозрачный)", null, (_, _) => SetQuickOpacity(0.0));
        opacityMenu.DropDownItems.Add("25%", null, (_, _) => SetQuickOpacity(0.25));
        opacityMenu.DropDownItems.Add("50%", null, (_, _) => SetQuickOpacity(0.50));
        opacityMenu.DropDownItems.Add("75%", null, (_, _) => SetQuickOpacity(0.75));
        menu.Items.Add(opacityMenu);

        var lockItem = new Forms.ToolStripMenuItem("Закрепить позицию")
        {
            Checked = _settings.LockPosition,
            CheckOnClick = true
        };
        lockItem.Click += (_, _) =>
        {
            _settings.LockPosition = lockItem.Checked;
            _settingsService.Save(_settings);
            _widgetWindow?.ApplySettings();
        };
        menu.Items.Add(lockItem);

        menu.Items.Add("Обновить текст", null, (_, _) => _widgetWindow?.ForceRefreshLyrics());
        menu.Items.Add("Сбросить позицию", null, (_, _) => _widgetWindow?.ResetPosition());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ShutdownApp());

        menu.Opening += (_, _) =>
        {
            lockItem.Checked = _settings.LockPosition;
            ThemeService.ApplyTrayMenuTheme(menu, _settings.AppTheme);
        };

        _trayMenu = menu;
        ThemeService.ApplyTrayMenuTheme(_trayMenu, _settings.AppTheme);

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = LoadAppIcon(),
            Text = "Lyrics Spotify Widget (нажмите для настроек)",
            Visible = true,
            ContextMenuStrip = menu
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                OpenSettingsWindow();
            }
        };
        _trayIcon.DoubleClick += (_, _) => OpenSettingsWindow();
    }

    private void SetQuickOpacity(double value)
    {
        _settings.BackgroundOpacity = value;
        _settingsService.Save(_settings);
        _widgetWindow?.ApplySettings();
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            var streamInfo = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (streamInfo?.Stream is not null)
            {
                using var stream = streamInfo.Stream;
                return new Icon(stream, new System.Drawing.Size(32, 32));
            }
        }
        catch
        {
            // Fall back to generated icon if resource is missing.
        }

        return CreateMinimalIcon();
    }

    private static Icon CreateMinimalIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bg = new SolidBrush(Color.FromArgb(255, 59, 130, 246));
        g.FillEllipse(bg, 2, 2, 28, 28);

        using var pen = new Pen(Color.White, 2.5f);
        g.DrawLine(pen, 9, 13, 23, 13);
        g.DrawLine(pen, 9, 19, 18, 19);

        return Icon.FromHandle(bmp.GetHicon());
    }

    private void OpenSettingsWindow()
    {
        if (_settingsWindow is not null && _settingsWindow.IsLoaded)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }
            _settingsWindow.Topmost = true;
            _settingsWindow.Topmost = false;
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(
            _settings,
            _settingsService,
            _spotifyService,
            () =>
            {
                _widgetWindow?.ApplySettings();
                ThemeService.ApplyTrayMenuTheme(_trayMenu, _settings.AppTheme);
            },
            () => _widgetWindow?.ForceRefreshLyrics(),
            () => _widgetWindow?.GetStatusSummary() ?? string.Empty);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ShutdownApp()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _settingsWindow?.Close();
        _widgetWindow?.Close();
        _http.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }
}
