using System.Buffers.Binary;

namespace MusicScape.Audio;

internal readonly record struct PcmFormat(int Channels, int SampleRate, int BlockAlign, int Bits, bool FloatingPoint)
{
    public bool IsSupported => Channels is > 0 and <= 64 && SampleRate is >= 8000 and <= 384000
        && BlockAlign >= Channels * (Bits / 8)
        && (FloatingPoint ? Bits == 32 : Bits is 16 or 24 or 32);

    public void Analyze(ReadOnlySpan<byte> buffer, MusicAnalyzer analyzer)
    {
        var sampleBytes = Bits / 8;
        for (var index = 0; index + BlockAlign <= buffer.Length; index += BlockAlign)
        {
            var frame = buffer.Slice(index, BlockAlign);
            float average = 0, strongest = 0;
            for (var channel = 0; channel < Channels; channel++)
            {
                var bytes = frame[(channel * sampleBytes)..];
                var sample = FloatingPoint
                    ? BinaryPrimitives.ReadSingleLittleEndian(bytes)
                    : Bits switch
                    {
                        16 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
                        24 => ((bytes[0] | (bytes[1] << 8) | (bytes[2] << 16)) << 8) / 2147483648f,
                        _ => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f
                    };
                if (!float.IsFinite(sample)) continue;
                average += sample / Channels;
                if (Math.Abs(sample) > Math.Abs(strongest)) strongest = sample;
            }
            // Preserve energy from surround channels and out-of-phase stereo mixes.
            analyzer.Push(Math.Abs(average) >= Math.Abs(strongest) * .25 ? average : strongest * .55f);
        }
    }
}
