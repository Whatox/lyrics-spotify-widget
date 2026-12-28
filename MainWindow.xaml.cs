using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using LyricsDesktopWidget.Models;
using LyricsDesktopWidget.Services;

namespace LyricsDesktopWidget;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly SettingsService _settingsService;
    private readonly SpotifyService _spotifyService;
    private readonly SmtcPlaybackService _smtcService;
    private readonly LyricsService _lyricsService;
    private readonly Action _openSettings;
    private readonly Action _exitApp;

    private readonly DispatcherTimer _syncTimer;
    private readonly DispatcherTimer _typewriterTimer;
    private readonly CancellationTokenSource _cts = new();

    private TrackInfo? _currentTrack;
    private LyricsResult? _currentLyrics;
    private string _loadedLyricsTrackKey = string.Empty;
    private bool _isLoadingLyrics;

    private string _targetLineText = string.Empty;
    private int _typedLength;
    private int _activeLineIndex = -2;
    private int _activeLineStartMs;
    private double _activeLineTypeDurationMs = 1000;
    private DateTimeOffset _manualTypeStartedAt;
    private bool _isStatusMessageMode;
    private bool _isHovered;
    private bool _isDragging;
    private System.Windows.Point _dragStartScreen;
    private double _dragStartLeft;
    private double _dragStartTop;

    public MainWindow(
        AppSettings settings,
        SettingsService settingsService,
        SpotifyService spotifyService,
        SmtcPlaybackService smtcService,
        LyricsService lyricsService,
        Action openSettings,
        Action exitApp)
    {
        InitializeComponent();

        _settings = settings;
        _settingsService = settingsService;
        _spotifyService = spotifyService;
        _smtcService = smtcService;
        _lyricsService = lyricsService;
        _openSettings = openSettings;
        _exitApp = exitApp;

        Left = _settings.WindowLeft;
        Top = _settings.WindowTop;
        Width = Math.Max(MinWidth, _settings.WindowWidth);
        Height = Math.Max(MinHeight, _settings.WindowHeight);

        ApplySettings();

        _syncTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        _syncTimer.Tick += SyncTimer_Tick;

        _typewriterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        _typewriterTimer.Tick += TypewriterTimer_Tick;

        SourceInitialized += (_, _) => DesktopPinning.AttachToDesktop(this);
        Loaded += (_, _) =>
        {
            DesktopPinning.SendToBottom(this);
            _syncTimer.Start();
            _ = PollPlaybackLoopAsync(_cts.Token);
        };
        Closed += (_, _) =>
        {
            _cts.Cancel();
            _syncTimer.Stop();
            _typewriterTimer.Stop();
            SaveBounds();
        };
    }

    public void ApplySettings()
    {
        var isLight = string.Equals(_settings.Theme, "Light", StringComparison.OrdinalIgnoreCase);

        var bgAlpha = (byte)Math.Clamp(Math.Round(_settings.BackgroundOpacity * 255), 0, 245);
        // Keep alpha at least 1 so right-click and drag hit-testing keep working at 0% opacity.
        var hitTestAlpha = bgAlpha == 0 ? (byte)1 : bgAlpha;
        var bgColor = isLight
            ? System.Windows.Media.Color.FromArgb(hitTestAlpha, 255, 255, 255)
            : System.Windows.Media.Color.FromArgb(hitTestAlpha, 17, 24, 39);

        CardBorder.Background = new SolidColorBrush(bgColor);
        CardBorder.CornerRadius = new CornerRadius(Math.Clamp(_settings.CornerRadius, 0, 32));
        UpdateBorderVisual();

        var textColor = isLight
            ? System.Windows.Media.Color.FromRgb(17, 24, 39)
            : System.Windows.Media.Color.FromRgb(255, 255, 255);
        var metaColor = isLight
            ? System.Windows.Media.Color.FromArgb(190, 55, 65, 81)
            : System.Windows.Media.Color.FromArgb(195, 209, 213, 219);

        LyricTextBlock.Foreground = new SolidColorBrush(textColor);
        MetaTextBlock.Foreground = new SolidColorBrush(metaColor);
        CornerGripVisual.Stroke = new SolidColorBrush(isLight
            ? System.Windows.Media.Color.FromArgb(120, 17, 24, 39)
            : System.Windows.Media.Color.FromArgb(120, 255, 255, 255));

        var lyricSize = Math.Clamp(_settings.LyricFontSize, 14, 72);
        var metaSize = Math.Clamp(_settings.MetaFontSize, 10, 32);
        LyricTextBlock.FontSize = lyricSize;
        LyricTextBlock.LineHeight = Math.Round(lyricSize * 1.3);
        MetaTextBlock.FontSize = metaSize;

        var alignment = _settings.TextAlignment switch
        {
            "Center" => TextAlignment.Center,
            "Right" => TextAlignment.Right,
            _ => TextAlignment.Left
        };
        LyricTextBlock.TextAlignment = alignment;
        MetaTextBlock.TextAlignment = alignment;

        if (_settings.TextShadow)
        {
            var shadow = new DropShadowEffect
            {
                Color = isLight ? Colors.White : Colors.Black,
                BlurRadius = 8,
                ShadowDepth = 1,
                Opacity = isLight ? 0.55 : 0.72
            };
            LyricTextBlock.Effect = shadow;
            MetaTextBlock.Effect = shadow;
        }
        else
        {
            LyricTextBlock.Effect = null;
            MetaTextBlock.Effect = null;
        }

        if (Math.Abs(Width - _settings.WindowWidth) > 1 && _settings.WindowWidth >= MinWidth)
        {
            Width = _settings.WindowWidth;
        }
        if (Math.Abs(Height - _settings.WindowHeight) > 1 && _settings.WindowHeight >= MinHeight)
        {
            Height = _settings.WindowHeight;
        }

        MenuLockItem.Header = _settings.LockPosition ? "Разблокировать позицию" : "Закрепить позицию";
        SetResizeHandlesEnabled(!_settings.LockPosition);
    }

    public void ResetPosition()
    {
        Left = 80;
        Top = 80;
        Width = 560;
        Height = 136;
        SaveBounds();
        DesktopPinning.SendToBottom(this);
    }

    public void ForceRefreshLyrics()
    {
        _lyricsService.ClearCache();
        _loadedLyricsTrackKey = string.Empty;
        _currentLyrics = null;
        _activeLineIndex = -2;
        if (_currentTrack is not null)
        {
            _ = LoadLyricsForTrackAsync(_currentTrack, _cts.Token);
        }
    }

    public string GetStatusSummary()
    {
        if (_currentTrack is null)
        {
            return "Сейчас ничего не воспроизводится.";
        }

        var lyricsStatus = _isLoadingLyrics
            ? "поиск текста..."
            : _currentLyrics is null
                ? "текст не найден"
                : $"{_currentLyrics.ProviderName} ({(_currentLyrics.IsSynced ? "синхр." : "обычный")})";

        return $"{_currentTrack.DisplayMeta} | Источник: {_currentTrack.PlaybackSource} | Текст: {lyricsStatus}";
    }

    private async Task PollPlaybackLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                TrackInfo? track = null;
                if (_settings.IsSpotifyConnected)
                {
                    track = await _spotifyService.GetCurrentlyPlayingAsync(_settings, ct);
                }

                if (track is null && _settings.UseSmtcFallback)
                {
                    track = await _smtcService.GetSpotifyTrackAsync();
                }

                await Dispatcher.InvokeAsync(() => HandleTrackUpdate(track));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Keep polling resilient on transient network errors.
            }

            var delayMs = _settings.IsSpotifyConnected ? 1300 : 900;
            try
            {
                await Task.Delay(delayMs, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void HandleTrackUpdate(TrackInfo? track)
    {
        if (track is null)
        {
            if (_currentTrack is not null)
            {
                _currentTrack = null;
                _currentLyrics = null;
                _loadedLyricsTrackKey = string.Empty;
                _activeLineIndex = -2;
                StartTypewriter("Включите трек в Spotify", 1500);
                MetaTextBlock.Text = _settings.IsSpotifyConnected ? "Spotify" : "Spotify (автоопределение)";
            }
            return;
        }

        var isNewTrack = _currentTrack is null ||
                         !string.Equals(_currentTrack.CacheKey, track.CacheKey, StringComparison.Ordinal);

        _currentTrack = track;
        MetaTextBlock.Text = track.DisplayMeta;

        if (isNewTrack)
        {
            _currentLyrics = null;
            _activeLineIndex = -2;
            _loadedLyricsTrackKey = track.CacheKey;
            StartTypewriter("...", 600);
            _ = LoadLyricsForTrackAsync(track, _cts.Token);
        }
    }

    private async Task LoadLyricsForTrackAsync(TrackInfo track, CancellationToken ct)
    {
        _isLoadingLyrics = true;
        try
        {
            var result = await _lyricsService.GetLyricsAsync(track, _settings, ct);
            await Dispatcher.InvokeAsync(() =>
            {
                if (_currentTrack is null || _currentTrack.CacheKey != track.CacheKey)
                {
                    return;
                }

                _currentLyrics = result;
                _activeLineIndex = -2;

                if (result is null || result.Lines.Count == 0)
                {
                    StartTypewriter("Текст не найден", 1500);
                }
            });
        }
        finally
        {
            _isLoadingLyrics = false;
        }
    }

    private void SyncTimer_Tick(object? sender, EventArgs e)
    {
        if (_currentTrack is null || _currentLyrics is null || _currentLyrics.Lines.Count == 0)
        {
            return;
        }

        var progressMs = _currentTrack.EstimatedProgressMs + _settings.SyncOffsetMs;
        var lines = _currentLyrics.Lines;

        var activeIndex = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].TimeMs <= progressMs + 80)
            {
                activeIndex = i;
            }
            else
            {
                break;
            }
        }

        if (activeIndex != _activeLineIndex)
        {
            _activeLineIndex = activeIndex;

            if (activeIndex < 0)
            {
                StartStatusTypewriter("...");
                return;
            }

            var text = lines[activeIndex].Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                text = "...";
            }

            var lineStartMs = lines[activeIndex].TimeMs;
            int availableMs;
            if (activeIndex + 1 < lines.Count)
            {
                availableMs = Math.Max(250, lines[activeIndex + 1].TimeMs - lineStartMs);
            }
            else if (_currentTrack.DurationMs > lineStartMs)
            {
                availableMs = Math.Clamp(_currentTrack.DurationMs - lineStartMs, 800, 4500);
            }
            else
            {
                availableMs = 2600;
            }

            StartSyncedLineTypewriter(text, lineStartMs, availableMs);
        }

        // Continuously pace the active lyric line directly against track progress.
        if (!_isStatusMessageMode && _activeLineIndex >= 0 && !string.IsNullOrEmpty(_targetLineText))
        {
            UpdateSyncedTypewriterFrame(progressMs);
        }
    }

    private void StartStatusTypewriter(string line)
    {
        _isStatusMessageMode = true;
        _targetLineText = line;
        _typedLength = 0;
        _manualTypeStartedAt = DateTimeOffset.UtcNow;
        _activeLineTypeDurationMs = Math.Max(180, line.Length * Math.Clamp(_settings.TypingMsPerChar, 12, 80));

        if (string.IsNullOrEmpty(line))
        {
            _typewriterTimer.Stop();
            LyricTextBlock.Text = string.Empty;
            return;
        }

        LyricTextBlock.Text = _settings.ShowCursor ? "|" : string.Empty;
        _typewriterTimer.Start();
    }

    private void StartTypewriter(string line, int availableMs) => StartStatusTypewriter(line);

    private void StartSyncedLineTypewriter(string line, int lineStartMs, int availableMs)
    {
        _isStatusMessageMode = false;
        _typewriterTimer.Stop();

        _targetLineText = line;
        _typedLength = 0;
        _activeLineStartMs = lineStartMs;
        _manualTypeStartedAt = DateTimeOffset.UtcNow;

        if (_settings.AutoTypingSpeed)
        {
            // Fit typing smoothly into the line's real musical window so fast verses never lag behind
            // and long pauses still finish reading at a natural pace.
            var naturalMs = Math.Clamp(line.Length * 62.0, 420.0, 4200.0);
            var windowCapMs = Math.Max(180.0, availableMs * 0.78);
            _activeLineTypeDurationMs = Math.Min(naturalMs, windowCapMs);
        }
        else
        {
            var baseMs = Math.Clamp(_settings.TypingMsPerChar, 10, 90);
            var manualMs = line.Length * (double)baseMs;
            var hardCapMs = Math.Max(180.0, availableMs * 0.90);
            _activeLineTypeDurationMs = Math.Min(manualMs, hardCapMs);
        }

        LyricTextBlock.Text = _settings.ShowCursor ? "|" : string.Empty;
    }

    private void UpdateSyncedTypewriterFrame(int progressMs)
    {
        double elapsedMs = _settings.AutoTypingSpeed
            ? Math.Max(0, progressMs - _activeLineStartMs)
            : Math.Max(0, (DateTimeOffset.UtcNow - _manualTypeStartedAt).TotalMilliseconds);

        var ratio = _activeLineTypeDurationMs <= 1
            ? 1.0
            : Math.Clamp(elapsedMs / _activeLineTypeDurationMs, 0.0, 1.0);

        var targetChars = (int)Math.Ceiling(ratio * _targetLineText.Length);
        if (targetChars == _typedLength)
        {
            return;
        }

        _typedLength = targetChars;
        RenderTypedSlice();
    }

    private void TypewriterTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isStatusMessageMode)
        {
            _typewriterTimer.Stop();
            return;
        }

        var elapsedMs = (DateTimeOffset.UtcNow - _manualTypeStartedAt).TotalMilliseconds;
        var ratio = Math.Clamp(elapsedMs / Math.Max(1.0, _activeLineTypeDurationMs), 0.0, 1.0);
        var targetChars = (int)Math.Ceiling(ratio * _targetLineText.Length);

        if (targetChars != _typedLength)
        {
            _typedLength = targetChars;
            RenderTypedSlice();
        }

        if (_typedLength >= _targetLineText.Length)
        {
            _typewriterTimer.Stop();
        }
    }

    private void RenderTypedSlice()
    {
        if (_typedLength >= _targetLineText.Length)
        {
            LyricTextBlock.Text = _targetLineText;
            return;
        }

        var slice = _targetLineText[.._typedLength];
        LyricTextBlock.Text = _settings.ShowCursor ? slice + "|" : slice;
    }

    private void SetResizeHandlesEnabled(bool enabled)
    {
        var vis = enabled ? Visibility.Visible : Visibility.Collapsed;
        ResizeTop.Visibility = vis;
        ResizeBottom.Visibility = vis;
        ResizeLeft.Visibility = vis;
        ResizeRight.Visibility = vis;
        ResizeTopLeft.Visibility = vis;
        ResizeTopRight.Visibility = vis;
        ResizeBottomLeft.Visibility = vis;
        ResizeBottomRight.Visibility = vis;
        CornerGripVisual.Visibility = enabled && _isHovered ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateBorderVisual()
    {
        var isLight = string.Equals(_settings.Theme, "Light", StringComparison.OrdinalIgnoreCase);

        if (_isHovered && !_settings.LockPosition)
        {
            CardBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 59, 130, 246));
            return;
        }

        if (_settings.BackgroundOpacity <= 0.02)
        {
            CardBorder.BorderBrush = System.Windows.Media.Brushes.Transparent;
        }
        else
        {
            CardBorder.BorderBrush = new SolidColorBrush(isLight
                ? System.Windows.Media.Color.FromArgb(65, 17, 24, 39)
                : System.Windows.Media.Color.FromArgb(45, 255, 255, 255));
        }
    }

    private void SaveBounds()
    {
        _settings.WindowLeft = Math.Round(Left);
        _settings.WindowTop = Math.Round(Top);
        _settings.WindowWidth = Math.Round(Width);
        _settings.WindowHeight = Math.Round(Height);
        _settingsService.Save(_settings);
    }

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isHovered = true;
        UpdateBorderVisual();
        if (!_settings.LockPosition)
        {
            CornerGripVisual.Visibility = Visibility.Visible;
        }
    }

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isHovered = false;
        UpdateBorderVisual();
        CornerGripVisual.Visibility = Visibility.Collapsed;
    }

    private void CardBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.LockPosition)
        {
            return;
        }

        _isDragging = true;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _dragStartLeft = Left;
        _dragStartTop = Top;
        CardBorder.CaptureMouse();
        e.Handled = true;
    }

    private void CardBorder_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _isDragging = false;
            CardBorder.ReleaseMouseCapture();
            SaveBounds();
            return;
        }

        var currentScreen = PointToScreen(e.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        var dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        var dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        Left = _dragStartLeft + (currentScreen.X - _dragStartScreen.X) / dpiX;
        Top = _dragStartTop + (currentScreen.Y - _dragStartScreen.Y) / dpiY;
    }

    private void CardBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        CardBorder.ReleaseMouseCapture();
        SaveBounds();
        e.Handled = true;
    }

    private void ResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        Width = Math.Max(MinWidth, Width + e.HorizontalChange);
        SaveBounds();
    }

    private void ResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        Height = Math.Max(MinHeight, Height + e.VerticalChange);
        SaveBounds();
    }

    private void ResizeLeft_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var newWidth = Math.Max(MinWidth, Width - e.HorizontalChange);
        var delta = Width - newWidth;
        Left += delta;
        Width = newWidth;
        SaveBounds();
    }

    private void ResizeTop_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var newHeight = Math.Max(MinHeight, Height - e.VerticalChange);
        var delta = Height - newHeight;
        Top += delta;
        Height = newHeight;
        SaveBounds();
    }

    private void ResizeTopLeft_DragDelta(object sender, DragDeltaEventArgs e)
    {
        ResizeTop_DragDelta(sender, e);
        ResizeLeft_DragDelta(sender, e);
    }

    private void ResizeTopRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        ResizeTop_DragDelta(sender, e);
        ResizeRight_DragDelta(sender, e);
    }

    private void ResizeBottomLeft_DragDelta(object sender, DragDeltaEventArgs e)
    {
        ResizeBottom_DragDelta(sender, e);
        ResizeLeft_DragDelta(sender, e);
    }

    private void ResizeBottomRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        ResizeBottom_DragDelta(sender, e);
        ResizeRight_DragDelta(sender, e);
    }

    private void MenuSettings_Click(object sender, RoutedEventArgs e) => _openSettings();

    private void MenuToggleLock_Click(object sender, RoutedEventArgs e)
    {
        _settings.LockPosition = !_settings.LockPosition;
        _settingsService.Save(_settings);
        ApplySettings();
    }

    private void MenuRefresh_Click(object sender, RoutedEventArgs e) => ForceRefreshLyrics();

    private void MenuExit_Click(object sender, RoutedEventArgs e) => _exitApp();
}
