using System.Diagnostics;

namespace MusicScape.Audio;

internal sealed record AudioFrame(
    double Bass, double Mid, double Treble, double Intensity,
    double Brightness, double Kick, double Snare, double Hat, double Transient,
    double RhythmDensity, double Fill, double Breakdown, double Tempo,
    long Beat, long Transition, long CapturedAt)
{
    public static readonly AudioFrame Silence = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    public bool IsRecent => CapturedAt != 0 && Stopwatch.GetElapsedTime(CapturedAt).TotalSeconds < .45;
}

internal sealed class MusicAnalyzer
{
    private const int Size = 2048;
    private const int Hop = 512;
    private static readonly double[] BandLimits = [32, 84, 175, 360, 750, 1500, 3300, 7000, 16000];

    private readonly double[] samples = new double[Size];
    private readonly double[] window = new double[Size];
    private readonly double[] real = new double[Size];
    private readonly double[] imag = new double[Size];
    private readonly double[] cosine = new double[Size / 2];
    private readonly double[] sine = new double[Size / 2];
    private readonly int[] reversed = new int[Size];
    private readonly double[] lastBands = new double[BandLimits.Length - 1];
    private readonly double[] beatIntervals = new double[8];
    private readonly int[] bandBins = new int[BandLimits.Length];

    private AudioFrame frame = AudioFrame.Silence;
    private int cursor, pending, intervalCount, intervalCursor;
    private long position, lastBeatSample, lastTransitionSample, audibleSamples, beats, transitions;
    private double bass, mids, treble, volume, brightness, peak, tempo;
    private double kick, snare, hat, transient, rhythmDensity, fill, breakdown;
    private double onsetMean, onsetDeviation, previousNovelty, slowVolume, slowColor, transitionEnergy;

    public MusicAnalyzer(int sampleRate)
    {
        SampleRate = sampleRate;
        for (var i = 0; i < Size; i++)
        {
            var source = i;
            for (var bit = 1; bit < Size; bit <<= 1)
            {
                reversed[i] = (reversed[i] << 1) | (source & 1);
                source >>= 1;
            }
            window[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / (Size - 1));
        }

        for (var i = 0; i < Size / 2; i++)
        {
            cosine[i] = Math.Cos(-2 * Math.PI * i / Size);
            sine[i] = Math.Sin(-2 * Math.PI * i / Size);
        }

        for (var i = 0; i < bandBins.Length; i++)
            bandBins[i] = Math.Clamp((int)Math.Ceiling(BandLimits[i] * Size / sampleRate), 1, Size / 2);
    }

    public int SampleRate { get; }
    public AudioFrame Latest => Volatile.Read(ref frame);

    public void Push(float sample)
    {
        samples[cursor] = float.IsFinite(sample) ? Math.Clamp(sample, -1, 1) : 0;
        cursor = (cursor + 1) & (Size - 1);
        position++;
        if (++pending < Hop) return;
        pending = 0;
        if (position >= Size) Analyze();
    }

    private void Analyze()
    {
        double square = 0;
        for (var i = 0; i < Size; i++)
        {
            var value = samples[(cursor + i) & (Size - 1)];
            square += value * value;
            real[reversed[i]] = value * window[i];
            imag[reversed[i]] = 0;
        }

        for (var length = 2; length <= Size; length <<= 1)
        {
            var half = length / 2;
            var stride = Size / length;
            for (var start = 0; start < Size; start += length)
            {
                for (var j = 0; j < half; j++)
                {
                    var left = start + j;
                    var right = left + half;
                    var twiddle = j * stride;
                    var r = real[right] * cosine[twiddle] - imag[right] * sine[twiddle];
                    var im = real[right] * sine[twiddle] + imag[right] * cosine[twiddle];
                    real[right] = real[left] - r;
                    imag[right] = imag[left] - im;
                    real[left] += r;
                    imag[left] += im;
                }
            }
        }

        Span<double> energy = stackalloc double[BandLimits.Length - 1];
        double novelty = 0, lowNovelty = 0;
        double kickRise = 0, snareRise = 0, hatRise = 0;
        for (var i = 0; i < energy.Length; i++)
        {
            var sum = 0.0;
            for (var bin = bandBins[i]; bin < bandBins[i + 1]; bin++)
                sum += real[bin] * real[bin] + imag[bin] * imag[bin];
            energy[i] = Math.Sqrt(sum) * (4.6 / Size);
            var value = Math.Log(1 + 64 * energy[i]);
            var rise = Math.Max(0, value - lastBands[i]);
            novelty += rise * (i < 2 ? 1.65 : 1);
            if (i < 2) lowNovelty += rise;
            if (i <= 1) kickRise += rise * (i == 0 ? 1.25 : .85);
            else if (i <= 4) snareRise += rise * (i == 3 ? 1.15 : .82);
            else hatRise += rise * (i == 6 ? 1.15 : .92);
            lastBands[i] = value;
        }

        var rms = Math.Sqrt(square / Size);
        var dt = (double)Hop / SampleRate;
        peak = Math.Max(rms, peak * Math.Exp(-dt / 3.6));
        var alive = rms >= .0012;
        var gain = 1 / Math.Max(.036, peak);
        var drive = alive ? Saturate(Math.Pow(rms * gain, .62) * .88) : 0;
        var sumEnergy = energy[0] + energy[1] + energy[2] + energy[3] + energy[4] + energy[5] + energy[6] + energy[7];
        var color = sumEnergy > .003
            ? (energy[2] * .17 + energy[3] * .27 + energy[4] * .42 + energy[5] * .64 + energy[6] * .84 + energy[7]) / sumEnergy
            : brightness;
        bass = Follow(bass, alive ? Saturate((energy[0] + energy[1] + energy[2] * .32) * gain * .81) : 0, dt, .04, .21);
        mids = Follow(mids, alive ? Saturate((energy[2] + energy[3] + energy[4]) * gain * .95) : 0, dt, .05, .26);
        treble = Follow(treble, alive ? Saturate((energy[5] + energy[6] + energy[7]) * gain * 1.35) : 0, dt, .035, .24);
        volume = Follow(volume, drive, dt, .09, .29);
        brightness = Follow(brightness, color, dt, .65, .9);

        // These are intentionally lightweight spectral estimates rather than a claim of
        // stem separation. They provide useful musical events for visuals while remaining
        // safe for arbitrary loopback audio and inexpensive at the display frame rate.
        var kickTarget = alive ? Saturate(kickRise * 2.35 + Math.Max(0, energy[0] - lastBands[0]) * .2) : 0;
        var snareTarget = alive ? Saturate(snareRise * 1.85) : 0;
        var hatTarget = alive ? Saturate(hatRise * 2.05) : 0;
        var transientTarget = Saturate(novelty * 1.32 + Math.Max(kickTarget, Math.Max(snareTarget, hatTarget)) * .18);
        var densityTarget = alive ? Saturate((novelty * .74 + kickTarget * .34 + snareTarget * .28 + hatTarget * .24) * 1.18) : 0;
        var fillTarget = alive ? Saturate((snareTarget * .48 + hatTarget * .65 + novelty * .48) * (1.05 + treble * .35)) : 0;
        var breakdownTarget = alive
            ? Saturate((1 - volume) * .72 + (1 - densityTarget) * .35 - transientTarget * .38)
            : 1;
        kick = Follow(kick, kickTarget, dt, .024, .16);
        snare = Follow(snare, snareTarget, dt, .028, .18);
        hat = Follow(hat, hatTarget, dt, .018, .13);
        transient = Follow(transient, transientTarget, dt, .022, .18);
        rhythmDensity = Follow(rhythmDensity, densityTarget, dt, .20, .72);
        fill = Follow(fill, fillTarget, dt, .16, .60);
        breakdown = Follow(breakdown, breakdownTarget, dt, .62, .20);

        var onsetThreshold = Math.Max(.13, onsetMean + onsetDeviation * 2.3 + .058);
        if (alive && novelty > onsetThreshold && novelty > previousNovelty * 1.11
            && (lowNovelty > .075 || novelty > onsetThreshold * 1.7)
            && position - lastBeatSample >= SampleRate * .24)
        {
            RegisterBeat();
        }
        onsetDeviation = Follow(onsetDeviation, Math.Abs(novelty - onsetMean), dt, .85, .9);
        onsetMean = Follow(onsetMean, novelty, dt, .95, 1.35);
        previousNovelty = novelty;

        var contrast = Math.Abs(volume - slowVolume) + Math.Abs(brightness - slowColor) * .72;
        transitionEnergy = Follow(transitionEnergy, contrast, dt, .42, .15);
        if (audibleSamples >= SampleRate * 2 && transitionEnergy > .227
            && position - lastTransitionSample > SampleRate * 4.2)
        {
            transitions++;
            lastTransitionSample = position;
            transitionEnergy *= .48;
        }
        slowVolume = Follow(slowVolume, volume, dt, 2.5, 2.5);
        slowColor = Follow(slowColor, brightness, dt, 2.8, 2.8);
        audibleSamples = alive ? audibleSamples + Hop : Math.Max(0, audibleSamples - Hop * 2);

        Volatile.Write(ref frame, new AudioFrame(bass, mids, treble, volume, brightness,
            kick, snare, hat, transient, rhythmDensity, fill, breakdown,
            position - lastBeatSample < SampleRate * 5 ? tempo : 0, beats, transitions, Stopwatch.GetTimestamp()));
    }

    private void RegisterBeat()
    {
        beats++;
        var seconds = (double)(position - lastBeatSample) / SampleRate;
        if (lastBeatSample != 0 && seconds is >= .25 and <= 1.15)
        {
            beatIntervals[intervalCursor] = seconds;
            intervalCursor = (intervalCursor + 1) % beatIntervals.Length;
            intervalCount = Math.Min(intervalCount + 1, beatIntervals.Length);
            Span<double> sorted = stackalloc double[beatIntervals.Length];
            var valid = sorted[..intervalCount];
            beatIntervals.AsSpan(0, intervalCount).CopyTo(valid);
            valid.Sort();
            if (intervalCount >= 3)
            {
                var bpm = 60 / valid[intervalCount / 2];
                tempo = bpm < 75 ? bpm * 2 : bpm;
            }
        }
        else if (seconds > 1.7)
        {
            intervalCount = intervalCursor = 0;
            tempo = 0;
        }
        lastBeatSample = position;
    }

    private static double Saturate(double value) => Math.Clamp(value, 0, 1);
    private static double Follow(double current, double target, double dt, double attack, double release) =>
        current + (target - current) * (1 - Math.Exp(-dt / (target > current ? attack : release)));
}
