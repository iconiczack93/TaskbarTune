using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SpotifyTaskbarWidget;

internal sealed record SpotifyQueueItem(string Name, string Artist, string Uri);
internal sealed record SpotifyDevice(string Id, string Name, string Type, bool IsActive, bool IsRestricted);
internal sealed record SpotifyPlaylist(string Id, string Name, bool? IsPublic);

/// <summary>Spotify Web API integration for optional account-connected features.
/// Authorization uses PKCE; no client secret is embedded or requested.</summary>
internal static class SpotifyWebApi
{
    public const string RedirectUri = "http://127.0.0.1:43821/callback";
    private const string TokenFileName = "spotify-refresh-token.dat";
    private const string Scopes =
        "user-read-playback-state user-modify-playback-state user-read-currently-playing " +
        "user-library-read user-library-modify playlist-read-private " +
        "playlist-modify-private playlist-modify-public";

    private static readonly HttpClient Http = CreateClient();
    private static string? _accessToken;
    private static DateTime _accessTokenExpiresAt;
    private static string _clientId = "";

    public static bool HasClientId => !string.IsNullOrWhiteSpace(_clientId);
    public static bool HasStoredAuthorization => File.Exists(TokenPath);
    public static bool IsConfigured => HasClientId && HasStoredAuthorization;

    public static void Configure(string clientId) => _clientId = clientId.Trim();

    public static async Task ConnectAsync(string clientId, CancellationToken cancellationToken = default)
    {
        Configure(clientId);
        if (!HasClientId) throw new InvalidOperationException("Enter a Spotify Client ID first.");

        byte[] verifierBytes = RandomNumberGenerator.GetBytes(64);
        string verifier = Base64Url(verifierBytes);
        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string state = Base64Url(RandomNumberGenerator.GetBytes(24));

        var listener = new TcpListener(IPAddress.Loopback, 43821);
        listener.Start();
        try
        {
            string authorizeUrl = "https://accounts.spotify.com/authorize?" +
                "client_id=" + Uri.EscapeDataString(_clientId) +
                "&response_type=code" +
                "&redirect_uri=" + Uri.EscapeDataString(RedirectUri) +
                "&scope=" + Uri.EscapeDataString(Scopes) +
                "&code_challenge_method=S256" +
                "&code_challenge=" + Uri.EscapeDataString(challenge) +
                "&state=" + Uri.EscapeDataString(state);
            Process.Start(new ProcessStartInfo(authorizeUrl) { UseShellExecute = true });

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(4));
            using TcpClient client = await listener.AcceptTcpClientAsync(timeout.Token);
            using NetworkStream stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, false, 4096, leaveOpen: true);
            string requestLine = await reader.ReadLineAsync(timeout.Token) ?? "";
            string requestTarget = requestLine.Split(' ').Skip(1).FirstOrDefault() ?? "/";
            var callback = new Uri("http://127.0.0.1" + requestTarget);
            var query = ParseQuery(callback.Query);

            query.TryGetValue("state", out string? returnedState);
            query.TryGetValue("code", out string? code);
            bool accepted = returnedState == state && !string.IsNullOrWhiteSpace(code);
            string html = accepted
                ? "<h2>TaskbarTune is connected.</h2><p>You can close this tab.</p>"
                : "<h2>TaskbarTune could not connect.</h2><p>Return to the app and try again.</p>";
            byte[] body = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>TaskbarTune</title>" +
                "<body style='font-family:Segoe UI;background:#121212;color:white;padding:40px'>" + html + "</body>");
            string headers = "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\n" +
                             $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(headers), timeout.Token);
            await stream.WriteAsync(body, timeout.Token);

            if (!accepted)
            {
                string reason = query.TryGetValue("error", out string? error) ? error : "state mismatch";
                throw new InvalidOperationException("Spotify authorization was not completed: " + reason);
            }

            await ExchangeAuthorizationCodeAsync(code!, verifier, timeout.Token);
        }
        finally
        {
            listener.Stop();
        }
    }

    public static void Disconnect()
    {
        _accessToken = null;
        _accessTokenExpiresAt = DateTime.MinValue;
        try { File.Delete(TokenPath); } catch { }
    }

    public static async Task<IReadOnlyList<SpotifyQueueItem>> GetQueueAsync()
    {
        using JsonDocument doc = await GetJsonAsync("https://api.spotify.com/v1/me/player/queue");
        var result = new List<SpotifyQueueItem>();
        if (doc.RootElement.TryGetProperty("queue", out JsonElement queue) && queue.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in queue.EnumerateArray())
                if (ParseItem(item) is { } parsed) result.Add(parsed);
        }
        return result;
    }

    public static async Task<IReadOnlyList<SpotifyDevice>> GetDevicesAsync()
    {
        using JsonDocument doc = await GetJsonAsync("https://api.spotify.com/v1/me/player/devices");
        var result = new List<SpotifyDevice>();
        if (doc.RootElement.TryGetProperty("devices", out JsonElement devices))
        {
            foreach (JsonElement d in devices.EnumerateArray())
            {
                string id = GetString(d, "id");
                if (id.Length == 0) continue;
                result.Add(new SpotifyDevice(id, GetString(d, "name"), GetString(d, "type"),
                    d.TryGetProperty("is_active", out var active) && active.GetBoolean(),
                    d.TryGetProperty("is_restricted", out var restricted) && restricted.GetBoolean()));
            }
        }
        return result;
    }

    public static async Task TransferPlaybackAsync(string deviceId)
    {
        string json = JsonSerializer.Serialize(new { device_ids = new[] { deviceId }, play = true });
        await SendAsync(HttpMethod.Put, "https://api.spotify.com/v1/me/player", json);
    }

    public static async Task AdvanceQueueAsync(int positions)
    {
        if (positions is < 1 or > 30)
            throw new ArgumentOutOfRangeException(nameof(positions));

        for (int index = 0; index < positions; index++)
        {
            using HttpResponseMessage response = await SendAsync(
                HttpMethod.Post, "https://api.spotify.com/v1/me/player/next", null);
            if (index + 1 < positions)
                await Task.Delay(250);
        }
    }

    public static async Task<IReadOnlyList<SpotifyPlaylist>> GetPlaylistsAsync()
    {
        using JsonDocument doc = await GetJsonAsync("https://api.spotify.com/v1/me/playlists?limit=50");
        var result = new List<SpotifyPlaylist>();
        if (doc.RootElement.TryGetProperty("items", out JsonElement items))
        {
            foreach (JsonElement p in items.EnumerateArray())
            {
                string id = GetString(p, "id");
                string name = GetString(p, "name");
                bool? isPublic = p.TryGetProperty("public", out var pub) && pub.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? pub.GetBoolean() : null;
                if (id.Length > 0 && name.Length > 0) result.Add(new SpotifyPlaylist(id, name, isPublic));
            }
        }
        return result;
    }

    public static async Task SaveCurrentToLibraryAsync()
    {
        string uri = await GetCurrentItemUriAsync();
        if (uri.Length == 0) throw new InvalidOperationException("Spotify did not report a current track.");
        await SendAsync(HttpMethod.Put,
            "https://api.spotify.com/v1/me/library?uris=" + Uri.EscapeDataString(uri), null);
    }

    public static async Task AddCurrentToPlaylistAsync(string playlistId)
    {
        string uri = await GetCurrentItemUriAsync();
        if (uri.Length == 0) throw new InvalidOperationException("Spotify did not report a current track.");
        await SendAsync(HttpMethod.Post,
            "https://api.spotify.com/v1/playlists/" + Uri.EscapeDataString(playlistId) + "/items",
            JsonSerializer.Serialize(new { uris = new[] { uri } }));
    }

    private static async Task<string> GetCurrentItemUriAsync()
    {
        using JsonDocument doc = await GetJsonAsync("https://api.spotify.com/v1/me/player/currently-playing");
        return doc.RootElement.TryGetProperty("item", out JsonElement item) ? GetString(item, "uri") : "";
    }

    private static async Task ExchangeAuthorizationCodeAsync(string code, string verifier, CancellationToken token)
    {
        var values = new Dictionary<string, string>
        {
            ["client_id"] = _clientId,
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = verifier,
        };
        using var response = await Http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(values), token);
        response.EnsureSuccessStatusCode();
        using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        SetTokens(doc.RootElement, preserveExistingRefresh: false);
    }

    private static async Task<string> GetAccessTokenAsync()
    {
        if (!string.IsNullOrWhiteSpace(_accessToken) && DateTime.UtcNow < _accessTokenExpiresAt)
            return _accessToken;
        string refresh = LoadRefreshToken();
        if (refresh.Length == 0 || !HasClientId)
            throw new InvalidOperationException("Connect TaskbarTune to Spotify first.");

        var values = new Dictionary<string, string>
        {
            ["client_id"] = _clientId,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refresh,
        };
        using var response = await Http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(values));
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            string detail = await response.Content.ReadAsStringAsync();
            if (detail.Contains("invalid_grant", StringComparison.OrdinalIgnoreCase))
            {
                Disconnect();
                throw new InvalidOperationException(
                    "Spotify authorization expired. Choose Connect Spotify features and approve access again.");
            }
        }
        response.EnsureSuccessStatusCode();
        using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        SetTokens(doc.RootElement, preserveExistingRefresh: true);
        return _accessToken!;
    }

    private static void SetTokens(JsonElement root, bool preserveExistingRefresh)
    {
        _accessToken = GetString(root, "access_token");
        int expires = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;
        _accessTokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(60, expires - 60));
        string refresh = GetString(root, "refresh_token");
        if (refresh.Length > 0) SaveRefreshToken(refresh);
        else if (!preserveExistingRefresh) throw new InvalidOperationException("Spotify did not return a refresh token.");
    }

    private static async Task<JsonDocument> GetJsonAsync(string url)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Get, url, null);
        string json = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? json)
    {
        string token = await GetAccessTokenAsync();
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        HttpResponseMessage response = await Http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            _accessToken = null;
            token = await GetAccessTokenAsync();
            request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            response = await Http.SendAsync(request);
        }
        if (!response.IsSuccessStatusCode)
        {
            int statusCode = (int)response.StatusCode;
            string detail = await response.Content.ReadAsStringAsync();
            response.Dispose();
            throw new HttpRequestException($"Spotify returned {statusCode}: {detail}");
        }
        return response;
    }

    private static SpotifyQueueItem? ParseItem(JsonElement item)
    {
        string name = GetString(item, "name");
        string uri = GetString(item, "uri");
        if (name.Length == 0 || uri.Length == 0) return null;
        string artist = "";
        if (item.TryGetProperty("artists", out JsonElement artists) && artists.ValueKind == JsonValueKind.Array)
            artist = string.Join(", ", artists.EnumerateArray().Select(a => GetString(a, "name")).Where(x => x.Length > 0));
        else if (item.TryGetProperty("show", out JsonElement show))
            artist = GetString(show, "name");
        return new SpotifyQueueItem(name, artist, uri);
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split('=', 2);
            result[Uri.UnescapeDataString(parts[0].Replace('+', ' '))] =
                parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : "";
        }
        return result;
    }

    private static string GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string TokenPath => Path.Combine(WidgetSettings.AppDataDirectory, TokenFileName);

    private static void SaveRefreshToken(string refreshToken)
    {
        Directory.CreateDirectory(WidgetSettings.AppDataDirectory);
        byte[] encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(refreshToken), null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(TokenPath, encrypted);
    }

    private static string LoadRefreshToken()
    {
        try
        {
            byte[] encrypted = File.ReadAllBytes(TokenPath);
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser));
        }
        catch { return ""; }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TaskbarTune/0.4");
        return client;
    }
}
