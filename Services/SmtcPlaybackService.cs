using LyricsDesktopWidget.Models;
using Windows.Media.Control;

namespace LyricsDesktopWidget.Services;

public sealed class SmtcPlaybackService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;

    public async Task<TrackInfo?> GetSpotifyTrackAsync()
    {
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_manager is null)
            {
                return null;
            }

            var sessions = _manager.GetSessions();
            GlobalSystemMediaTransportControlsSession? session = null;

            foreach (var candidate in sessions)
            {
                if (candidate.SourceAppUserModelId.Contains("spotify", StringComparison.OrdinalIgnoreCase))
                {
                    session = candidate;
                    break;
                }
            }

            if (session is null)
            {
                return null;
            }

            var props = await session.TryGetMediaPropertiesAsync();
            if (props is null || string.IsNullOrWhiteSpace(props.Title))
            {
                return null;
            }

            var playbackInfo = session.GetPlaybackInfo();
            var isPlaying = playbackInfo?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var timeline = session.GetTimelineProperties();
            var durationMs = timeline is not null ? (int)Math.Max(0, timeline.EndTime.TotalMilliseconds) : 0;
            var positionMs = timeline is not null ? (int)Math.Max(0, timeline.Position.TotalMilliseconds) : 0;

            var capturedAt = DateTimeOffset.UtcNow;
            if (timeline is not null && timeline.LastUpdatedTime != default && isPlaying)
            {
                var driftMs = (capturedAt - timeline.LastUpdatedTime.ToUniversalTime()).TotalMilliseconds;
                if (driftMs > 0 && driftMs < 600_000)
                {
                    positionMs += (int)driftMs;
                }
            }

            if (durationMs > 0)
            {
                positionMs = Math.Clamp(positionMs, 0, durationMs);
            }

            return new TrackInfo(
                TrackId: string.Empty,
                Title: props.Title.Trim(),
                Artist: props.Artist?.Trim() ?? string.Empty,
                Album: props.AlbumTitle?.Trim() ?? string.Empty,
                DurationMs: durationMs,
                ProgressMs: positionMs,
                IsPlaying: isPlaying,
                PlaybackSource: "Windows SMTC",
                CapturedAtUtc: capturedAt);
        }
        catch
        {
            return null;
        }
    }
}
