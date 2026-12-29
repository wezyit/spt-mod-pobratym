using System.Buffers.Binary;

namespace Pobratym;

public static class WavFile
{
    private const int HeaderLength = 44;

    /// <summary>Makes a mono 16-bit WAV.</summary>
    public static byte[] Write(float[] samples, int sampleRate)
    {
        var wav = new byte[HeaderLength + samples.Length * 2];
        WriteHeader(wav, sampleRate, (uint)samples.Length * 2);
        WriteSamples(wav.AsSpan(HeaderLength), samples);
        return wav;
    }

    /// <summary>The beginning of a WAV whose length is not known yet: <see cref="Samples"/> follow until the end.</summary>
    public static byte[] OpenHeader(int sampleRate)
    {
        var header = new byte[HeaderLength];
        WriteHeader(header, sampleRate, null);
        return header;
    }

    public static byte[] Samples(float[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        WriteSamples(bytes, samples);
        return bytes;
    }

    private static void WriteHeader(Span<byte> bytes, int sampleRate, uint? length)
    {
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[4..], length + HeaderLength - 8 ?? uint.MaxValue);
        "WAVEfmt "u8.CopyTo(bytes[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[20..], 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(bytes[22..], 1); // mono
        BinaryPrimitives.WriteInt32LittleEndian(bytes[24..], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[28..], sampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[34..], 16);
        "data"u8.CopyTo(bytes[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[40..], length ?? uint.MaxValue);
    }

    private static void WriteSamples(Span<byte> bytes, float[] samples)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes[(i * 2)..], (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue));
        }
    }
}
