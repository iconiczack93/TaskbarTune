using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpotifyTaskbarWidget;

public sealed record LyricLine(TimeSpan? Time, string Text);

public sealed record LyricsResult(
    bool Found,
    bool Instrumental,
    bool IsSynced,
    IReadOnlyList<LyricLine> Lines,
    string? Error = null);

/// <summary>Small, throttled LRCLIB client. Results are cached by track for the
/// lifetime of the app and requests are serialized to respect the public API.</summary>
internal static partial class LyricsService
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly SemaphoreSlim RequestGate = new(1, 1);
    private static readonly ConcurrentDictionary<string, LyricsResult> Cache = new();
    private static DateTime _lastRequestAt = DateTime.MinValue;

    public static async Task<LyricsResult> GetAsync(
        string title, string artist, TimeSpan duration, CancellationToken cancellationToken)
    {
        string key = $"{title.Trim()}|{artist.Trim()}|{Math.Round(duration.TotalSeconds)}";
        if (Cache.TryGetValue(key, out var cached))
            return cached;

        await RequestGate.WaitAsync(cancellationToken);
        try
        {
            if (Cache.TryGetValue(key, out cached))
                return cached;

            TimeSpan wait = TimeSpan.FromMilliseconds(350) - (DateTime.UtcNow - _lastRequestAt);
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, cancellationToken);

            string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title) +
                         "&artist_name=" + Uri.EscapeDataString(artist);
            if (duration.TotalSeconds is >= 1 and <= 3600)
                url += "&duration=" + Math.Round(duration.TotalSeconds).ToString(CultureInfo.InvariantCulture);

            using var response = await Http.GetAsync(url, cancellationToken);
            _lastRequestAt = DateTime.UtcNow;
            if (response.StatusCode == HttpStatusCode.NotFound)
                return Cache[key] = new LyricsResult(false, false, false, Array.Empty<LyricLine>());
            if ((int)response.StatusCode == 429)
            {
                string retry = response.Headers.RetryAfter?.Delta?.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) ?? "a little";
                return new LyricsResult(false, false, false, Array.Empty<LyricLine>(),
                    $"LRCLIB rate limit reached. Try again in {retry} seconds.");
            }
            response.EnsureSuccessStatusCode();

            using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            LyricsResult result = ParseResult(doc.RootElement);

            // LRCLIB's exact-match index occasionally points at an empty or
            // incorrectly marked "instrumental" record while its search index
            // contains a duration-matched entry with real lyrics. Try search
            // before telling the user that a well-known vocal track is blank.
            if (result.Instrumental || !result.Found)
            {
                LyricsResult? fallback = await SearchFallbackAsync(
                    title, artist, duration, cancellationToken);
                if (fallback is { Found: true })
                    result = fallback;
            }

            return Cache[key] = result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new LyricsResult(false, false, false, Array.Empty<LyricLine>(), ex.Message);
        }
        finally
        {
            RequestGate.Release();
        }
    }

    private static async Task<LyricsResult?> SearchFallbackAsync(
        string title, string artist, TimeSpan duration, CancellationToken cancellationToken)
    {
        TimeSpan wait = TimeSpan.FromMilliseconds(350) - (DateTime.UtcNow - _lastRequestAt);
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken);

        string url = "https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(title) +
                     "&artist_name=" + Uri.EscapeDataString(artist);
        using var response = await Http.GetAsync(url, cancellationToken);
        _lastRequestAt = DateTime.UtcNow;
        if (!response.IsSuccessStatusCode)
            return null;

        using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return null;

        LyricsResult? best = null;
        double bestScore = double.MaxValue;
        foreach (JsonElement candidate in doc.RootElement.EnumerateArray())
        {
            LyricsResult parsed = ParseResult(candidate);
            if (!parsed.Found || parsed.Instrumental)
                continue;

            string candidateTitle = JsonString(candidate, "trackName");
            string candidateArtist = JsonString(candidate, "artistName");
            double candidateDuration = candidate.TryGetProperty("duration", out JsonElement durationEl) &&
                                       durationEl.TryGetDouble(out double seconds)
                ? seconds : 0;
            double durationDifference = duration.TotalSeconds > 0 && candidateDuration > 0
                ? Math.Abs(duration.TotalSeconds - candidateDuration) : 0;
            if (durationDifference > 18)
                continue;

            double score = durationDifference;
            if (!candidateTitle.Equals(title, StringComparison.OrdinalIgnoreCase)) score += 20;
            if (!candidateArtist.Equals(artist, StringComparison.OrdinalIgnoreCase)) score += 8;
            if (score < bestScore)
            {
                best = parsed;
                bestScore = score;
            }
        }
        return best;
    }

    private static LyricsResult ParseResult(JsonElement root)
    {
        bool instrumental = root.TryGetProperty("instrumental", out JsonElement instrumentalEl) &&
                            instrumentalEl.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                            instrumentalEl.GetBoolean();
        string? synced = root.TryGetProperty("syncedLyrics", out JsonElement syncedEl) &&
                         syncedEl.ValueKind == JsonValueKind.String
            ? syncedEl.GetString() : null;
        string? plain = root.TryGetProperty("plainLyrics", out JsonElement plainEl) &&
                        plainEl.ValueKind == JsonValueKind.String
            ? plainEl.GetString() : null;

        IReadOnlyList<LyricLine> lines;
        bool isSynced;
        if (!string.IsNullOrWhiteSpace(synced))
        {
            lines = ParseSynced(synced);
            isSynced = lines.Any(line => line.Time.HasValue);
        }
        else
        {
            lines = SplitPlain(plain);
            isSynced = false;
        }
        return new LyricsResult(lines.Count > 0, instrumental, isSynced, lines);
    }

    private static string JsonString(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private static IReadOnlyList<LyricLine> ParseSynced(string lyrics)
    {
        var result = new List<LyricLine>();
        foreach (string raw in lyrics.Replace("\r", "").Split('\n'))
        {
            Match match = TimestampRegex().Match(raw);
            if (!match.Success) continue;
            if (!int.TryParse(match.Groups[1].Value, out int minutes) ||
                !int.TryParse(match.Groups[2].Value, out int seconds)) continue;
            string fractionText = match.Groups[3].Value.PadRight(3, '0');
            int milliseconds = int.TryParse(fractionText, out int ms) ? Math.Min(ms, 999) : 0;
            string text = match.Groups[4].Value.Trim();
            if (text.Length == 0) continue;
            result.Add(new LyricLine(new TimeSpan(0, 0, minutes, seconds, milliseconds), text));
        }
        return result.OrderBy(line => line.Time).ToList();
    }

    private static IReadOnlyList<LyricLine> SplitPlain(string? lyrics) =>
        string.IsNullOrWhiteSpace(lyrics)
            ? Array.Empty<LyricLine>()
            : lyrics.Replace("\r", "").Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .Select(line => new LyricLine(null, line))
                .ToList();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "TaskbarTune/0.4 (https://github.com/iconiczack93/TaskbarTune)");
        return client;
    }

    [GeneratedRegex(@"^\[(\d{1,3}):(\d{2})(?:\.(\d{1,3}))?\]\s*(.*)$", RegexOptions.Compiled)]
    private static partial Regex TimestampRegex();
}
