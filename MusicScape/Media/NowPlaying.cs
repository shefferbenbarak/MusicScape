using System.Diagnostics;
using System.Text;
#if WINDOWS
using Windows.Media.Control;
#endif

namespace MusicScape.Media;

internal sealed record Track(
    string Title, string Artist, string Source, bool Playing, double Position, double Duration,
    long ObservedAt, double Rate)
{
    public string Key => Normalize(Artist) + "|" + Normalize(Title);
    public string Identity => Source + "|" + Key;
    public double PositionNow => EstimatePosition(Stopwatch.GetTimestamp());

    public double EstimatePosition(long timestamp)
    {
        var seconds = Position + (Playing ? Math.Max(0, Stopwatch.GetElapsedTime(ObservedAt, timestamp).TotalSeconds) * Rate : 0);
        return Math.Clamp(seconds, 0, Duration > 0 ? Duration : double.MaxValue);
    }

    public static string Normalize(string value)
    {
        var result = new StringBuilder(value.Length);
        foreach (var rune in value.Normalize(NormalizationForm.FormKC).EnumerateRunes())
            if (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is
                System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark)
                result.Append(Rune.ToUpperInvariant(rune));
        return result.ToString();
    }
}

internal sealed class NowPlaying : IDisposable
{
    private Track? latest;
    public Track? Latest => Volatile.Read(ref latest);
#if WINDOWS
    private readonly CancellationTokenSource shutdown = new();
    private readonly Task worker;

    public NowPlaying() => worker = Task.Run(() => WatchAsync(shutdown.Token));

    private async Task WatchAsync(CancellationToken token)
    {
        GlobalSystemMediaTransportControlsSessionManager? manager = null;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(token);
                    var session = manager.GetCurrentSession();
                    if (session?.GetPlaybackInfo().PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        session = manager.GetSessions().FirstOrDefault(s =>
                            s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                            ?? session;
                    }

                    Track? track = null;
                    if (session is not null)
                    {
                        var media = await session.TryGetMediaPropertiesAsync().AsTask(token);
                        var title = media?.Title?.Trim();
                        if (!string.IsNullOrWhiteSpace(title))
                        {
                            var timeline = session.GetTimelineProperties();
                            var playback = session.GetPlaybackInfo();
                            var playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                            var rate = Math.Clamp(playback.PlaybackRate ?? 1, .1, 4);
                            var duration = Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds);
                            var position = Math.Max(0, (timeline.Position - timeline.StartTime).TotalSeconds);
                            var age = (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds;
                            if (playing && age is >= 0 and < 43_200 && duration > 0 && position + age * rate < duration + 2)
                                position = Math.Min(duration, position + age * rate);
                            track = new Track(title, media?.Artist?.Trim() ?? "", session.SourceAppUserModelId,
                                playing, position, duration, Stopwatch.GetTimestamp(), rate);
                        }
                    }
                    Volatile.Write(ref latest, track);
                    await Task.Delay(450, token);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    manager = null;
                    Volatile.Write(ref latest, null);
                    AppLog.Write("Windows media session", error);
                    await Task.Delay(2000, token);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        shutdown.Cancel();
        _ = worker.ContinueWith(_ => shutdown.Dispose(), TaskScheduler.Default);
    }
#else
    public void Dispose() { }
#endif
}
