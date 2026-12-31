using System.Runtime.InteropServices;
using Pobratym.Models;

namespace Prova;

/// <summary>The sounds of the weapon, read from the user's copy of the game and kept in memory. Windows mixes them.</summary>
public sealed partial class Suoni : IDisposable
{
    private const int Voci = 12;
    private readonly Dictionary<string, Suono[]> _suoni = [];
    private readonly nint[] _uscite = new nint[Voci];
    private readonly (nint Testa, nint Dati)[] _in = new (nint, nint)[Voci];
    private readonly Lock _chiave = new();
    private int _prossima;
    private bool _pronti;
    private volatile bool _chiuso;

    public bool Silenzio { get; set; }
    public int Letti => _suoni.Values.Sum(s => s.Length);

    // Names of the game's own sounds, by what happens on the bench
    private static readonly (string Cosa, string Pacco, string[] Nomi)[] Dove =
    [
        ("sparo", "assets/content/audio/banks/m4a1.bundle", ["m4a1_outdoor_close_onseshot_01", "m4a1_outdoor_close_onseshot_02", "m4a1_outdoor_close_onseshot_03", "m4a1_outdoor_close_onseshot_04"]),
        ("sparo silenziato", "assets/content/audio/banks/m4a1.bundle", ["m4a1_outdoor_silenced_close_onseshot_01", "m4a1_outdoor_silenced_close_onseshot_02", "m4a1_outdoor_silenced_close_onseshot_03", "m4a1_outdoor_silenced_close_onseshot_04"]),
        ("leva indietro", "assets/content/audio/weapons/generic", ["weap_bolt_handle_out"]),
        ("strappo", "assets/content/audio/weapons/generic", ["weap_bolt_handle_in"]),
        ("otturatore avanti", "assets/content/audio/weapons/generic", ["weap_bolt_in_fast"]),
        ("fermo", "assets/content/audio/weapons/generic", ["weap_bolt_catch"]),
        ("rilascio", "assets/content/audio/weapons/generic", ["weap_bolt_catch_button"]),
        ("a vuoto", "assets/content/audio/weapons/generic", ["weap_trigger_empty"]),
        ("inceppato", "assets/content/audio/weapons/generic", ["weap_bolt_catch"]),
        ("selettore", "assets/content/audio/weapons/generic", ["weap_fireselctor"]),
        ("calcio", "assets/content/audio/weapons/generic", ["weap_magrelease_button"]),
        ("bipiede apre", "assets/content/weapons/animated_mods/bipods/bipod_all_harris_hbr.bundle", ["bipod_rpd_unfold_1", "bipod_rpd_unfold_2", "bipod_rpd_unfold_3"]),
        ("bipiede chiude", "assets/content/weapons/animated_mods/bipods/bipod_all_harris_hbr.bundle", ["bipod_rpd_fold_1", "bipod_rpd_fold_2", "bipod_rpd_fold_3"]),
        ("sgancio", "assets/content/audio/weapons/generic", ["weap_magrelease_button"]),
        ("caricatore via", "assets/content/audio/weapons/generic", ["weap_magout_plastic"]),
        ("caricatore dentro", "assets/content/audio/weapons/generic", ["weap_magin_plastic"]),
        ("tap", "assets/content/audio/weapons/generic", ["weap_magin_plastic"]),
        ("botta", "assets/content/audio/weapons/generic", ["weap_bolt_catch"]),
        ("togli", "assets/content/audio/weapons/generic", ["weap_round_out"]),
        ("bossolo", "assets/content/audio/prefabs/shells/weaponsounds.bundle", ["556mm_shell_plastic1", "556mm_shell_plastic2", "556mm_shell_plastic3", "556mm_shell_plastic4", "556mm_shell_plastic5"]),
    ];

    public void Leggi(string spt)
    {
        lock (_chiave)
        {
            if (_pronti)
            {
                return;
            }

            var gioco = new Gioco(new GameFiles(spt));
            foreach (var pacco in Dove.GroupBy(d => d.Pacco))
            {
                try
                {
                    var letti = gioco.Suoni(pacco.Key, pacco.SelectMany(p => p.Nomi).ToHashSet().Contains).DistinctBy(s => s.Nome).ToDictionary(s => s.Nome);
                    foreach (var (cosa, _, nomi) in pacco)
                    {
                        _suoni[cosa] = nomi.Where(letti.ContainsKey).Select(n => letti[n]).ToArray();
                    }
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException)
                {
                    Programma.Annota($"Suoni di {pacco.Key}: {e.Message}");
                }
            }

            if (OperatingSystem.IsWindows())
            {
                var formato = new Formato { Tipo = 1, Canali = 2, Frequenza = 44100, AlSecondo = 176400, Passo = 4, Bit = 16 };
                for (var i = 0; i < Voci; i++)
                {
                    if (waveOutOpen(out _uscite[i], -1, in formato, 0, 0, 0) != 0)
                    {
                        _uscite[i] = 0;
                    }
                }
            }

            _pronti = true;
            if (_chiuso)
            {
                Dispose();
            }
        }
    }

    /// <param name="lento">Below 1 the sound stretches with the slow motion.</param>
    public void Suona(string cosa, float lento = 1, float volume = 1)
    {
        if (Silenzio || !_pronti || _suoni.GetValueOrDefault(cosa) is not { Length: > 0 } scelta)
        {
            return;
        }

        var da = scelta[Random.Shared.Next(scelta.Length)].Campioni;
        var passo = Math.Clamp(lento, 0.4f, 1);
        var lungo = (int)(da.Length / 2 / passo);
        lock (_chiave)
        {
            if (!OperatingSystem.IsWindows() || Libera() is not { } voce)
            {
                return;
            }

            var dati = Marshal.AllocHGlobal(lungo * 4);
            unsafe
            {
                var a = (short*)dati;
                for (var i = 0; i < lungo; i++)
                {
                    var q = i * passo;
                    var (n, k) = ((int)q, q - (int)q);
                    var dopo = Math.Min(n + 1, da.Length / 2 - 1);
                    a[i * 2] = (short)(float.Lerp(da[n * 2], da[dopo * 2], k) * volume);
                    a[i * 2 + 1] = (short)(float.Lerp(da[n * 2 + 1], da[dopo * 2 + 1], k) * volume);
                }
            }

            var testa = Marshal.AllocHGlobal(Marshal.SizeOf<Testa>());
            Marshal.StructureToPtr(new Testa { Dati = dati, Lunga = lungo * 4 }, testa, false);
            _in[voce] = (testa, dati);
            waveOutPrepareHeader(_uscite[voce], testa, Marshal.SizeOf<Testa>());
            waveOutWrite(_uscite[voce], testa, Marshal.SizeOf<Testa>());
        }
    }

    // A voice that has finished, or the one that started first
    private int? Libera()
    {
        for (var giro = 0; giro < 2; giro++)
        {
            for (var i = 0; i < Voci; i++)
            {
                var v = (_prossima + i) % Voci;
                if (_uscite[v] != 0 && (giro == 1 || _in[v].Testa == 0 || (Marshal.PtrToStructure<Testa>(_in[v].Testa).Segni & 1) != 0))
                {
                    Svuota(v);
                    _prossima = (v + 1) % Voci;
                    return v;
                }
            }
        }

        return null;
    }

    private void Svuota(int v)
    {
        if (_in[v].Testa != 0)
        {
            waveOutReset(_uscite[v]);
            waveOutUnprepareHeader(_uscite[v], _in[v].Testa, Marshal.SizeOf<Testa>());
            Marshal.FreeHGlobal(_in[v].Testa);
            Marshal.FreeHGlobal(_in[v].Dati);
            _in[v] = default;
        }
    }

    public void Dispose()
    {
        _chiuso = true;
        lock (_chiave)
        {
            _pronti = false;
            for (var i = 0; i < Voci; i++)
            {
                if (_uscite[i] != 0)
                {
                    Svuota(i);
                    waveOutClose(_uscite[i]);
                    _uscite[i] = 0;
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct Formato
    {
        public short Tipo, Canali;
        public int Frequenza, AlSecondo;
        public short Passo, Bit, Altro;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Testa
    {
        public nint Dati;
        public int Lunga, Scritti;
        public nint Utente;
        public int Segni, Giri;
        public nint Seguente, Riservato;
    }

    [LibraryImport("winmm.dll")]
    private static partial int waveOutOpen(out nint uscita, int quale, in Formato formato, nint avviso, nint dato, int modo);
    [LibraryImport("winmm.dll")]
    private static partial int waveOutPrepareHeader(nint uscita, nint testa, int lunga);
    [LibraryImport("winmm.dll")]
    private static partial int waveOutUnprepareHeader(nint uscita, nint testa, int lunga);
    [LibraryImport("winmm.dll")]
    private static partial int waveOutWrite(nint uscita, nint testa, int lunga);
    [LibraryImport("winmm.dll")]
    private static partial int waveOutReset(nint uscita);
    [LibraryImport("winmm.dll")]
    private static partial int waveOutClose(nint uscita);
}
