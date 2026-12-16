using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OurDock.Services;

public sealed record LyricLine(TimeSpan Timestamp, string Text);

public sealed record LyricsResult(
    bool Found,
    bool IsSynced,
    IReadOnlyList<LyricLine> SyncedLines,
    IReadOnlyList<string> PlainLines);

public static partial class LyricsService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(6)
    };

    private static readonly ConcurrentDictionary<string, LyricsResult> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Task<LyricsResult>> InFlight = new(StringComparer.OrdinalIgnoreCase);

    static LyricsService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("OurDock/1.4 (Windows)");
    }

    public static bool TryGetCached(string artist, string title, out LyricsResult result)
    {
        string cleanTitle = CleanTrackTitle(title);
        string cleanArtist = CleanArtistName(artist);
        if (string.IsNullOrWhiteSpace(cleanTitle))
        {
            result = new LyricsResult(false, false, [], []);
            return false;
        }
        return Cache.TryGetValue($"{cleanArtist}|{cleanTitle}", out result!);
    }

    public static Task<LyricsResult> GetLyricsSharedAsync(
        string artist,
        string title,
        string album,
        TimeSpan duration)
    {
        string cleanTitle = CleanTrackTitle(title);
        string cleanArtist = CleanArtistName(artist);
        if (string.IsNullOrWhiteSpace(cleanTitle))
            return Task.FromResult(new LyricsResult(false, false, [], []));

        string key = $"{cleanArtist}|{cleanTitle}";
        if (Cache.TryGetValue(key, out var cached))
            return Task.FromResult(cached);

        return InFlight.GetOrAdd(key, _ => FetchAndCleanupAsync(key, artist, title, album, duration));
    }

    private static async Task<LyricsResult> FetchAndCleanupAsync(
        string key,
        string artist,
        string title,
        string album,
        TimeSpan duration)
    {
        try
        {
            return await GetLyricsAsync(artist, title, album, duration);
        }
        finally
        {
            InFlight.TryRemove(key, out _);
        }
    }

    public static async Task<LyricsResult> GetLyricsAsync(
        string artist,
        string title,
        string album,
        TimeSpan duration,
        CancellationToken ct = default)
    {
        string cleanTitle = CleanTrackTitle(title);
        string cleanArtist = CleanArtistName(artist);
        if (string.IsNullOrWhiteSpace(cleanTitle))
            return new LyricsResult(false, false, [], []);

        string key = $"{cleanArtist}|{cleanTitle}";
        if (Cache.TryGetValue(key, out var cached))
            return cached;

        LyricsResult result = new(false, false, [], []);
        try
        {
            // 1. Exact/best match via /api/get
            if (!string.IsNullOrWhiteSpace(cleanArtist))
            {
                string url = $"https://lrclib.net/api/get?artist_name={Uri.EscapeDataString(cleanArtist)}&track_name={Uri.EscapeDataString(cleanTitle)}";
                if (!string.IsNullOrWhiteSpace(album))
                    url += $"&album_name={Uri.EscapeDataString(album.Trim())}";
                if (duration.TotalSeconds > 10)
                    url += $"&duration={(int)Math.Round(duration.TotalSeconds)}";

                using var resp = await Http.GetAsync(url, ct);
                if (resp.IsSuccessStatusCode)
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                    result = ParseTrackObject(doc.RootElement);
                }
            }

            // 2. Fallback search via /api/search
            if (!result.Found)
            {
                string query = string.IsNullOrWhiteSpace(cleanArtist)
                    ? cleanTitle
                    : $"{cleanArtist} {cleanTitle}";
                string searchUrl = $"https://lrclib.net/api/search?q={Uri.EscapeDataString(query)}";
                using var resp = await Http.GetAsync(searchUrl, ct);
                if (resp.IsSuccessStatusCode)
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        LyricsResult? plainFallback = null;
                        foreach (var item in doc.RootElement.EnumerateArray())
                        {
                            var parsed = ParseTrackObject(item);
                            if (parsed.Found && parsed.IsSynced)
                            {
                                result = parsed;
                                break;
                            }
                            if (parsed.Found && plainFallback is null)
                                plainFallback = parsed;
                        }
                        if (!result.Found && plainFallback is not null)
                            result = plainFallback;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogService.Warn("Lyrics", $"Failed to fetch lyrics for '{key}': {ex.Message}");
            return new LyricsResult(false, false, [], []);
        }

        if (Cache.Count > 60)
            Cache.Clear();
        Cache[key] = result;
        return result;
    }

    public static int GetActiveLineIndex(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        if (lines.Count == 0) return -1;
        var effective = position + TimeSpan.FromMilliseconds(250);
        int active = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Timestamp <= effective)
                active = i;
            else
                break;
        }
        return active;
    }

    private static LyricsResult ParseTrackObject(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object)
            return new LyricsResult(false, false, [], []);

        string? synced = el.TryGetProperty("syncedLyrics", out var sProp) && sProp.ValueKind == JsonValueKind.String
            ? sProp.GetString()
            : null;
        string? plain = el.TryGetProperty("plainLyrics", out var pProp) && pProp.ValueKind == JsonValueKind.String
            ? pProp.GetString()
            : null;

        if (!string.IsNullOrWhiteSpace(synced))
        {
            var parsed = ParseLrc(synced);
            if (parsed.Count > 0)
                return new LyricsResult(true, true, parsed, []);
        }

        if (!string.IsNullOrWhiteSpace(plain))
        {
            var lines = plain
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrEmpty(l))
                .ToList();
            if (lines.Count > 0)
                return new LyricsResult(true, false, [], lines);
        }

        return new LyricsResult(false, false, [], []);
    }

    private static List<LyricLine> ParseLrc(string lrc)
    {
        var list = new List<LyricLine>();
        foreach (string raw in lrc.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var matches = LrcTimestampRegex().Matches(raw);
            if (matches.Count == 0) continue;

            string text = LrcTimestampRegex().Replace(raw, string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
                text = "♪";

            foreach (Match m in matches)
            {
                if (!int.TryParse(m.Groups[1].Value, out int min)) continue;
                if (!int.TryParse(m.Groups[2].Value, out int sec)) continue;
                string fracStr = m.Groups[3].Value;
                int ms = 0;
                if (fracStr.Length == 2 && int.TryParse(fracStr, out int csec))
                    ms = csec * 10;
                else if (fracStr.Length >= 3 && int.TryParse(fracStr[..3], out int msec))
                    ms = msec;

                list.Add(new LyricLine(new TimeSpan(0, 0, min, sec, ms), text));
            }
        }

        list.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return list;
    }

    private static string CleanTrackTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        string s = NoiseTagRegex().Replace(title, string.Empty);
        return MultiSpaceRegex().Replace(s, " ").Trim(' ', '-', '–');
    }

    private static string CleanArtistName(string artist)
    {
        if (string.IsNullOrWhiteSpace(artist)) return string.Empty;
        string s = artist.Replace(" - Topic", string.Empty, StringComparison.OrdinalIgnoreCase);
        return MultiSpaceRegex().Replace(s, " ").Trim();
    }

    [GeneratedRegex(@"\[(\d{1,3}):(\d{2})(?:\.(\d{1,3}))?\]")]
    private static partial Regex LrcTimestampRegex();

    [GeneratedRegex(@"\s*[\(\[](?:official\s*(?:music\s*)?(?:video|audio|lyric(?:s)?)|lyrics?|hd|4k|hq|remastered(?:\s*\d+)?|feat\.?[^\)\]]*)[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex NoiseTagRegex();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultiSpaceRegex();
}
