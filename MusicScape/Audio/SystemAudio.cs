#if WINDOWS
using NAudio.CoreAudioApi;
using NAudio.Wave;
#endif

namespace MusicScape.Audio;

internal sealed class SystemAudio : IDisposable
{
    private MusicAnalyzer? analyzer;
    private string status = "Visuals are off";
    public AudioFrame Latest => Volatile.Read(ref analyzer)?.Latest ?? AudioFrame.Silence;
    public string Status => Volatile.Read(ref status);
#if WINDOWS
    private static readonly Guid FloatFormat = new("00000003-0000-0010-8000-00aa00389b71");
    private readonly CancellationTokenSource shutdown = new();
    private readonly Task worker;
    private volatile bool enabled;

    public SystemAudio() => worker = Task.Run(() => CaptureAsync(shutdown.Token));
    public void Enable(bool value) => enabled = value;

    private async Task CaptureAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (!enabled)
                {
                    Volatile.Write(ref status, "Visuals are off");
                    await Task.Delay(125, token);
                    continue;
                }

                try
                {
                    using var devices = new MMDeviceEnumerator();
                    using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                    using var capture = new WasapiLoopbackCapture(device);
                    var wave = capture.WaveFormat;
                    var format = new PcmFormat(wave.Channels, wave.SampleRate, wave.BlockAlign, wave.BitsPerSample,
                        wave.Encoding == WaveFormatEncoding.IeeeFloat ||
                        wave is WaveFormatExtensible extended && extended.SubFormat == FloatFormat);
                    if (!format.IsSupported)
                        throw new NotSupportedException("The selected output audio format is unsupported.");

                    var current = new MusicAnalyzer(format.SampleRate);
                    var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    capture.DataAvailable += (_, args) =>
                        format.Analyze(args.Buffer.AsSpan(0, args.BytesRecorded), current);
                    capture.RecordingStopped += (_, _) => stopped.TrySetResult();
                    capture.StartRecording();
                    Volatile.Write(ref analyzer, current);
                    Volatile.Write(ref status, "Listening to " + device.FriendlyName);
                    var endpointId = device.ID;
                    try
                    {
                        var checks = 0;
                        while (enabled && !stopped.Task.IsCompleted && !token.IsCancellationRequested)
                        {
                            await Task.WhenAny(stopped.Task, Task.Delay(150, token));
                            if (++checks % 10 != 0) continue;
                            using var latest = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                            if (latest.ID != endpointId) break;
                        }
                    }
                    finally
                    {
                        if (!stopped.Task.IsCompleted)
                        {
                            capture.StopRecording();
                            await Task.WhenAny(stopped.Task, Task.Delay(250));
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    AppLog.Write("Audio input", ex);
                    Volatile.Write(ref status, "Waiting for a Windows playback device");
                    await Task.Delay(1200, token);
                }
                finally
                {
                    Volatile.Write(ref analyzer, null);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        shutdown.Cancel();
        try { worker.Wait(TimeSpan.FromMilliseconds(550)); }
        catch (AggregateException ex) { AppLog.Write("Stopping audio", ex); }
        if (worker.IsCompleted) shutdown.Dispose();
    }
#else
    public void Enable(bool value) => Volatile.Write(ref status, value ? "Windows audio is unavailable in this preview" : "Visuals are off");
    public void Dispose() { }
#endif
}
