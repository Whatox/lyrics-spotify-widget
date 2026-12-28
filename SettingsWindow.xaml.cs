using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Navigation;
using LyricsDesktopWidget.Models;
using LyricsDesktopWidget.Services;

namespace LyricsDesktopWidget;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly SettingsService _settingsService;
    private readonly SpotifyService _spotifyService;
    private readonly Action _onSettingsApplied;
    private readonly Action _onRefreshLyrics;
    private readonly Func<string> _getStatusSummary;

    private bool _isInitializing = true;
    private CancellationTokenSource? _authCts;

    public SettingsWindow(
        AppSettings settings,
        SettingsService settingsService,
        SpotifyService spotifyService,
        Action onSettingsApplied,
        Action onRefreshLyrics,
        Func<string> getStatusSummary)
    {
        InitializeComponent();

        _settings = settings;
        _settingsService = settingsService;
        _spotifyService = spotifyService;
        _onSettingsApplied = onSettingsApplied;
        _onRefreshLyrics = onRefreshLyrics;
        _getStatusSummary = getStatusSummary;

        LoadFields();
        _isInitializing = false;

        SourceInitialized += (_, _) => ThemeService.ApplyWindowTitleBarTheme(this, _settings.AppTheme);
        Closed += (_, _) => _authCts?.Cancel();
    }

    private void LoadFields()
    {
        StatusSummaryText.Text = _getStatusSummary();
        ClientIdBox.Text = _settings.SpotifyClientId;
        RedirectUriBox.Text = _settings.SpotifyRedirectUri;
        SpDcBox.Text = _settings.SpotifySpDcCookie;
        SmtcFallbackCheck.IsChecked = _settings.UseSmtcFallback;

        OpacitySlider.Value = Math.Round(_settings.BackgroundOpacity * 100);
        RadiusSlider.Value = _settings.CornerRadius;
        LyricSizeSlider.Value = _settings.LyricFontSize;
        MetaSizeSlider.Value = _settings.MetaFontSize;
        AutoTypingSpeedCheck.IsChecked = _settings.AutoTypingSpeed;
        TypingSpeedSlider.Value = _settings.TypingMsPerChar;
        SyncOffsetSlider.Value = Math.Clamp(_settings.SyncOffsetMs, -2500, 2500);

        WidthBox.Text = Math.Round(_settings.WindowWidth).ToString();
        HeightBox.Text = Math.Round(_settings.WindowHeight).ToString();

        ShadowCheck.IsChecked = _settings.TextShadow;
        ShowCursorCheck.IsChecked = _settings.ShowCursor;
        LockPositionCheck.IsChecked = _settings.LockPosition;
        StartupCheck.IsChecked = StartupService.IsEnabled();

        SelectComboByTag(AlignmentCombo, _settings.TextAlignment);
        SelectComboByTag(AppThemeCombo, _settings.AppTheme);

        UpdateLabels();
        UpdateSpotifyStatusUi();
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }

        if (combo.Items.Count > 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    private void UpdateLabels()
    {
        OpacityValueText.Text = $"{(int)OpacitySlider.Value}%";
        RadiusValueText.Text = $"{(int)RadiusSlider.Value} px";
        LyricSizeValueText.Text = $"{(int)LyricSizeSlider.Value} px";
        MetaSizeValueText.Text = $"{(int)MetaSizeSlider.Value} px";
        TypingSpeedValueText.Text = $"{(int)TypingSpeedSlider.Value} мс/буква";

        var offset = (int)SyncOffsetSlider.Value;
        SyncOffsetValueText.Text = offset > 0 ? $"+{offset} мс" : $"{offset} мс";

        var autoTyping = AutoTypingSpeedCheck.IsChecked == true;
        TypingSpeedSlider.IsEnabled = !autoTyping;
        ManualTypingPanel.Opacity = autoTyping ? 0.5 : 1.0;
    }

    private void UpdateSpotifyStatusUi()
    {
        if (_settings.IsSpotifyConnected)
        {
            SpotifyStatusText.Text = "Подключен через Spotify API";
            SpotifyStatusText.Foreground = (System.Windows.Media.Brush)FindResource("CleanSuccessBrush");
            ConnectSpotifyButton.Content = "Переподключить";
            DisconnectSpotifyButton.Visibility = Visibility.Visible;
        }
        else
        {
            SpotifyStatusText.Text = "Не подключен (работает автоопределение через Windows)";
            SpotifyStatusText.Foreground = (System.Windows.Media.Brush)FindResource("CleanTextMutedBrush");
            ConnectSpotifyButton.Content = "Подключить";
            DisconnectSpotifyButton.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyAndSaveFromUi()
    {
        if (_isInitializing)
        {
            return;
        }

        _settings.SpotifyClientId = ClientIdBox.Text.Trim();
        _settings.SpotifyRedirectUri = RedirectUriBox.Text.Trim();
        _settings.SpotifySpDcCookie = SpDcBox.Text.Trim();
        _settings.UseSmtcFallback = SmtcFallbackCheck.IsChecked == true;

        _settings.BackgroundOpacity = OpacitySlider.Value / 100.0;
        _settings.CornerRadius = RadiusSlider.Value;
        _settings.LyricFontSize = LyricSizeSlider.Value;
        _settings.MetaFontSize = MetaSizeSlider.Value;
        _settings.AutoTypingSpeed = AutoTypingSpeedCheck.IsChecked == true;
        _settings.TypingMsPerChar = (int)TypingSpeedSlider.Value;
        _settings.SyncOffsetMs = (int)SyncOffsetSlider.Value;
        UpdateLabels();

        if (double.TryParse(WidthBox.Text, out var w) && w >= 220)
        {
            _settings.WindowWidth = Math.Clamp(w, 220, 2400);
        }
        if (double.TryParse(HeightBox.Text, out var h) && h >= 80)
        {
            _settings.WindowHeight = Math.Clamp(h, 80, 1200);
        }

        _settings.TextAlignment = (AlignmentCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Left";
        _settings.TextShadow = ShadowCheck.IsChecked == true;
        _settings.ShowCursor = ShowCursorCheck.IsChecked == true;
        _settings.LockPosition = LockPositionCheck.IsChecked == true;

        _settingsService.Save(_settings);
        _onSettingsApplied();
    }

    private void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing)
        {
            return;
        }

        UpdateLabels();
        ApplyAndSaveFromUi();
    }

    private void ComboChanged(object sender, SelectionChangedEventArgs e) => ApplyAndSaveFromUi();

    private void AppThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        _settings.AppTheme = (AppThemeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "System";
        _settingsService.Save(_settings);
        ThemeService.ApplyAppTheme(_settings.AppTheme);
        ThemeService.ApplyWindowTitleBarTheme(this, _settings.AppTheme);
        _onSettingsApplied();
        UpdateSpotifyStatusUi();
    }

    private void AnySettingChanged(object sender, RoutedEventArgs e) => ApplyAndSaveFromUi();

    private void SizeBox_LostFocus(object sender, RoutedEventArgs e) => ApplyAndSaveFromUi();

    private void StartupCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        var enabled = StartupCheck.IsChecked == true;
        _settings.StartWithWindows = enabled;
        StartupService.SetEnabled(enabled);
        _settingsService.Save(_settings);
    }

    private async void ConnectSpotifyButton_Click(object sender, RoutedEventArgs e)
    {
        ApplyAndSaveFromUi();
        ConnectSpotifyButton.IsEnabled = false;
        SpotifyStatusText.Text = "Откройте браузер и подтвердите вход в Spotify...";
        SpotifyStatusText.Foreground = (System.Windows.Media.Brush)FindResource("CleanPrimaryBrush");

        _authCts?.Cancel();
        _authCts = new CancellationTokenSource();

        var (success, message) = await _spotifyService.AuthorizeAsync(_settings, _authCts.Token);
        ConnectSpotifyButton.IsEnabled = true;

        if (success)
        {
            UpdateSpotifyStatusUi();
            _onRefreshLyrics();
        }
        else
        {
            SpotifyStatusText.Text = message;
            SpotifyStatusText.Foreground = (System.Windows.Media.Brush)FindResource("CleanDangerBrush");
        }
    }

    private void DisconnectSpotifyButton_Click(object sender, RoutedEventArgs e)
    {
        _spotifyService.Disconnect(_settings);
        UpdateSpotifyStatusUi();
    }

    private void CopyRedirectButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(RedirectUriBox.Text.Trim());
        }
        catch
        {
            // Ignore clipboard lock errors.
        }
    }

    private void ResetOffsetButton_Click(object sender, RoutedEventArgs e)
    {
        SyncOffsetSlider.Value = 0;
        UpdateLabels();
        ApplyAndSaveFromUi();
    }

    private void RefreshLyricsButton_Click(object sender, RoutedEventArgs e)
    {
        ApplyAndSaveFromUi();
        _onRefreshLyrics();
        StatusSummaryText.Text = _getStatusSummary();
    }

    private void SaveCloseButton_Click(object sender, RoutedEventArgs e)
    {
        ApplyAndSaveFromUi();
        Close();
    }

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch errors.
        }
        e.Handled = true;
    }
}
