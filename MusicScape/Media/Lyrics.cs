using System.Globalization;
using System.Text.RegularExpressions;

namespace MusicScape.Media;

internal sealed record LyricCue(double Time, string Text, int Index);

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
                string.Join('\n', group.Select(entry => entry.Text).Where(text => text.Length > 0).Distinct()), index))
            .ToArray());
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
    private string? directory, linkedPath;
    private Task<LyricsResult>? pending;
    private LyricsResult? result;
    public string Status => pending is not null ? "Looking for synchronized lyrics"
        : result?.Status ?? "Waiting for a track";
    public LyricSheet? Sheet => result?.Sheet;

    public void Update(Track? current, Settings settings)
    {
        var path = current is null ? null : settings.LinkedLyrics.GetValueOrDefault(current.Key);
        var folder = settings.ShowLyrics ? settings.LyricsDirectory : null;
        if (track?.Key != current?.Key || directory != folder || linkedPath != path)
        {
            track = current;
            directory = folder;
            linkedPath = path;
            pending = null;
            result = null;
            if (current is not null && settings.ShowLyrics && (folder is not null || path is not null))
                pending = Task.Run(() => Load(current, folder, path));
        }
        if (!settings.ShowLyrics)
        {
            pending = null;
            result = null;
            track = null;
            return;
        }
        if (pending is { IsCompletedSuccessfully: true })
        {
            result = pending.Result;
            pending = null;
        }
        else if (pending is { IsFaulted: true })
        {
            AppLog.Write("Reading lyrics", pending.Exception!);
            result = new LyricsResult(null, "Could not read synchronized lyrics");
            pending = null;
        }
    }

    public void Refresh() => track = null;

    private static LyricsResult Load(Track track, string? folder, string? path)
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

    private sealed record LyricsResult(LyricSheet? Sheet, string Status);
}
