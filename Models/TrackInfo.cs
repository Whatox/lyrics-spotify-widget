namespace LyricsDesktopWidget.Models;

public sealed record TrackInfo(
    string TrackId,
    string Title,
    string Artist,
    string Album,
    int DurationMs,
    int ProgressMs,
    bool IsPlaying,
    string PlaybackSource,
    DateTimeOffset CapturedAtUtc)
{
    public string CacheKey => $"{Artist.Trim().ToLowerInvariant()}||{Title.Trim().ToLowerInvariant()}";

    public string DisplayMeta => string.IsNullOrWhiteSpace(Artist)
        ? Title
        : $"{Artist} - {Title}";

    public int EstimatedProgressMs
    {
        get
        {
            if (!IsPlaying)
            {
                return Math.Clamp(ProgressMs, 0, Math.Max(DurationMs, ProgressMs));
            }

            var elapsed = (int)(DateTimeOffset.UtcNow - CapturedAtUtc).TotalMilliseconds;
            var total = ProgressMs + Math.Max(0, elapsed);
            return DurationMs > 0 ? Math.Clamp(total, 0, DurationMs) : total;
        }
    }
}
