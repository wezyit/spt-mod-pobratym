using System.Numerics;

namespace Prova;

public enum Guasto { Nessuno, Difettoso, Allentato, Bossolo, Cartuccia, Bloccato }

/// <summary>What is mounted, by what it does: the rules are the same for every weapon, whatever the part is called.</summary>
/// <param name="Molla">The tube with the return spring.</param>
/// <param name="Gas">What takes the gas from the barrel and moves the bolt.</param>
public readonly record struct Assetto(bool Canna, bool Gas, bool Molla, bool Calcio, bool Leva, bool Caricatore, bool Castello, bool Silenziatore)
{
    public static readonly Assetto Completo = new(true, true, true, true, true, true, true, false);
}

public enum Camera { Vuota, Colpo, Difettoso, Bossolo }

public enum Selettore { Sicura, Singolo, Raffica }

/// <summary>What moves in the weapon and how far, all measured on the game's own animations.</summary>
public sealed class Movimenti
{
    public static readonly string[] Animazioni = ["fire", "charge_0", "on_catch", "jam_shell_idle", "jam_feed_idle", "firemode_0", "mag_out_0"];

    private const int Tacche = 64;
    private readonly Posa[] _esce = new Posa[Tacche + 1], _entra = new Posa[Tacche + 1];
    private readonly float[] _ciclo;

    public Dictionary<string, Posa> Riposo { get; }
    public float Corsa { get; }
    public float CorsaLeva { get; }
    public float AltoBossolo { get; }
    public float AltoCartuccia { get; }
    public Posa PosaBossolo { get; }
    public Posa PosaCartuccia { get; }
    public Posa Grilletto { get; }
    public Posa Fermo { get; }
    public Posa Sgancio { get; }
    public Posa Sicura { get; }

    /// <summary>Where the ejected case goes, across the weapon.</summary>
    public Vector3 Fianco { get; }

    /// <summary>Which way the magazine comes out.</summary>
    public Vector3 Giu { get; }

    public Movimenti(Dictionary<string, Animazione> a)
    {
        if (Animazioni.FirstOrDefault(n => !a.ContainsKey(n)) is { } manca)
        {
            throw new InvalidDataException($"manca l'animazione {manca}");
        }

        var (sparo, leva) = (a["fire"], a["charge_0"]);
        Riposo = new(a["jam_feed_idle"].Nodi.ToDictionary(n => n.Key, n => n.Value[0]));
        foreach (var nodo in new[] { "weapon_bolt", "shellport" })
        {
            Riposo[nodo] = sparo.Prima(nodo);
        }

        // The barrel looks towards -Y: going back is +Y
        var chiuso = sparo.Prima("weapon_bolt").Dove.Y;
        var alto = Array.ConvertAll(sparo.Nodi["weapon_bolt"], p => p.Dove.Y - chiuso);
        Corsa = alto.Max();
        CorsaLeva = leva.Nodi["mod_charge"].Max(p => p.Dove.Y) - Riposo["mod_charge"].Dove.Y;
        var cima = Array.IndexOf(alto, Corsa);
        var (parte, arriva) = (Array.FindIndex(alto, v => v > 0.0005f), Array.FindLastIndex(alto, v => v > 0.0005f));
        _ciclo = alto[Math.Max(0, parte - 1)..Math.Min(alto.Length, arriva + 2)];
        for (var i = 0; i <= Tacche; i++)
        {
            var b = Corsa * i / Tacche;
            var (su, giu) = (Array.FindIndex(alto, v => v >= b - 1e-5f), Array.FindIndex(alto, cima, v => v <= b + 1e-5f));
            _esce[i] = sparo.Nodi["shellport"][Math.Clamp(su, 0, cima)];
            _entra[i] = sparo.Nodi["patron_in_weapon"][giu < 0 ? ^1 : giu];
        }

        (AltoBossolo, AltoCartuccia) = (a["jam_shell_idle"].Prima("weapon_bolt").Dove.Y - chiuso, a["jam_feed_idle"].Prima("weapon_bolt").Dove.Y - chiuso);
        (PosaBossolo, PosaCartuccia) = (a["jam_shell_idle"].Prima("shellport"), a["jam_feed_idle"].Prima("shellport"));
        Grilletto = sparo.Prima("weapon_trigger");
        Fermo = a["on_catch"].Prima("weapon_bolt_catch");
        Sgancio = a["mag_out_0"].Nodi["weapon_release"].MaxBy(p => (p.Dove - Riposo["weapon_release"].Dove).Length());
        Sicura = a["firemode_0"].Ultima("weapon_selector");
        Fianco = Vector3.UnitX * MathF.Sign(sparo.Ultima("shellport").Dove.X - sparo.Prima("shellport").Dove.X);
        var via = a["mag_out_0"].Nodi["mod_magazine"];
        Giu = Vector3.Normalize(via.First(p => (p.Dove - via[0].Dove).Length() > 0.025f).Dove - via[0].Dove);
    }

    public float Ciclo(float k)
    {
        var q = Math.Clamp(k, 0, 1) * (_ciclo.Length - 1);
        return float.Lerp(_ciclo[(int)q], _ciclo[Math.Min((int)q + 1, _ciclo.Length - 1)], q - (int)q);
    }

    private Posa A(Posa[] tavola, float b)
    {
        var q = Math.Clamp(b / Corsa, 0, 1) * Tacche;
        return Posa.Tra(tavola[(int)q], tavola[Math.Min((int)q + 1, Tacche)], q - (int)q);
    }

    /// <summary>The case, or the round, that the bolt pulls out of the chamber.</summary>
    public Posa Esce(float otturatore) => A(_esce, otturatore);

    /// <summary>The round that the closing bolt pushes in.</summary>
    public Posa Entra(float otturatore) => A(_entra, otturatore);
}

/// <summary>
/// The working of the weapon. Whoever moves the bolt, gas or hand, the rest follows from where the bolt is:
/// it pulls out what is in the chamber, throws it, takes a round from the magazine and pushes it in.
/// </summary>
public sealed class Meccanica(Movimenti m)
{
    private const float Ciclo = 0.075f, Butta = 0.076f, Prende = 0.079f, Passo = 0.0005f;
    public const float FuoriDelTutto = 0.22f;

    private float _colpetto, _ciclo = -1, _veloce, _dito, _sgancio, _selettore = 1, _fermo, _cadenza;
    private bool _premuto, _tocco, _scattato, _armato = true, _puoPrendere, _manoSullaLeva, _entra, _tirato, _eraAperto;
    private int _botte;
    private bool _allentato, _resta, _spinge, _tap, _rack, _dietro, _via, _pulita;
    private Guasto _daRisolvere;
    private Assetto _assetto = Assetto.Completo;
    private Guasto _inCiclo;

    public Movimenti M => m;
    public float Otturatore { get; private set; }
    public float Leva { get; private set; }
    public float Caricatore { get; private set; }
    public bool Inserito { get; private set; } = true;
    public bool Trattenuto { get; private set; }
    public int Colpi { get; private set; } = 29;
    public int Capienza { get; set; } = 30;
    public Camera Camera { get; private set; } = Camera.Colpo;
    public Selettore Selettore { get; private set; } = Selettore.Singolo;

    /// <summary>What is stuck now, and must be cleared.</summary>
    public Guasto Incastro { get; private set; }

    /// <summary>What will go wrong at the next shot.</summary>
    public Guasto Prossimo { get; set; }
    public bool ACaso { get; set; }
    public bool Ferma => _ciclo < 0 && !_premuto && !_tocco && MathF.Abs(_veloce) < 1e-4f && _dito <= 0 && _sgancio <= 0 && _colpetto <= 0 && Leva <= 0 && _fermoFermo && _selettoreFermo && _caricatoreFermo && (Otturatore <= Fondo || Trattenuto || !_assetto.Molla || !_assetto.Castello);

    private bool _fermoFermo => _fermo == (Trattenuto ? 1 : 0);
    private bool _selettoreFermo => _selettore == (int)Selettore;
    private bool _caricatoreFermo => _caricatoreInMano || Caricatore == PostoCaricatore;

    private float PostoCaricatore => !Inserito ? FuoriDelTutto : _allentato ? 0.005f : 0;

    // As far forward as the bolt can go with what is in its way
    private float Fondo => Incastro switch { Guasto.Bossolo => m.AltoBossolo, Guasto.Cartuccia => m.AltoCartuccia, _ => 0 };
    private bool Alimenta => Inserito && !_allentato && _assetto.Caricatore;
    private bool _caricatoreInMano;

    public event Action<string>? Suona;
    public event Action? Sparato;

    /// <summary>Something leaves the weapon: a case or a whole round, from where, and how strongly.</summary>
    public event Action<bool, Posa, float>? Espulso;

    public Assetto Assetto
    {
        get => _assetto;
        set
        {
            _assetto = value;
            if (!value.Leva || !value.Castello)
            {
                (_manoSullaLeva, Leva) = (false, 0);
            }
        }
    }

    private bool DitaDentro => Incastro == Guasto.Cartuccia ? Trattenuto && !Inserito : _resta && Trattenuto && !Inserito && Camera != Camera.Vuota;

    public string Racconto => Mancanza ?? Incastro switch
    {
        Guasto.Difettoso => "Clic e nessuno sparo: la cartuccia è difettosa. Tap, rack, bang.",
        Guasto.Bossolo => "Il bossolo sporge dalla finestra. Tap, rack, bang.",
        Guasto.Cartuccia when Inserito => "Doppia alimentazione: un bossolo è rimasto in canna e una cartuccia gli spinge contro. Tap e rack non bastano, va tolto il caricatore.",
        Guasto.Cartuccia when Trattenuto => "Caricatore fuori, otturatore aperto: togli la cartuccia storta con un clic, oppure tira la leva.",
        Guasto.Cartuccia => "Caricatore fuori. Tira la leva fino in fondo: la cartuccia cade.",
        Guasto.Bloccato when !_assetto.Calcio => "Bossolo incollato in canna. Per sbloccarlo bisogna battere il calcio a terra, e il calcio non c'è.",
        Guasto.Bloccato => "Bossolo incollato in canna, la leva non si muove. Tienila tirata e batti il calcio a terra con il tasto destro.",
        _ when _daRisolvere == Guasto.Allentato && !_tap && Camera != Camera.Colpo => "Clic e nessuno sparo: il caricatore non era agganciato e la canna è vuota. Tap, rack, bang.",
        _ when DitaDentro => "Resta il bossolo in canna: toglilo con un clic, oppure chiudi e tira di nuovo la leva.",
        _ when _daRisolvere == Guasto.Cartuccia && !Inserito && Camera == Camera.Bossolo && Otturatore <= 0 => "Resta il bossolo in canna: tira ancora la leva.",
        _ when Otturatore > 0 && Trattenuto && !Inserito => "Otturatore aperto, caricatore fuori. Clicca il caricatore, o premi R, per metterne uno pieno.",
        _ when Otturatore > 0 && Trattenuto && Colpi == 0 => "Colpi finiti, otturatore aperto. Cambia il caricatore.",
        _ when Otturatore > 0 && Trattenuto => "Otturatore aperto. Premi il suo fermo, sul lato sinistro, oppure tira la leva.",
        _ when !Inserito => "Caricatore fuori. Cliccalo, o premi R, per metterne uno pieno." + (Camera == Camera.Colpo ? " Un colpo è ancora in canna." : ""),
        _ when !_assetto.Gas && Camera == Camera.Bossolo && Otturatore <= 0 => "Ha sparato, ma senza presa di gas l'otturatore non si muove: tira la leva a ogni colpo.",
        _ when Camera == Camera.Vuota && _ciclo < 0 && !_manoSullaLeva && Otturatore <= 0 => !_assetto.Leva ? "Canna vuota, e senza leva di armamento non si può caricare." : Colpi > 0 ? "Canna vuota: tira la leva di armamento e lasciala." : "Senza colpi: cambia il caricatore.",
        _ when Selettore == Selettore.Sicura => "In sicura: clicca il selettore per sparare.",
        _ when Prossimo != Guasto.Nessuno => "Al prossimo colpo si inceppa. Spara.",
        _ when !_assetto.Calcio => "Pronta a sparare. Senza calcio rincula molto di più.",
        _ => "Pronta a sparare.",
    };

    // What can't work with the parts that are off, the most serious first
    private string? Mancanza => _assetto switch
    {
        { Castello: false } => "Senza il castello superiore non ci sono canna né otturatore: il grilletto muove solo il cane.",
        { Canna: false } => "Senza canna non spara: la camera di scoppio è nella canna, la cartuccia non ha dove appoggiare e il percussore batte a vuoto.",
        { Molla: false } when Otturatore > 0 => "Senza tubo del calcio manca la molla: l'otturatore va indietro e non torna. Rimonta il tubo.",
        _ => null,
    };

    /// <summary>The drill for what went wrong, step by step, with what is already done. Empty when nothing did.</summary>
    public IEnumerable<(string Passo, bool Fatto)> Procedura => _daRisolvere switch
    {
        Guasto.Nessuno => [],
        Guasto.Cartuccia =>
        [
            ("Blocca l'otturatore indietro", _dietro || _pulita), ("Via il caricatore", _via), ("Libera la canna", _pulita), ("Caricatore nuovo", _pulita && Inserito),
            ("Rack", _pulita && Camera == Camera.Colpo), ("Bang", false),
        ],
        Guasto.Bloccato =>
        [
            ("Via il caricatore", _via), ("Leva tirata e calcio a terra", Incastro == Guasto.Nessuno), ("Caricatore nuovo", _via && Inserito), ("Rack", Incastro == Guasto.Nessuno && Camera == Camera.Colpo), ("Bang", false),
        ],
        _ => [("Tap", _tap), ("Rack", _rack), ("Bang", false)],
    };

    private void Capita(Guasto guasto)
    {
        _daRisolvere = guasto;
        (_tap, _rack, _dietro, _via, _pulita) = (false, false, false, !Inserito, false);
    }

    /// <summary>A slap under the magazine: seats it, if it wasn't.</summary>
    public void Batti()
    {
        if (!Inserito || !_assetto.Caricatore)
        {
            return;
        }

        _tap = true;
        _rack &= !_allentato;
        _allentato = false;
        _colpetto = 1;
        Suona?.Invoke("tap");
    }

    /// <summary>The butt hits the ground while the handle is held back: the case that was stuck comes loose.</summary>
    public void BattiCalcio()
    {
        if (Incastro == Guasto.Bloccato && _manoSullaLeva && _assetto.Calcio && --_botte <= 0)
        {
            Incastro = Guasto.Nessuno;
            TiraLeva(m.CorsaLeva);
        }
    }

    public void PremiGrilletto()
    {
        // A quick tap still pulls the trigger all the way
        _premuto = _tocco = true;
        _scattato = false;
    }

    public void LasciaGrilletto() => _premuto = false;

    public void CambiaSelettore()
    {
        // As on the real one, with the hammer down the lever doesn't reach safe
        Selettore = Selettore == Selettore.Raffica && !_armato ? Selettore.Singolo : (Selettore)(((int)Selettore + 1) % 3);
        Suona?.Invoke("selettore");
    }

    /// <summary>The catch on the left side: lets the bolt go, or holds it open if the handle is all the way back.</summary>
    public void PremiFermo()
    {
        if (Trattenuto)
        {
            Trattenuto = false;
            Suona?.Invoke("rilascio");
        }
        else if (!Trattenuto && Leva > m.CorsaLeva * 0.9f)
        {
            Trattenuto = _dietro = true;
            Suona?.Invoke("fermo");
        }
    }

    public void SganciaCaricatore()
    {
        _sgancio = 1;
        if (Inserito)
        {
            Inserito = _allentato = false;
            _via = true;
            Suona?.Invoke("sgancio");
            Suona?.Invoke("caricatore via");
        }
    }

    /// <summary>The magazine goes back in, full.</summary>
    public void RimettiCaricatore()
    {
        if (!Inserito)
        {
            Inserito = true;
            Colpi = Capienza;
        }
    }

    public void PortaCaricatore(float quanto)
    {
        _caricatoreInMano = true;
        if (Inserito && quanto > 0.012f)
        {
            SganciaCaricatore();
        }

        Caricatore = Math.Clamp(quanto, 0, FuoriDelTutto);
    }

    public void LasciaCaricatore()
    {
        _caricatoreInMano = false;
        if (!Inserito && Caricatore < 0.05f)
        {
            RimettiCaricatore();
        }
    }

    public void TiraLeva(float quanto)
    {
        if (!_assetto.Leva || !_assetto.Castello)
        {
            return;
        }

        if (!_manoSullaLeva)
        {
            _manoSullaLeva = true;
            _tirato = false;
            _eraAperto = Trattenuto;
        }

        // The stuck bolt gives only a few millimetres, however hard one pulls
        if (Incastro == Guasto.Bloccato)
        {
            if (!_tirato && quanto > 0.03f)
            {
                _tirato = true;
                Suona?.Invoke("strappo");
            }

            Leva = Math.Clamp(quanto * 0.08f, 0, 0.005f);
            return;
        }

        var prima = Leva;
        Leva = Math.Clamp(quanto, 0, m.CorsaLeva);
        if (prima < 0.004f && Leva >= 0.004f)
        {
            Suona?.Invoke("leva indietro");
        }

        // As on the real one, a full pull also frees the catch
        if (_eraAperto && Trattenuto && Incastro == Guasto.Nessuno && (!Inserito || Colpi > 0) && Leva > m.CorsaLeva * 0.95f)
        {
            Trattenuto = false;
        }
    }

    public void LasciaLeva() => _manoSullaLeva = false;

    /// <summary>Fingers in the port. Only with the bolt held open and the magazine out, as the manuals want.</summary>
    public void TogliIncastro()
    {
        if (!DitaDentro)
        {
            return;
        }

        if (Incastro == Guasto.Cartuccia)
        {
            Incastro = Guasto.Nessuno;
            Espulso?.Invoke(true, m.PosaCartuccia, 0.35f);
        }
        else
        {
            Espulso?.Invoke(Camera != Camera.Bossolo, m.Esce(0), 0.35f);
            Camera = Camera.Vuota;
            _resta = false;
            _pulita = true;
        }

        Suona?.Invoke("togli");
    }

    private void Sposta(float nuovo)
    {
        var prima = Otturatore;
        Otturatore = Math.Clamp(nuovo, 0, m.Corsa);
        if (Otturatore > prima)
        {
            _armato |= Otturatore > 0.05f;
            if (Incastro == Guasto.Bossolo && Otturatore > 0.045f)
            {
                Espulso?.Invoke(false, m.PosaBossolo, 0.35f);
                Incastro = Guasto.Nessuno;
            }

            if (Camera != Camera.Vuota && prima < Butta && Otturatore >= Butta && _inCiclo is not (Guasto.Bossolo or Guasto.Cartuccia) && !_resta && _assetto.Canna)
            {
                Espulso?.Invoke(Camera != Camera.Bossolo, m.Esce(Otturatore), _ciclo >= 0 ? 1 : 0.45f);
                Camera = Camera.Vuota;
                Incastro = Incastro == Guasto.Difettoso ? Guasto.Nessuno : Incastro;
                _pulita |= !Inserito || Incastro == Guasto.Nessuno;
            }

            _puoPrendere |= Otturatore >= Prende;
        }
        else if (Otturatore < prima)
        {
            if (_puoPrendere && prima >= Butta && Otturatore < Butta)
            {
                _puoPrendere = false;
                if (Alimenta && Colpi > 0 && Incastro == Guasto.Nessuno && _inCiclo == Guasto.Nessuno)
                {
                    Colpi--;
                    // With something still in the chamber the new round has nowhere to go
                    (_entra, _spinge) = (Camera == Camera.Vuota || !_assetto.Canna, Camera != Camera.Vuota && _assetto.Canna);
                }
            }

            if (_spinge && Otturatore <= m.AltoCartuccia)
            {
                _spinge = false;
                _resta = true;
                Blocca(Guasto.Cartuccia, m.AltoCartuccia);
                return;
            }

            if (Otturatore <= 0)
            {
                _resta = false;
                if (_entra && _assetto.Canna)
                {
                    Camera = Camera.Colpo;
                }
                else if (_entra)
                {
                    Espulso?.Invoke(true, m.Entra(0), 0.1f);
                }

                _entra = false;
            }
        }
    }

    private void Spara()
    {
        _armato = false;
        var guasto = Prossimo != Guasto.Nessuno ? Prossimo : ACaso && Random.Shared.Next(12) == 0 ? (Guasto)Random.Shared.Next(1, 6) : Guasto.Nessuno;
        // These two need another round in the magazine
        if (guasto is Guasto.Cartuccia or Guasto.Allentato && (!Alimenta || Colpi == 0))
        {
            guasto = Guasto.Bossolo;
        }

        // A bolt that doesn't move by itself has only the faults of the round
        if (!_assetto.Gas && guasto is not (Guasto.Difettoso or Guasto.Bloccato))
        {
            guasto = Guasto.Nessuno;
        }

        Prossimo = Guasto.Nessuno;
        Capita(guasto);
        if (guasto == Guasto.Difettoso)
        {
            Suona?.Invoke("a vuoto");
            Camera = Camera.Difettoso;
            Incastro = Guasto.Difettoso;
            return;
        }

        Camera = Camera.Bossolo;
        Suona?.Invoke("sparo");
        Sparato?.Invoke();
        if (guasto == Guasto.Bloccato)
        {
            Incastro = Guasto.Bloccato;
            _botte = 2;
            return;
        }

        if (!_assetto.Gas)
        {
            return;
        }

        _allentato |= guasto == Guasto.Allentato;

        _inCiclo = guasto == Guasto.Allentato ? Guasto.Nessuno : guasto;
        _ciclo = 0;
    }

    /// <summary>One step of the working. Call it with small times.</summary>
    public void Avanza(float secondi)
    {
        for (var resta = secondi; resta > 0; resta -= Passo)
        {
            Un(MathF.Min(resta, Passo));
        }
    }

    private static float Va(float da, float a, float quanto) => da < a ? MathF.Min(a, da + quanto) : MathF.Max(a, da - quanto);

    private void Un(float t)
    {
        _cadenza = MathF.Max(0, _cadenza - t);
        _dito = Va(_dito, (_premuto || _tocco) && Selettore != Selettore.Sicura ? 1 : 0, t / 0.05f);
        _sgancio = Va(_sgancio, 0, t / 0.18f);
        _colpetto = Va(_colpetto, 0, t / 0.12f);
        _fermo = Va(_fermo, Trattenuto ? 1 : 0, t / 0.03f);
        _selettore = Va(_selettore, (int)Selettore, t / 0.09f);
        if (!_caricatoreInMano)
        {
            var prima = Caricatore;
            Caricatore = Va(Caricatore, PostoCaricatore, t * (Inserito ? 0.9f : 1.3f));
            if (Inserito && prima > 0.01f && Caricatore <= 0.01f)
            {
                Suona?.Invoke("caricatore dentro");
            }
        }

        _tocco &= _dito < 1 && Selettore != Selettore.Sicura;
        if (_dito >= 0.75f && !_scattato && _ciclo < 0 && _cadenza <= 0 && Otturatore <= 0 && Incastro is Guasto.Nessuno or Guasto.Difettoso)
        {
            _scattato = Selettore != Selettore.Raffica || Camera != Camera.Colpo || !_armato;
            if (_armato && Camera == Camera.Colpo && _assetto is { Canna: true, Castello: true })
            {
                Spara();
            }
            else if (_armato)
            {
                _armato = false;
                Suona?.Invoke("a vuoto");
            }
        }

        if (_ciclo >= 0)
        {
            var prima = _ciclo;
            // A silencer keeps more gas in the weapon: the bolt runs a little faster
            _ciclo += t / (_assetto.Silenziatore ? Ciclo * 0.93f : Ciclo);
            var verso = m.Ciclo(_ciclo);
            var torna = verso < m.Ciclo(prima);
            if (torna && Trattiene())
            {
                return;
            }

            if (torna && !_assetto.Molla)
            {
                _ciclo = -1;
                _inCiclo = Guasto.Nessuno;
                return;
            }

            if (torna && _inCiclo == Guasto.Bossolo && verso <= m.AltoBossolo)
            {
                Camera = Camera.Vuota;
                Blocca(Guasto.Bossolo, m.AltoBossolo);
                return;
            }

            if (torna && _inCiclo == Guasto.Cartuccia && verso <= m.AltoCartuccia)
            {
                Colpi--;
                _resta = true;
                Blocca(Guasto.Cartuccia, m.AltoCartuccia);
                return;
            }

            Sposta(verso);
            if (_ciclo >= 1)
            {
                Sposta(0);
                _ciclo = -1;
                _cadenza = 0.002f;
            }

            return;
        }

        if (!_manoSullaLeva && Leva > 0)
        {
            Leva = MathF.Max(0, Leva - t * 2.4f);
        }

        if (Leva > Otturatore)
        {
            Sposta(Leva);
            _veloce = 0;
            if (Leva >= m.CorsaLeva * 0.95f)
            {
                _rack = true;
                if (Incastro == Guasto.Cartuccia && !Inserito)
                {
                    // Nothing holds it any more: it falls through where the magazine was
                    Incastro = Guasto.Nessuno;
                    Espulso?.Invoke(true, m.PosaCartuccia, 0.1f);
                }
            }

            if (Leva >= m.CorsaLeva * 0.97f && Alimenta && Colpi == 0 && !Trattenuto)
            {
                Trattenuto = true;
                Suona?.Invoke("fermo");
            }
        }
        else if (Otturatore > MathF.Max(Leva, Fondo) && !Trattenuto && _assetto is { Molla: true, Castello: true })
        {
            _veloce += 90 * t;
            var ferma = MathF.Max(Leva, Fondo);
            var nuovo = MathF.Max(ferma, Otturatore - _veloce * t);
            Sposta(nuovo);
            if (Otturatore <= MathF.Max(ferma, Fondo))
            {
                if (Otturatore <= 0)
                {
                    Suona?.Invoke("otturatore avanti");
                }

                _veloce = 0;
            }
        }
    }

    // On an empty magazine the bolt stays open
    private bool Trattiene()
    {
        if (!Alimenta || Colpi > 0 || _inCiclo != Guasto.Nessuno || Otturatore < m.Corsa * 0.9f)
        {
            return false;
        }

        Sposta(m.Corsa);
        Trattenuto = true;
        _ciclo = -1;
        Suona?.Invoke("fermo");
        return true;
    }

    private void Blocca(Guasto guasto, float dove)
    {
        Otturatore = dove;
        Incastro = guasto;
        _inCiclo = Guasto.Nessuno;
        _ciclo = -1;
        if (_daRisolvere != guasto)
        {
            Capita(guasto);
        }

        Suona?.Invoke("inceppato");
    }

    /// <summary>Where each moving node is now.</summary>
    public Posa Dove(string nodo)
    {
        var r = m.Riposo[nodo];
        return nodo switch
        {
            "weapon_bolt" => r with { Dove = r.Dove + Vector3.UnitY * Otturatore },
            "mod_charge" => r with { Dove = r.Dove + Vector3.UnitY * Leva },
            "weapon_trigger" => Posa.Tra(r, m.Grilletto, _dito),
            "weapon_bolt_catch" => Posa.Tra(r, m.Fermo, _fermo),
            "weapon_release" => Posa.Tra(r, m.Sgancio, MathF.Min(1, _sgancio * 2)),
            "mod_magazine" => r with { Dove = r.Dove + m.Giu * (Caricatore - 0.003f * MathF.Sin(_colpetto * MathF.PI)) },
            // The game has two positions, a quarter turn apart, forward and down: full auto is as far on the other side, as on the real one
            "weapon_selector" => _selettore <= 1 ? Posa.Tra(m.Sicura, r, _selettore)
                : r with { Come = Quaternion.Slerp(r.Come, Quaternion.Normalize(r.Come * Quaternion.Inverse(m.Sicura.Come) * r.Come), _selettore - 1) },
            _ => r,
        };
    }

    /// <summary>The round or the case inside the weapon, if it is there: whole or empty, and where.</summary>
    public IEnumerable<(bool Intero, Posa Posa, bool Incastrato, bool InCanna)> Dentro()
    {
        if (Incastro == Guasto.Bossolo)
        {
            yield return (false, m.PosaBossolo, false, false);
        }
        else if (Incastro == Guasto.Cartuccia)
        {
            yield return (true, m.PosaCartuccia, DitaDentro, false);
        }

        if (Camera != Camera.Vuota)
        {
            // Left behind in the chamber, or gone with the barrel, it doesn't follow the bolt
            yield return (Camera != Camera.Bossolo, m.Esce(_resta || _inCiclo == Guasto.Cartuccia || !_assetto.Canna ? 0 : Otturatore), DitaDentro && Incastro == Guasto.Nessuno, true);
        }

        if (_entra)
        {
            yield return (true, m.Entra(Otturatore), false, false);
        }
    }
}
