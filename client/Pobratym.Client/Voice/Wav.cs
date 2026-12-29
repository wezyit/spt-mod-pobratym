using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Pobratym.Client.Voice;

/// <summary>Mono 16-bit: at 16 kHz it is what speech recognition expects.</summary>
public static class Wav
{
    public const int SampleRate = 16000;

    public static byte[] Encode(ReadOnlySpan<short> samples, int sampleRate = SampleRate)
    {
        var data = MemoryMarshal.AsBytes(samples);
        var wav = new byte[44 + data.Length];
        "RIFF"u8.CopyTo(wav);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), 36 + data.Length);
        "WAVEfmt "u8.CopyTo(wav.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28), sampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34), 16);
        "data"u8.CopyTo(wav.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40), data.Length);
        data.CopyTo(wav.AsSpan(44));
        return wav;
    }

    /// <summary>0 (silence) to 1.</summary>
    public static float Loudness(ReadOnlySpan<short> samples)
    {
        if (samples.IsEmpty)
        {
            return 0f;
        }

        double sum = 0;
        foreach (var sample in samples)
        {
            sum += (double)sample * sample;
        }

        return (float)(Math.Sqrt(sum / samples.Length) / short.MaxValue);
    }
}
