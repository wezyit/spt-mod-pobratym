using System.Runtime.InteropServices;

namespace Pobratym.Client.Voice;

/// <summary>
/// Records from the default Windows microphone. It goes straight to Windows instead of Unity's Microphone class,
/// which the game already uses for its own voice chat. The device is open only between Start and Stop.
/// </summary>
public sealed class Microphone(Action<short[]> onChunk, Action<string> onError)
{
    private const int ChunkSamples = Wav.SampleRate / 10;
    private const int BufferCount = 4;
    private const int WaveMapper = -1;
    private const uint HeaderDone = 1;
    private volatile bool _running;
    private Thread? _thread;

    public bool IsRunning => _running;

    public void Start()
    {
        // A previous recording may still be closing the device
        if (_running || _thread is { IsAlive: true })
        {
            return;
        }

        _running = true;
        _thread = new Thread(Record) { IsBackground = true, Name = "Pobratym microphone" };
        _thread.Start();
    }

    public void Stop() => _running = false;

    private void Record()
    {
        var device = IntPtr.Zero;
        var headerSize = Marshal.SizeOf<WaveHeader>();
        var headers = new IntPtr[BufferCount];
        var buffers = new IntPtr[BufferCount];
        try
        {
            var format = new WaveFormat
            {
                FormatTag = 1, Channels = 1, SamplesPerSec = Wav.SampleRate, AvgBytesPerSec = Wav.SampleRate * 2, BlockAlign = 2, BitsPerSample = 16,
            };
            Check(waveInOpen(out device, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0));
            for (var i = 0; i < BufferCount; i++)
            {
                buffers[i] = Marshal.AllocHGlobal(ChunkSamples * 2);
                headers[i] = Marshal.AllocHGlobal(headerSize);
                Marshal.StructureToPtr(new WaveHeader { Data = buffers[i], BufferLength = ChunkSamples * 2 }, headers[i], false);
                Check(waveInPrepareHeader(device, headers[i], headerSize));
                Check(waveInAddBuffer(device, headers[i], headerSize));
            }

            Check(waveInStart(device));
            for (var next = 0; ;)
            {
                var header = Marshal.PtrToStructure<WaveHeader>(headers[next]);
                if ((header.Flags & HeaderDone) == 0)
                {
                    // Once stopped, the chunk being filled still holds the end of the last word
                    if (!_running)
                    {
                        waveInStop(device);
                        header = Marshal.PtrToStructure<WaveHeader>(headers[next]);
                        Deliver(header);
                        break;
                    }

                    Thread.Sleep(10);
                    continue;
                }

                Deliver(header);
                if (!_running)
                {
                    break;
                }

                Check(waveInAddBuffer(device, headers[next], headerSize));
                next = (next + 1) % BufferCount;
            }
        }
        catch (Exception e)
        {
            onError(e.Message);
        }
        finally
        {
            _running = false;
            if (device != IntPtr.Zero)
            {
                // Reset hands every buffer back, so that they can be freed
                waveInReset(device);
                foreach (var header in headers.Where(h => h != IntPtr.Zero))
                {
                    waveInUnprepareHeader(device, header, headerSize);
                }

                waveInClose(device);
            }

            foreach (var memory in headers.Concat(buffers).Where(m => m != IntPtr.Zero))
            {
                Marshal.FreeHGlobal(memory);
            }

            onChunk([]);
        }
    }

    private void Deliver(WaveHeader header)
    {
        if (header.BytesRecorded < 2)
        {
            return;
        }

        var samples = new short[header.BytesRecorded / 2];
        Marshal.Copy(header.Data, samples, 0, samples.Length);
        onChunk(samples);
    }

    private static void Check(int result)
    {
        if (result != 0)
        {
            throw new InvalidOperationException(result switch
            {
                2 or 6 => "Nessun microfono trovato in Windows.",
                4 => "Il microfono è già in uso.",
                _ => $"Windows non apre il microfono (errore {result}).",
            });
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public short FormatTag;
        public short Channels;
        public int SamplesPerSec;
        public int AvgBytesPerSec;
        public short BlockAlign;
        public short BitsPerSample;
        public short ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public int BufferLength;
        public int BytesRecorded;
        public IntPtr User;
        public uint Flags;
        public int Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveInOpen(out IntPtr device, int id, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);

    [DllImport("winmm.dll")]
    private static extern int waveInPrepareHeader(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveInUnprepareHeader(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveInAddBuffer(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveInStart(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern int waveInStop(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern int waveInReset(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern int waveInClose(IntPtr device);
}
