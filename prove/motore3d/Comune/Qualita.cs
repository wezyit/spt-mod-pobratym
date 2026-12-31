using System.Runtime.InteropServices;

namespace Prova;

/// <summary>How much to ask of the graphics card.</summary>
/// <param name="Bordi">Samples for each pixel, to smooth the edges.</param>
/// <param name="Salta">How many of the largest sizes of the big textures are left out: each one is a quarter of the memory.</param>
/// <param name="Scala">Of the window's pixels, how many are really drawn along each side.</param>
/// <param name="Fotogrammi">At most, each second.</param>
public sealed partial record Qualita(string Nome, int Bordi, int Ombra, int Salta, float Nitide, float Scala, int Fotogrammi)
{
    public static readonly Qualita Alta = new("Alta", 4, 2048, 0, 8, 1, 60), Media = new("Media", 2, 1024, 1, 4, 1, 60), Leggera = new("Leggera", 2, 1024, 2, 2, 0.8f, 30);
    public static readonly Qualita[] Tutte = [Alta, Media, Leggera];

    /// <summary>From the name the driver gives and the card's own memory. When in doubt, the lighter one.</summary>
    public static Qualita Per(string scheda, long? memoria)
    {
        string[] nelProcessore = ["Intel", "Radeon(TM) Graphics", "Radeon Graphics", "Vega", "llvmpipe", "SwiftShader", "Basic Render"];
        const long giga = 1L << 30;
        if (!scheda.Contains("Arc(TM) A", StringComparison.OrdinalIgnoreCase) && !scheda.Contains("Arc(TM) B", StringComparison.OrdinalIgnoreCase) && nelProcessore.Any(n => scheda.Contains(n, StringComparison.OrdinalIgnoreCase)))
        {
            return Leggera;
        }

        return memoria switch { null => Media, < 5 * giga => Leggera, < 10 * giga => Media, _ => Alta };
    }

    /// <summary>The memory of the card that is drawing. Null when Windows doesn't say.</summary>
    public static unsafe long? Memoria(string scheda)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        // DXGI by hand: the third call of the factory lists the cards (EnumAdapters1 is the 12th entry), GetDesc1 describes one (10th)
        var quale = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        if (CreateDXGIFactory1(&quale, out var fabbrica) < 0)
        {
            return null;
        }

        long? trovata = null;
        for (uint i = 0; trovata is null; i++)
        {
            nint una;
            if (((delegate* unmanaged<nint, uint, nint*, int>)(*(nint**)fabbrica)[12])(fabbrica, i, &una) < 0)
            {
                break;
            }

            Descritta d;
            if (((delegate* unmanaged<nint, Descritta*, int>)(*(nint**)una)[10])(una, &d) >= 0 && new string(d.Nome) is { Length: > 0 } nome && scheda.Contains(nome.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                trovata = (long)d.Sua;
            }

            Marshal.Release(una);
        }

        Marshal.Release(fabbrica);
        return trovata;
    }

    // DXGI_ADAPTER_DESC1
    private unsafe struct Descritta
    {
        public fixed char Nome[128];
        public uint Casa, Modello, Sotto, Revisione;
        public nuint Sua, Riservata, Condivisa;
        public long Codice;
        public uint Segni;
    }

    [LibraryImport("dxgi")]
    private static unsafe partial int CreateDXGIFactory1(Guid* quale, out nint fabbrica);
}
