using System.Collections.Concurrent;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using LyricsDesktopWidget.Models;

namespace LyricsDesktopWidget.Services;

public sealed partial class LyricsService
{
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, LyricsResult> _cache = new();

    private string _spotifyWebToken = string.Empty;
    private DateTimeOffset _spotifyWebTokenExpiry = DateTimeOffset.MinValue;

    [GeneratedRegex(@"\s*[\(\[](?:feat\.?|ft\.?|with|prod\.?|remaster|deluxe|explicit|version|radio edit)[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex NoiseBracketsRegex();

    [GeneratedRegex(@"\s+-\s+(?:Remaster|Single|Radio Edit|Live|Deluxe|Explicit).*$", RegexOptions.IgnoreCase)]
    private static partial Regex NoiseSuffixRegex();

    public LyricsService(HttpClient http)
    {
        _http = http;
    }

    public void ClearCache() => _cache.Clear();

    public async Task<LyricsResult?> GetLyricsAsync(TrackInfo track, AppSettings settings, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(track.Title))
        {
            return null;
        }

        if (_cache.TryGetValue(track.CacheKey, out var cached))
        {
            return cached;
        }

        var primaryArtist = GetPrimaryArtist(track.Artist);
        var cleanTitle = CleanTrackTitle(track.Title);

        if (!string.IsNullOrWhiteSpace(track.TrackId) && !string.IsNullOrWhiteSpace(settings.SpotifySpDcCookie))
        {
            var spResult = await RunWithTimeoutAsync(
                token => TrySpotifyDirectAsync(track.TrackId, settings.SpotifySpDcCookie.Trim(), token),
                4000,
                ct);
            if (spResult is not null && spResult.Lines.Count > 0)
            {
                _cache[track.CacheKey] = spResult;
                return spResult;
            }
        }

        LyricsResult? plainFallback = null;

        var lrclib = await RunWithTimeoutAsync(
            token => TryLrclibAsync(primaryArtist, cleanTitle, track.DurationMs, token),
            4500,
            ct);
        if (lrclib is not null && lrclib.Lines.Count > 0)
        {
            if (lrclib.IsSynced)
            {
                _cache[track.CacheKey] = lrclib;
                return lrclib;
            }
            plainFallback ??= lrclib;
        }

        var netease = await RunWithTimeoutAsync(
            token => TryNetEaseAsync(primaryArtist, cleanTitle, track.DurationMs, token),
            3500,
            ct);
        if (netease is not null && netease.Lines.Count > 0)
        {
            if (netease.IsSynced)
            {
                _cache[track.CacheKey] = netease;
                return netease;
            }
            plainFallback ??= netease;
        }

        if (plainFallback is null)
        {
            plainFallback = await RunWithTimeoutAsync(
                token => TryLyricsOvhAsync(primaryArtist, cleanTitle, track.DurationMs, token),
                3500,
                ct);
        }

        var customHost = await RunWithTimeoutAsync(
            token => TryCustomHostAsync(primaryArtist, cleanTitle, track.DurationMs, token),
            4000,
            ct);
        if (customHost is not null && customHost.Lines.Count > 0)
        {
            if (customHost.IsSynced || plainFallback is null)
            {
                _cache[track.CacheKey] = customHost;
                return customHost;
            }
        }

        if (plainFallback is not null && plainFallback.Lines.Count > 0)
        {
            _cache[track.CacheKey] = plainFallback;
        }

        return plainFallback;
    }

    private static async Task<LyricsResult?> RunWithTimeoutAsync(
        Func<CancellationToken, Task<LyricsResult?>> action,
        int timeoutMs,
        CancellationToken outerCt)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outerCt);
        cts.CancelAfter(timeoutMs);
        try
        {
            return await action(cts.Token);
        }
        catch (OperationCanceledException) when (!outerCt.IsCancellationRequested)
        {
            return null;
        }
        catch
        {
            return null;
        }
    }

    private async Task<LyricsResult?> TrySpotifyDirectAsync(string trackId, string spDcCookie, CancellationToken ct)
    {
        var token = await GetSpotifyWebTokenAsync(spDcCookie, ct);
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        using var req = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://spclient.wg.spotify.com/color-lyrics/v2/track/{Uri.EscapeDataString(trackId)}?format=json&market=from_token");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.TryAddWithoutValidation("app-platform", "WebPlayer");
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");

        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await res.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("lyrics", out var lyricsEl) ||
            !lyricsEl.TryGetProperty("lines", out var linesEl) ||
            linesEl.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var syncType = lyricsEl.TryGetProperty("syncType", out var syncEl) ? syncEl.GetString() : string.Empty;
        var isSynced = string.Equals(syncType, "LINE_SYNCED", StringComparison.OrdinalIgnoreCase);

        var lines = new List<LyricLine>();
        foreach (var item in linesEl.EnumerateArray())
        {
            var words = item.TryGetProperty("words", out var wEl)
                ? LrcParser.NormalizeDashes(wEl.GetString()?.Trim() ?? string.Empty)
                : string.Empty;
            var startStr = item.TryGetProperty("startTimeMs", out var sEl) ? sEl.GetString() : "0";
            _ = int.TryParse(startStr, out var startMs);
            lines.Add(new LyricLine(startMs, words));
        }

        return lines.Count > 0 ? new LyricsResult(lines, isSynced, "Spotify") : null;
    }

    private async Task<string?> GetSpotifyWebTokenAsync(string spDcCookie, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_spotifyWebToken) &&
            _spotifyWebTokenExpiry > DateTimeOffset.UtcNow.AddMinutes(2))
        {
            return _spotifyWebToken;
        }

        using var req = new HttpRequestMessage(
            HttpMethod.Get,
            "https://open.spotify.com/get_access_token?reason=transport&productType=web_player");
        req.Headers.TryAddWithoutValidation("Cookie", $"sp_dc={spDcCookie}");
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");

        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await res.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("accessToken", out var tokEl))
        {
            return null;
        }

        _spotifyWebToken = tokEl.GetString() ?? string.Empty;
        if (doc.RootElement.TryGetProperty("accessTokenExpirationTimestampMs", out var expEl) &&
            expEl.ValueKind == JsonValueKind.Number)
        {
            _spotifyWebTokenExpiry = DateTimeOffset.FromUnixTimeMilliseconds(expEl.GetInt64());
        }
        else
        {
            _spotifyWebTokenExpiry = DateTimeOffset.UtcNow.AddMinutes(30);
        }

        return _spotifyWebToken;
    }

    private async Task<LyricsResult?> TryLrclibAsync(
        string artist,
        string title,
        int durationMs,
        CancellationToken ct)
    {
        var durationSec = durationMs > 0 ? durationMs / 1000 : 0;

        if (!string.IsNullOrWhiteSpace(artist))
        {
            var exactUrl =
                $"https://lrclib.net/api/get?artist_name={Uri.EscapeDataString(artist)}&track_name={Uri.EscapeDataString(title)}";
            if (durationSec > 0)
            {
                exactUrl += $"&duration={durationSec}";
            }

            using var exactRes = await SendWithUaAsync(exactUrl, ct);
            if (exactRes.IsSuccessStatusCode)
            {
                var body = await exactRes.Content.ReadAsStringAsync(ct);
                var parsed = ParseLrclibItem(body, durationMs);
                if (parsed is not null && parsed.IsSynced)
                {
                    return parsed;
                }
            }
        }

        var query = string.IsNullOrWhiteSpace(artist) ? title : $"{artist} {title}";
        var searchUrl = $"https://lrclib.net/api/search?q={Uri.EscapeDataString(query)}";
        using var searchRes = await SendWithUaAsync(searchUrl, ct);
        if (!searchRes.IsSuccessStatusCode)
        {
            return null;
        }

        var searchJson = await searchRes.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(searchJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        JsonElement? bestSynced = null;
        double bestSyncedPenalty = double.MaxValue;
        JsonElement? bestPlain = null;
        double bestPlainPenalty = double.MaxValue;

        var normArtist = NormalizeForMatch(artist);
        var normTitle = NormalizeForMatch(title);

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var syncedStr = item.TryGetProperty("syncedLyrics", out var sEl) ? sEl.GetString() : null;
            var plainStr = item.TryGetProperty("plainLyrics", out var pEl) ? pEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(syncedStr) && string.IsNullOrWhiteSpace(plainStr))
            {
                continue;
            }

            var itemArtist = NormalizeForMatch(item.TryGetProperty("artistName", out var aEl) ? aEl.GetString() : null);
            var itemTrack = NormalizeForMatch(item.TryGetProperty("trackName", out var tEl) ? tEl.GetString() : null);
            var itemDur = item.TryGetProperty("duration", out var dEl) && dEl.ValueKind == JsonValueKind.Number
                ? dEl.GetDouble()
                : 0;

            var durDiff = durationSec > 0 && itemDur > 0 ? Math.Abs(itemDur - durationSec) : 0;
            if (durationSec > 0 && durDiff > 25)
            {
                continue;
            }

            double penalty = durDiff;
            if (!string.IsNullOrEmpty(normArtist) &&
                !itemArtist.Contains(normArtist, StringComparison.Ordinal) &&
                !normArtist.Contains(itemArtist, StringComparison.Ordinal))
            {
                penalty += 40;
            }

            if (!string.IsNullOrEmpty(normTitle) &&
                !itemTrack.Contains(normTitle, StringComparison.Ordinal) &&
                !normTitle.Contains(itemTrack, StringComparison.Ordinal))
            {
                penalty += 50;
            }

            if (penalty >= 80)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(syncedStr))
            {
                if (penalty < bestSyncedPenalty)
                {
                    bestSyncedPenalty = penalty;
                    bestSynced = item;
                }
            }
            else if (!string.IsNullOrWhiteSpace(plainStr))
            {
                if (penalty < bestPlainPenalty)
                {
                    bestPlainPenalty = penalty;
                    bestPlain = item;
                }
            }
        }

        if (bestSynced is not null)
        {
            return ParseLrclibElement(bestSynced.Value, durationMs);
        }

        if (bestPlain is not null)
        {
            return ParseLrclibElement(bestPlain.Value, durationMs);
        }

        return null;
    }

    private static LyricsResult? ParseLrclibItem(string json, int durationMs)
    {
        using var doc = JsonDocument.Parse(json);
        return ParseLrclibElement(doc.RootElement, durationMs);
    }

    private static LyricsResult? ParseLrclibElement(JsonElement el, int durationMs)
    {
        if (el.TryGetProperty("syncedLyrics", out var syncedEl))
        {
            var synced = syncedEl.GetString();
            if (!string.IsNullOrWhiteSpace(synced))
            {
                var lines = LrcParser.ParseLrc(synced);
                if (lines.Count > 0)
                {
                    return new LyricsResult(lines, true, "LRCLIB");
                }
            }
        }

        if (el.TryGetProperty("plainLyrics", out var plainEl))
        {
            var plain = plainEl.GetString();
            if (!string.IsNullOrWhiteSpace(plain))
            {
                var lines = LrcParser.BuildTimedFromPlain(plain, durationMs);
                if (lines.Count > 0)
                {
                    return new LyricsResult(lines, false, "LRCLIB");
                }
            }
        }

        return null;
    }

    private async Task<LyricsResult?> TryNetEaseAsync(string artist, string title, int durationMs, CancellationToken ct)
    {
        var query = string.IsNullOrWhiteSpace(artist) ? title : $"{artist} {title}";
        var searchUrl = $"https://music.163.com/api/search/get/web?s={Uri.EscapeDataString(query)}&type=1&limit=5";
        using var searchRes = await SendWithUaAsync(searchUrl, ct);
        if (!searchRes.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await searchRes.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("result", out var resEl) ||
            !resEl.TryGetProperty("songs", out var songsEl) ||
            songsEl.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var normArtist = NormalizeForMatch(artist);
        var normTitle = NormalizeForMatch(title);

        long bestSongId = 0;
        foreach (var song in songsEl.EnumerateArray())
        {
            if (!song.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            if (durationMs > 0 && song.TryGetProperty("duration", out var dEl) && dEl.ValueKind == JsonValueKind.Number)
            {
                if (Math.Abs(dEl.GetInt32() - durationMs) > 20_000)
                {
                    continue;
                }
            }

            var songTitle = NormalizeForMatch(song.TryGetProperty("name", out var nEl) ? nEl.GetString() : null);
            if (!string.IsNullOrEmpty(normTitle) &&
                !songTitle.Contains(normTitle, StringComparison.Ordinal) &&
                !normTitle.Contains(songTitle, StringComparison.Ordinal))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(normArtist) &&
                song.TryGetProperty("artists", out var artistsEl) &&
                artistsEl.ValueKind == JsonValueKind.Array)
            {
                var artistMatched = false;
                foreach (var a in artistsEl.EnumerateArray())
                {
                    var aName = NormalizeForMatch(a.TryGetProperty("name", out var anEl) ? anEl.GetString() : null);
                    if (!string.IsNullOrEmpty(aName) &&
                        (aName.Contains(normArtist, StringComparison.Ordinal) ||
                         normArtist.Contains(aName, StringComparison.Ordinal)))
                    {
                        artistMatched = true;
                        break;
                    }
                }

                if (!artistMatched)
                {
                    continue;
                }
            }

            bestSongId = idEl.GetInt64();
            break;
        }

        if (bestSongId == 0)
        {
            return null;
        }

        var lyricUrl = $"https://music.163.com/api/song/lyric?id={bestSongId}&lv=1&tv=-1";
        using var lyricRes = await SendWithUaAsync(lyricUrl, ct);
        if (!lyricRes.IsSuccessStatusCode)
        {
            return null;
        }

        var lyricJson = await lyricRes.Content.ReadAsStringAsync(ct);
        using var lyricDoc = JsonDocument.Parse(lyricJson);
        if (!lyricDoc.RootElement.TryGetProperty("lrc", out var lrcEl) ||
            !lrcEl.TryGetProperty("lyric", out var textEl))
        {
            return null;
        }

        var lrcText = textEl.GetString();
        if (string.IsNullOrWhiteSpace(lrcText))
        {
            return null;
        }

        var lines = LrcParser.ParseLrc(lrcText);
        if (lines.Count > 0)
        {
            return new LyricsResult(lines, true, "NetEase");
        }

        var plainLines = LrcParser.BuildTimedFromPlain(lrcText, durationMs);
        return plainLines.Count > 0 ? new LyricsResult(plainLines, false, "NetEase") : null;
    }

    private async Task<LyricsResult?> TryLyricsOvhAsync(string artist, string title, int durationMs, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var url = $"https://api.lyrics.ovh/v1/{Uri.EscapeDataString(artist)}/{Uri.EscapeDataString(title)}";
        using var res = await SendWithUaAsync(url, ct);
        if (!res.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await res.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("lyrics", out var lyricsEl))
        {
            return null;
        }

        var plain = lyricsEl.GetString();
        if (string.IsNullOrWhiteSpace(plain))
        {
            return null;
        }

        var lines = LrcParser.BuildTimedFromPlain(plain, durationMs);
        return lines.Count > 0 ? new LyricsResult(lines, false, "Lyrics.ovh") : null;
    }

    private async Task<LyricsResult?> TryCustomHostAsync(string artist, string title, int durationMs, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var encodedTitle = Uri.EscapeDataString(title);
        var query = string.IsNullOrWhiteSpace(artist) ? string.Empty : $"?artist={Uri.EscapeDataString(artist)}";
        var endpoints = new[]
        {
            $"https://lsw.legitplayer.club/api/text/{encodedTitle}{query}",
            $"http://lsw.legitplayer.club:2772/api/text/{encodedTitle}{query}"
        };

        foreach (var url in endpoints)
        {
            try
            {
                using var res = await SendWithUaAsync(url, ct);
                if (!res.IsSuccessStatusCode)
                {
                    if ((int)res.StatusCode == 404)
                    {
                        return null;
                    }
                    continue;
                }

                var json = await res.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("lrc", out var lrcEl))
                {
                    return null;
                }

                var lrc = lrcEl.GetString();
                if (string.IsNullOrWhiteSpace(lrc))
                {
                    return null;
                }

                var syncedLines = LrcParser.ParseLrc(lrc);
                if (syncedLines.Count > 0)
                {
                    return new LyricsResult(syncedLines, true, "lsw.legitplayer.club");
                }

                var plainLines = LrcParser.BuildTimedFromPlain(lrc, durationMs);
                return plainLines.Count > 0 ? new LyricsResult(plainLines, false, "lsw.legitplayer.club") : null;
            }
            catch
            {
            }
        }

        return null;
    }

    private async Task<HttpResponseMessage> SendWithUaAsync(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", "LyricsSpotifyWidget/1.0 (https://github.com/Whatox/lyrics-spotify-widget)");
        return await _http.SendAsync(req, ct);
    }

    private static string GetPrimaryArtist(string artistField)
    {
        if (string.IsNullOrWhiteSpace(artistField))
        {
            return string.Empty;
        }

        var parts = artistField.Split(new[] { ',', ';', '&' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[0].Trim() : artistField.Trim();
    }

    private static string CleanTrackTitle(string title)
    {
        var cleaned = NoiseBracketsRegex().Replace(title, string.Empty);
        cleaned = NoiseSuffixRegex().Replace(cleaned, string.Empty);
        return cleaned.Trim();
    }

    private static string NormalizeForMatch(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        return new string(input
            .ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c))
            .ToArray()).Trim();
    }
}
