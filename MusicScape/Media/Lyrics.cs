using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MusicScape.Media;

internal sealed record LyricCue(double Time, string Text, int Index, int Group = -1, int Part = 0);

internal sealed partial class LyricSheet
{
    public LyricSheet(LyricCue[] cues) => Cues = cues;
    public LyricCue[] Cues { get; }

    [GeneratedRegex(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex Timestamp();

    [GeneratedRegex(@"\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex Offset();

    [GeneratedRegex(@"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>")]
    private static partial Regex InlineTimestamp();

    public static LyricSheet Parse(string document)
    {
        var offset = Offset().Match(document);
        var shift = offset.Success && int.TryParse(offset.Groups[1].Value, CultureInfo.InvariantCulture, out var milliseconds)
            ? milliseconds / 1000d : 0d;
        var entries = new List<(double Time, string Text)>();
        using var reader = new StringReader(document.TrimStart('\uFEFF'));
        while (reader.ReadLine() is { } line)
        {
            var matches = Timestamp().Matches(line);
            if (matches.Count == 0) continue;
            var last = matches[^1];
            var words = InlineTimestamp().Replace(line[(last.Index + last.Length)..], "").Trim();
            foreach (Match match in matches)
            {
                var minutes = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                var seconds = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                if (seconds >= 60) continue;
                var part = match.Groups[3].Value;
                var fraction = part.Length == 0 ? 0 : int.Parse(part, CultureInfo.InvariantCulture) / Math.Pow(10, part.Length);
                entries.Add((Math.Max(0, minutes * 60 + seconds + fraction + shift), words));
            }
        }

        return new LyricSheet(entries.OrderBy(entry => entry.Time).GroupBy(entry => entry.Time)
            .Select((group, index) => new LyricCue(group.Key,
                string.Join('\n', group.Select(entry => entry.Text).Where(text => text.Length > 0).Distinct()), index, index))
            .ToArray());
    }

    public LyricSheet WithPhraseLimit(int maxWords)
    {
        if (maxWords < 2 || Cues.Length == 0) return this;
        var phrases = new List<(double Time, string Text, int Group, int Part)>();
        for (var cueIndex = 0; cueIndex < Cues.Length; cueIndex++)
        {
            var cue = Cues[cueIndex];
            var group = cue.Group >= 0 ? cue.Group : cue.Index;
            var words = Regex.Split(cue.Text.Trim(), @"\s+").Where(word => word.Length > 0).ToArray();
            if (words.Length <= maxWords)
            {
                phrases.Add((cue.Time, cue.Text, group, 0));
                continue;
            }

            var chunks = new List<string>();
            for (var start = 0; start < words.Length;)
            {
                var count = Math.Min(maxWords, words.Length - start);
                if (count == maxWords && start + count < words.Length)
                {
                    for (var candidate = count - 1; candidate >= Math.Max(3, maxWords / 2); candidate--)
                    {
                        var last = words[start + candidate - 1].TrimEnd('"', '\'', ')', ']', '}', '…');
                        if (last.EndsWith(".", StringComparison.Ordinal) || last.EndsWith(",", StringComparison.Ordinal) ||
                            last.EndsWith(";", StringComparison.Ordinal) || last.EndsWith(":", StringComparison.Ordinal) ||
                            last.EndsWith("?", StringComparison.Ordinal) || last.EndsWith("!", StringComparison.Ordinal) ||
                            last.EndsWith("—", StringComparison.Ordinal))
                        {
                            count = candidate;
                            break;
                        }
                    }
                }
                chunks.Add(string.Join(" ", words.Skip(start).Take(count)));
                start += count;
            }

            var nextTime = cueIndex + 1 < Cues.Length ? Cues[cueIndex + 1].Time
                : cue.Time + Math.Max(6, words.Length * .42);
            var duration = Math.Max(.65, nextTime - cue.Time);
            for (var chunk = 0; chunk < chunks.Count; chunk++)
                phrases.Add((cue.Time + duration * chunk / chunks.Count, chunks[chunk], group, chunk));
        }

        return new LyricSheet(phrases.Select((entry, index) =>
            new LyricCue(entry.Time, entry.Text, index, entry.Group, entry.Part)).ToArray());
    }

    public LyricCue? Find(double position)
    {
        var low = 0;
        var high = Cues.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (Cues[middle].Time <= position) low = middle + 1;
            else high = middle;
        }
        if (low == 0) return null;
        var cue = Cues[low - 1];
        return cue.Text.Length > 0 && (low < Cues.Length || position - cue.Time <= 12) ? cue : null;
    }
}

internal sealed class LyricsSource
{
    private Track? track;
    private string? trackIdentity;
    private string? directory, linkedPath;
    private Task<LyricsResult>? pending;
    private CancellationTokenSource? pendingCancellation;
    private LyricsResult? result;
    public string Status => pending is not null ? "Looking for synchronized lyrics"
        : result?.Status ?? "Waiting for a track";
    public LyricSheet? Sheet => result?.Sheet;
    public string? Attribution => result?.Attribution;

    public void Update(Track? current, Settings settings)
    {
        var path = current is null ? null : settings.LinkedLyrics.GetValueOrDefault(current.Key);
        var folder = settings.ShowLyrics ? settings.LyricsDirectory : null;
        if (trackIdentity != current?.Identity || directory != folder || linkedPath != path)
        {
            CancelPending();
            track = current;
            trackIdentity = current?.Identity;
            directory = folder;
            linkedPath = path;
            result = null;
            if (current is not null && settings.ShowLyrics)
            {
                var cancellation = new CancellationTokenSource();
                pendingCancellation = cancellation;
                pending = Task.Run(() => LoadAsync(current, folder, path, cancellation.Token), cancellation.Token);
            }
        }
        if (!settings.ShowLyrics)
        {
            CancelPending();
            result = null;
            track = null;
            trackIdentity = null;
            return;
        }
        if (pending is { IsCompletedSuccessfully: true })
        {
            result = pending.Result;
            pending = null;
            pendingCancellation?.Dispose();
            pendingCancellation = null;
        }
        else if (pending is { IsCanceled: true })
        {
            pending = null;
            pendingCancellation?.Dispose();
            pendingCancellation = null;
        }
        else if (pending is { IsFaulted: true })
        {
            AppLog.Write("Reading lyrics", pending.Exception!);
            result = new LyricsResult(null, "Could not read synchronized lyrics");
            pending = null;
            pendingCancellation?.Dispose();
            pendingCancellation = null;
        }
    }

    public void Refresh()
    {
        CancelPending();
        track = null;
        trackIdentity = null;
    }

    private void CancelPending()
    {
        pendingCancellation?.Cancel();
        pendingCancellation?.Dispose();
        pendingCancellation = null;
        pending = null;
    }

    private static async Task<LyricsResult> LoadAsync(Track track, string? folder, string? path,
        CancellationToken cancellationToken)
    {
        var manual = LoadManual(track, folder, path);
        if (path is not null || manual.Sheet is not null)
            return manual;

        var online = await OnlineLyricsProvider.FetchAsync(track, cancellationToken);
        var onlineResult = new LyricsResult(online.Sheet, online.Status, online.Attribution);
        return online.Sheet is not null || manual.Status == "No matching .lrc file" ? onlineResult : manual;
    }

    private static LyricsResult LoadManual(Track track, string? folder, string? path)
    {
        try
        {
            if (path is null && folder is not null && Directory.Exists(folder))
            {
                var withArtist = Track.Normalize(track.Artist + " " + track.Title);
                var title = Track.Normalize(track.Title);
                var files = Directory.EnumerateFiles(folder, "*.lrc", SearchOption.TopDirectoryOnly).Take(10_000).ToArray();
                path = Unique(files, withArtist);
                if (path is null && withArtist != title) path = Unique(files, title);
            }
            if (path is null) return new LyricsResult(null, "No matching .lrc file");
            var file = new FileInfo(path);
            if (!file.Exists) return new LyricsResult(null, "The linked .lrc file is missing");
            if (file.Length > 512 * 1024) return new LyricsResult(null, "The .lrc file exceeds 512 KB");
            var sheet = LyricSheet.Parse(File.ReadAllText(path));
            return sheet.Cues.Any(cue => cue.Text.Length > 0)
                ? new LyricsResult(sheet, "Synchronized lyrics ready")
                : new LyricsResult(null, "No timed lines found in the .lrc file");
        }
        catch (Exception ex)
        {
            AppLog.Write("Reading lyrics", ex);
            return new LyricsResult(null, "Could not read synchronized lyrics");
        }
    }

    private static string? Unique(string[] files, string name)
    {
        if (name.Length == 0) return null;
        var matches = files.Where(file => Track.Normalize(Path.GetFileNameWithoutExtension(file)) == name).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private sealed record LyricsResult(LyricSheet? Sheet, string Status, string? Attribution = null);
}

internal static class OnlineLyricsProvider
{
    private const string ProviderName = "LRCLIB";
    private const string ProviderUrl = "https://lrclib.net";
    private static readonly HttpClient Client = CreateClient();
    private static readonly SemaphoreSlim RequestGate = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };
    private static readonly object CacheGate = new();
    private static readonly Dictionary<string, CachedLyrics> MemoryCache = new(StringComparer.Ordinal);
    private static DateTimeOffset nextRequest = DateTimeOffset.MinValue;
    private static DateTimeOffset blockedUntil = DateTimeOffset.MinValue;

    public static async Task<(LyricSheet? Sheet, string Status, string? Attribution)> FetchAsync(
        Track track, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(track.Title) || string.IsNullOrWhiteSpace(track.Artist))
            return (null, "Artist and title are needed for automatic lyrics", null);

        var cacheKey = track.Key + "|" + Math.Round(track.Duration, 0).ToString(CultureInfo.InvariantCulture);
        if (TryGetCached(cacheKey, out var cached))
            return (cached.Sheet, cached.Status, cached.Attribution);

        try
        {
            await RequestGate.WaitAsync(cancellationToken);
            try
            {
                var now = DateTimeOffset.UtcNow;
                var wait = blockedUntil - now;
                if (wait > TimeSpan.Zero)
                    return (null, "Automatic lyrics are temporarily rate limited", null);

                wait = nextRequest - now;
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait, cancellationToken);

                var query = $"api/get?artist_name={Uri.EscapeDataString(track.Artist)}" +
                    $"&track_name={Uri.EscapeDataString(track.Title)}";
                if (track.Duration is > 1 and <= 3600)
                    query += $"&duration={Math.Round(track.Duration, MidpointRounding.AwayFromZero):0}";

                using var response = await Client.GetAsync(query, HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
                nextRequest = DateTimeOffset.UtcNow.AddMilliseconds(350);

                if (response.StatusCode is HttpStatusCode.NotFound)
                    return (null, "No synchronized lyrics found online", null);
                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                {
                    blockedUntil = DateTimeOffset.UtcNow + RetryAfter(response);
                    return (null, "Automatic lyrics are temporarily rate limited", null);
                }
                if (!response.IsSuccessStatusCode)
                    return (null, "Automatic lyrics are unavailable", null);
                if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json",
                    StringComparison.OrdinalIgnoreCase))
                    return (null, "Automatic lyrics returned an unsupported response", null);

                var record = await JsonSerializer.DeserializeAsync<ProviderRecord>(
                    await response.Content.ReadAsStreamAsync(cancellationToken), Json, cancellationToken);
                if (string.IsNullOrWhiteSpace(record?.SyncedLyrics))
                    return (null, "No synchronized lyrics found online", null);

                var sheet = LyricSheet.Parse(record.SyncedLyrics);
                if (!sheet.Cues.Any(cue => cue.Text.Length > 0))
                    return (null, "No synchronized lyrics found online", null);

                var status = $"Synchronized lyrics ready · {ProviderName}";
                var attribution = $"Lyrics from {ProviderName} · {ProviderUrl}";
                PutCached(cacheKey, new CachedLyrics(sheet, status, attribution,
                    DateTimeOffset.UtcNow.AddMinutes(15)));
                return (sheet, status, attribution);
            }
            finally
            {
                RequestGate.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return (null, "Automatic lyrics search cancelled", null);
        }
        catch (Exception ex)
        {
            AppLog.Write("Automatic lyrics", ex);
            return (null, "Automatic lyrics are unavailable", null);
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            BaseAddress = new Uri(ProviderUrl + "/"),
            Timeout = TimeSpan.FromSeconds(8)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "MusicScape/1.1 (https://github.com/shefferbenbarak/MusicScape)");
        return client;
    }

    private static TimeSpan RetryAfter(HttpResponseMessage response)
    {
        var retry = response.Headers.RetryAfter;
        if (retry?.Delta is { } delta)
            return delta + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 250));
        if (retry?.Date is { } date)
            return TimeSpan.FromMilliseconds(Math.Max(1000, (date - DateTimeOffset.UtcNow).TotalMilliseconds));
        return TimeSpan.FromSeconds(5);
    }

    private static bool TryGetCached(string key, out CachedLyrics cached)
    {
        lock (CacheGate)
        {
            if (MemoryCache.TryGetValue(key, out cached!) && cached.Expires > DateTimeOffset.UtcNow)
                return true;
            MemoryCache.Remove(key);
            cached = null!;
            return false;
        }
    }

    private static void PutCached(string key, CachedLyrics cached)
    {
        lock (CacheGate)
        {
            MemoryCache[key] = cached;
            if (MemoryCache.Count <= 64) return;
            foreach (var old in MemoryCache.OrderBy(entry => entry.Value.Expires).Take(MemoryCache.Count - 64).ToArray())
                MemoryCache.Remove(old.Key);
        }
    }

    private sealed record ProviderRecord(string? SyncedLyrics);
    private sealed record CachedLyrics(LyricSheet Sheet, string Status, string Attribution, DateTimeOffset Expires);
}
