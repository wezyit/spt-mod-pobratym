using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Prova;

/// <summary>What this program costs the PC. Video memory and card use come from Windows' own counters, the ones of Task Manager.</summary>
public sealed partial class Misure : IDisposable
{
    private readonly Process _io = Process.GetCurrentProcess();
    private readonly nint _domanda, _video, _scheda, _tutti;
    private TimeSpan _cpu;
    private long _quando = Stopwatch.GetTimestamp();

    public readonly record struct Lettura(double Memoria, double Privata, double? Video, double? Scheda, double? SchedaTutti, double Cpu)
    {
        public static string Mb(double? v) => v is { } n ? $"{n / 1048576:0} MB" : "n.d.";
        public static string Per(double? v) => v is { } n ? $"{n:0.0} %" : "n.d.";
    }

    public Misure()
    {
        _cpu = _io.TotalProcessorTime;
        if (OperatingSystem.IsWindows() && PdhOpenQueryW(null, 0, out _domanda) == 0)
        {
            // English names, so that it works on a Windows in any language
            _ = PdhAddEnglishCounterW(_domanda, $@"\GPU Process Memory(pid_{Environment.ProcessId}_*)\Dedicated Usage", 0, out _video);
            _ = PdhAddEnglishCounterW(_domanda, $@"\GPU Engine(pid_{Environment.ProcessId}_*)\Utilization Percentage", 0, out _scheda);
            _ = PdhAddEnglishCounterW(_domanda, @"\GPU Engine(*engtype_3D)\Utilization Percentage", 0, out _tutti);
            _ = PdhCollectQueryData(_domanda);
        }
    }

    public Lettura Leggi()
    {
        _io.Refresh();
        var ora = Stopwatch.GetTimestamp();
        var cpu = _io.TotalProcessorTime;
        var uso = (cpu - _cpu) / Stopwatch.GetElapsedTime(_quando, ora) / Environment.ProcessorCount * 100;
        (_cpu, _quando) = (cpu, ora);
        if (_domanda != 0)
        {
            _ = PdhCollectQueryData(_domanda);
        }

        return new(_io.WorkingSet64, _io.PrivateMemorySize64, Somma(_video), Somma(_scheda), Somma(_tutti), uso);
    }

    private static unsafe double? Somma(nint contatore)
    {
        const uint numero = 0x200, piuDati = 0x800007D2;
        uint lungo = 0;
        if (contatore == 0 || PdhGetFormattedCounterArrayW(contatore, numero, ref lungo, out _, null) != piuDati)
        {
            return null;
        }

        var dati = new byte[lungo];
        fixed (byte* p = dati)
        {
            if (PdhGetFormattedCounterArrayW(contatore, numero, ref lungo, out var quanti, p) != 0)
            {
                return null;
            }

            // Each entry: pointer to the name, status, value
            double totale = 0;
            for (var i = 0; i < quanti; i++)
            {
                totale += *(int*)(p + i * 24 + 8) is 0 or 1 ? *(double*)(p + i * 24 + 16) : 0;
            }

            return totale;
        }
    }

    public void Dispose()
    {
        if (_domanda != 0)
        {
            _ = PdhCloseQuery(_domanda);
        }

        _io.Dispose();
    }

    [LibraryImport("pdh", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhOpenQueryW(string? fonte, nint dati, out nint domanda);
    [LibraryImport("pdh", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounterW(nint domanda, string percorso, nint dati, out nint contatore);
    [LibraryImport("pdh")]
    private static partial uint PdhCollectQueryData(nint domanda);
    [LibraryImport("pdh")]
    private static unsafe partial uint PdhGetFormattedCounterArrayW(nint contatore, uint formato, ref uint lungo, out uint quanti, byte* dati);
    [LibraryImport("pdh")]
    private static partial uint PdhCloseQuery(nint domanda);
}
