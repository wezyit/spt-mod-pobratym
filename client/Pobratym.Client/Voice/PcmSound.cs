using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Pobratym.Client.Voice;

/// <summary>Speech as it comes from the server: a mono 16-bit WAV.</summary>
public sealed record PcmSound(short[] Samples, int SampleRate)
{
    /// <summary>What made it.</summary>
    public string Engine { get; init; } = Spoken.Local;

    /// <summary>Null when it is anything else.</summary>
    public static PcmSound? Decode(ReadOnlySpan<byte> wav)
    {
        if (wav.Length < 12 || !wav[..4].SequenceEqual("RIFF"u8) || !wav[8..12].SequenceEqual("WAVE"u8))
        {
            return null;
        }

        var rate = 0;
        for (var at = 12; at + 8 <= wav.Length;)
        {
            var name = wav.Slice(at, 4);
            // Whoever writes the file while still speaking doesn't know its length and declares a huge one
            var size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(wav[(at + 4)..]), (uint)(wav.Length - at - 8));
            var chunk = wav.Slice(at + 8, size);
            if (name.SequenceEqual("fmt "u8) && size >= 16)
            {
                if (BinaryPrimitives.ReadInt16LittleEndian(chunk) != 1
                    || BinaryPrimitives.ReadInt16LittleEndian(chunk[2..]) != 1
                    || BinaryPrimitives.ReadInt16LittleEndian(chunk[14..]) != 16)
                {
                    return null;
                }

                rate = BinaryPrimitives.ReadInt32LittleEndian(chunk[4..]);
            }
            else if (name.SequenceEqual("data"u8))
            {
                var samples = MemoryMarshal.Cast<byte, short>(chunk[..(size / 2 * 2)]).ToArray();
                return rate > 0 && samples.Length > 0 ? new PcmSound(samples, rate) : null;
            }

            at += 8 + size + size % 2;
        }

        return null;
    }
}
