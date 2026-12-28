using System.Text.Json.Serialization;

namespace LyricsDesktopWidget.Models;

public sealed class AppSettings
{
    public string SpotifyClientId { get; set; } = "fa531b85c10b44d6a9dace5259c2f743";
    public string SpotifyRedirectUri { get; set; } = "http://127.0.0.1:8888/callback";
    public string SpotifyAccessToken { get; set; } = string.Empty;
    public string SpotifyRefreshToken { get; set; } = string.Empty;
    public DateTimeOffset SpotifyTokenExpiresAt { get; set; } = DateTimeOffset.MinValue;
    public string SpotifySpDcCookie { get; set; } = string.Empty;

    public double WindowLeft { get; set; } = 80;
    public double WindowTop { get; set; } = 80;
    public double WindowWidth { get; set; } = 560;
    public double WindowHeight { get; set; } = 136;

    /// <summary>0.0 = fully transparent background, 0.95 = nearly opaque card.</summary>
    public double BackgroundOpacity { get; set; } = 0.42;
    public double CornerRadius { get; set; } = 14;
    public string TextAlignment { get; set; } = "Left"; // "Left", "Center", "Right"
    public bool TextShadow { get; set; } = true;

    public double LyricFontSize { get; set; } = 26;
    public double MetaFontSize { get; set; } = 13;
    public bool AutoTypingSpeed { get; set; } = true;
    public int TypingMsPerChar { get; set; } = 32;
    public int SyncOffsetMs { get; set; } = 0;
    public bool ShowCursor { get; set; } = false;

    public bool LockPosition { get; set; } = false;
    public bool StartWithWindows { get; set; } = false;
    public bool UseSmtcFallback { get; set; } = true;
    public string AppTheme { get; set; } = "System"; // "System", "Dark", "Light"

    [JsonIgnore]
    public bool IsSpotifyConnected => !string.IsNullOrWhiteSpace(SpotifyRefreshToken);
}
