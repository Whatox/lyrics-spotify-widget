using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LyricsDesktopWidget.Models;

namespace LyricsDesktopWidget.Services;

public sealed class SpotifyService
{
    private readonly HttpClient _http;
    private readonly SettingsService _settingsService;
    private DateTimeOffset _rateLimitedUntil = DateTimeOffset.MinValue;

    public SpotifyService(HttpClient http, SettingsService settingsService)
    {
        _http = http;
        _settingsService = settingsService;
    }

    public async Task<(bool Success, string Message)> AuthorizeAsync(AppSettings settings, CancellationToken ct)
    {
        var clientId = settings.SpotifyClientId.Trim();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return (false, "Укажите Spotify Client ID.");
        }

        var redirectUri = settings.SpotifyRedirectUri.Trim();
        if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var parsedUri))
        {
            return (false, "Некорректный Redirect URI.");
        }

        var verifier = GenerateCodeVerifier();
        var challenge = GenerateCodeChallenge(verifier);
        var state = GenerateRandomBase64Url(16);

        var listenerPrefix = $"{parsedUri.Scheme}://{parsedUri.Host}:{parsedUri.Port}{parsedUri.AbsolutePath}";
        if (!listenerPrefix.EndsWith('/'))
        {
            listenerPrefix += "/";
        }

        using var listener = new HttpListener();
        try
        {
            listener.Prefixes.Add(listenerPrefix);
            listener.Start();
        }
        catch (Exception ex)
        {
            return (false, $"Не удалось открыть порт {parsedUri.Port}: {ex.Message}");
        }

        var scope = Uri.EscapeDataString("user-read-currently-playing user-read-playback-state");
        var authUrl =
            $"https://accounts.spotify.com/authorize" +
            $"?response_type=code" +
            $"&client_id={Uri.EscapeDataString(clientId)}" +
            $"&scope={scope}" +
            $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
            $"&state={Uri.EscapeDataString(state)}" +
            $"&code_challenge_method=S256" +
            $"&code_challenge={Uri.EscapeDataString(challenge)}";

        Process.Start(new ProcessStartInfo
        {
            FileName = authUrl,
            UseShellExecute = true
        });

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMinutes(3));

            var context = await listener.GetContextAsync().WaitAsync(timeoutCts.Token);
            var query = context.Request.QueryString;
            var error = query["error"];
            var code = query["code"];
            var returnedState = query["state"];

            var responseHtml = string.IsNullOrWhiteSpace(error) && !string.IsNullOrWhiteSpace(code)
                ? "<html><body style='font-family:Segoe UI,sans-serif;background:#0f1115;color:#f3f4f6;padding:32px'><h3>Spotify подключен</h3><p>Можно закрыть эту вкладку.</p></body></html>"
                : "<html><body style='font-family:Segoe UI,sans-serif;background:#0f1115;color:#f3f4f6;padding:32px'><h3>Ошибка авторизации</h3><p>Попробуйте снова в настройках виджета.</p></body></html>";

            var buffer = Encoding.UTF8.GetBytes(responseHtml);
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = buffer.Length;
            await context.Response.OutputStream.WriteAsync(buffer, ct);
            context.Response.Close();

            if (!string.IsNullOrWhiteSpace(error))
            {
                return (false, $"Spotify вернул ошибку: {error}");
            }

            if (string.IsNullOrWhiteSpace(code) || returnedState != state)
            {
                return (false, "Не удалось подтвердить состояние OAuth.");
            }

            return await ExchangeCodeAsync(settings, clientId, redirectUri, code, verifier, ct);
        }
        catch (OperationCanceledException)
        {
            return (false, "Авторизация отменена или истекло время ожидания.");
        }
        catch (Exception ex)
        {
            return (false, $"Ошибка авторизации: {ex.Message}");
        }
        finally
        {
            if (listener.IsListening)
            {
                listener.Stop();
            }
        }
    }

    public async Task<TrackInfo?> GetCurrentlyPlayingAsync(AppSettings settings, CancellationToken ct)
    {
        if (!settings.IsSpotifyConnected)
        {
            return null;
        }

        if (DateTimeOffset.UtcNow < _rateLimitedUntil)
        {
            return null;
        }

        var token = await EnsureAccessTokenAsync(settings, ct);
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var requestStartedAt = DateTimeOffset.UtcNow;
        var response = await SendCurrentlyPlayingRequestAsync(token, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            if (await RefreshTokenAsync(settings, ct))
            {
                requestStartedAt = DateTimeOffset.UtcNow;
                response = await SendCurrentlyPlayingRequestAsync(settings.SpotifyAccessToken, ct);
            }
            else
            {
                return null;
            }
        }

        var responseReceivedAt = DateTimeOffset.UtcNow;
        var midpointUtc = requestStartedAt + TimeSpan.FromTicks((responseReceivedAt - requestStartedAt).Ticks / 2);

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return null;
            }

            if ((int)response.StatusCode == 429)
            {
                var retrySeconds = response.Headers.RetryAfter?.Delta?.TotalSeconds ?? 5;
                _rateLimitedUntil = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(retrySeconds, 3, 30));
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("item", out var item) || item.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var trackId = item.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
            var title = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
            var durationMs = item.TryGetProperty("duration_ms", out var durEl) ? durEl.GetInt32() : 0;
            var progressMs = root.TryGetProperty("progress_ms", out var progEl) && progEl.ValueKind == JsonValueKind.Number
                ? progEl.GetInt32()
                : 0;
            var isPlaying = root.TryGetProperty("is_playing", out var playEl) && playEl.GetBoolean();

            var album = string.Empty;
            if (item.TryGetProperty("album", out var albumEl) &&
                albumEl.TryGetProperty("name", out var albumNameEl))
            {
                album = albumNameEl.GetString() ?? string.Empty;
            }

            var artists = new List<string>();
            if (item.TryGetProperty("artists", out var artistsEl) && artistsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in artistsEl.EnumerateArray())
                {
                    if (a.TryGetProperty("name", out var aName) && !string.IsNullOrWhiteSpace(aName.GetString()))
                    {
                        artists.Add(aName.GetString()!);
                    }
                }
            }

            var artistJoined = string.Join(", ", artists);
            if (string.IsNullOrWhiteSpace(title))
            {
                return null;
            }

            return new TrackInfo(
                trackId,
                title,
                artistJoined,
                album,
                durationMs,
                progressMs,
                isPlaying,
                "Spotify API",
                midpointUtc);
        }
    }

    public void Disconnect(AppSettings settings)
    {
        settings.SpotifyAccessToken = string.Empty;
        settings.SpotifyRefreshToken = string.Empty;
        settings.SpotifyTokenExpiresAt = DateTimeOffset.MinValue;
        _settingsService.Save(settings);
    }

    private async Task<HttpResponseMessage> SendCurrentlyPlayingRequestAsync(string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.spotify.com/v1/me/player/currently-playing");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _http.SendAsync(request, ct);
    }

    private async Task<string?> EnsureAccessTokenAsync(AppSettings settings, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(settings.SpotifyAccessToken) &&
            settings.SpotifyTokenExpiresAt > DateTimeOffset.UtcNow.AddSeconds(60))
        {
            return settings.SpotifyAccessToken;
        }

        var refreshed = await RefreshTokenAsync(settings, ct);
        return refreshed ? settings.SpotifyAccessToken : null;
    }

    private async Task<(bool Success, string Message)> ExchangeCodeAsync(
        AppSettings settings,
        string clientId,
        string redirectUri,
        string code,
        string verifier,
        CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = verifier
        };

        using var response = await _http.PostAsync(
            "https://accounts.spotify.com/api/token",
            new FormUrlEncodedContent(form),
            ct);

        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            return (false, $"Не удалось получить токен ({(int)response.StatusCode}).");
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        settings.SpotifyAccessToken = root.GetProperty("access_token").GetString() ?? string.Empty;
        if (root.TryGetProperty("refresh_token", out var rt))
        {
            settings.SpotifyRefreshToken = rt.GetString() ?? string.Empty;
        }

        var expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;
        settings.SpotifyTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(expiresIn);
        _settingsService.Save(settings);

        return (true, "Spotify подключен.");
    }

    private async Task<bool> RefreshTokenAsync(AppSettings settings, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(settings.SpotifyRefreshToken) ||
            string.IsNullOrWhiteSpace(settings.SpotifyClientId))
        {
            return false;
        }

        var form = new Dictionary<string, string>
        {
            ["client_id"] = settings.SpotifyClientId.Trim(),
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = settings.SpotifyRefreshToken
        };

        try
        {
            using var response = await _http.PostAsync(
                "https://accounts.spotify.com/api/token",
                new FormUrlEncodedContent(form),
                ct);

            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var body = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            settings.SpotifyAccessToken = root.GetProperty("access_token").GetString() ?? string.Empty;
            if (root.TryGetProperty("refresh_token", out var rt) && !string.IsNullOrWhiteSpace(rt.GetString()))
            {
                settings.SpotifyRefreshToken = rt.GetString()!;
            }

            var expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;
            settings.SpotifyTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(expiresIn);
            _settingsService.Save(settings);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string GenerateCodeVerifier() => GenerateRandomBase64Url(64);

    private static string GenerateCodeChallenge(string verifier)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Base64UrlEncode(hash);
    }

    private static string GenerateRandomBase64Url(int bytesLength)
    {
        var bytes = RandomNumberGenerator.GetBytes(bytesLength);
        return Base64UrlEncode(bytes);
    }

    private static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
