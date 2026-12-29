using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Pobratym.Client.Voice;

/// <summary>Reads a mono 16-bit WAV while it is still arriving.</summary>
public sealed class WavReader
{
    private byte[] _rest = [];

    /// <summary>0 until the header has been read.</summary>
    public int SampleRate { get; private set; }

    /// <summary>True when it is some other kind of data.</summary>
    public bool IsWrong { get; private set; }

    /// <summary>The samples completed by these bytes: none while the header is still incomplete.</summary>
    public short[] Push(ReadOnlySpan<byte> bytes)
    {
        if (IsWrong)
        {
            return [];
        }

        byte[] all = [.. _rest, .. bytes];
        var at = 0;
        if (SampleRate == 0 && !ReadHeader(all, out at))
        {
            _rest = all;
            return [];
        }

        var end = at + (all.Length - at) / 2 * 2;
        _rest = all[end..];
        return MemoryMarshal.Cast<byte, short>(all.AsSpan(at, end - at)).ToArray();
    }

    private bool ReadHeader(ReadOnlySpan<byte> wav, out int data)
    {
        data = 0;
        if (wav.Length < 12)
        {
            return false;
        }

        IsWrong = !wav[..4].SequenceEqual("RIFF"u8) || !wav[8..12].SequenceEqual("WAVE"u8);
        var rate = 0;
        for (var at = 12; !IsWrong && at + 8 <= wav.Length;)
        {
            if (wav.Slice(at, 4).SequenceEqual("data"u8))
            {
                IsWrong = rate <= 0;
                SampleRate = rate;
                data = at + 8;
                return !IsWrong;
            }

            var size = BinaryPrimitives.ReadUInt32LittleEndian(wav[(at + 4)..]);
            if (at + 8L + size > wav.Length)
            {
                return false;
            }

            var chunk = wav.Slice(at + 8, (int)size);
            if (wav.Slice(at, 4).SequenceEqual("fmt "u8) && size >= 16)
            {
                IsWrong = BinaryPrimitives.ReadInt16LittleEndian(chunk) != 1
                    || BinaryPrimitives.ReadInt16LittleEndian(chunk[2..]) != 1
                    || BinaryPrimitives.ReadInt16LittleEndian(chunk[14..]) != 16;
                rate = BinaryPrimitives.ReadInt32LittleEndian(chunk[4..]);
            }

            at += 8 + (int)size + (int)(size % 2);
        }

        return false;
    }
}
