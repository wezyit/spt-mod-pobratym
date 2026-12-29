using System.Buffers.Binary;

namespace Pobratym;

internal static class WavFile
{
    /// <summary>Makes a mono 16-bit WAV.</summary>
    public static byte[] Write(float[] samples, int sampleRate)
    {
        const int header = 44;
        var wav = new byte[header + samples.Length * 2];
        var bytes = wav.AsSpan();
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[4..], wav.Length - 8);
        "WAVEfmt "u8.CopyTo(bytes[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[20..], 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(bytes[22..], 1); // mono
        BinaryPrimitives.WriteInt32LittleEndian(bytes[24..], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[28..], sampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[34..], 16);
        "data"u8.CopyTo(bytes[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[40..], samples.Length * 2);
        for (var i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes[(header + i * 2)..], (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue));
        }

        return wav;
    }
}
