using System.Numerics;

namespace Prova;

public enum Guasto { Nessuno, Difettoso, Bossolo, Cartuccia, Bloccato }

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

    private float _ciclo = -1, _veloce, _dito, _sgancio, _selettore = 1, _fermo, _cadenza;
    private bool _premuto, _tocco, _scattato, _armato = true, _puoPrendere, _manoSullaLeva, _entra, _tirato, _eraAperto;
    private int _strappi;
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
    public bool Ferma => _ciclo < 0 && !_premuto && !_tocco && MathF.Abs(_veloce) < 1e-4f && _dito <= 0 && _sgancio <= 0 && Leva <= 0 && _fermoFermo && _selettoreFermo && _caricatoreFermo && (Otturatore <= 0 || Trattenuto || Incastro != Guasto.Nessuno);

    private bool _fermoFermo => _fermo == (Trattenuto ? 1 : 0);
    private bool _selettoreFermo => _selettore == (int)Selettore;
    private bool _caricatoreFermo => _caricatoreInMano || Caricatore == (Inserito ? 0 : FuoriDelTutto);
    private bool _caricatoreInMano;

    public event Action<string>? Suona;
    public event Action? Sparato;

    /// <summary>Something leaves the weapon: a case or a whole round, from where, and how strongly.</summary>
    public event Action<bool, Posa, float>? Espulso;

    public string Racconto => Incastro switch
    {
        Guasto.Difettoso => "Colpo difettoso: il cane ha battuto ma non è partito. Tira la leva di armamento fino in fondo e lasciala.",
        Guasto.Bossolo => "Bossolo incastrato nella finestra. Tira indietro la leva di armamento, oppure toglilo con un clic.",
        Guasto.Cartuccia when !Trattenuto => "Cartuccia di traverso. Tira la leva fino in fondo: l'otturatore resta aperto.",
        Guasto.Cartuccia => "Ora togli la cartuccia storta con un clic.",
        Guasto.Bloccato => $"Otturatore bloccato, il bossolo non esce. Dai strappi forti alla leva: ne mancano {_strappi}.",
        _ when Otturatore > 0 && Trattenuto && !Inserito => "Otturatore aperto, caricatore fuori. Clicca il caricatore, o premi R, per rimetterlo pieno.",
        _ when Otturatore > 0 && Trattenuto && Colpi == 0 => "Colpi finiti, otturatore aperto. Sgancia il caricatore e rimettilo pieno.",
        _ when Otturatore > 0 && Trattenuto => "Otturatore aperto. Premi il suo fermo, sul lato sinistro, oppure tira la leva.",
        _ when !Inserito => "Caricatore fuori. Cliccalo, o premi R, per rimetterlo pieno." + (Camera == Camera.Colpo ? " Un colpo è ancora in canna." : ""),
        _ when Camera == Camera.Vuota && _ciclo < 0 && !_manoSullaLeva && Otturatore <= 0 => Colpi > 0 ? "Canna vuota: tira la leva di armamento e lasciala." : "Senza colpi: sgancia il caricatore e rimettilo pieno.",
        _ when Selettore == Selettore.Sicura => "In sicura: clicca il selettore per sparare.",
        _ when Prossimo != Guasto.Nessuno => "Al prossimo colpo si inceppa. Spara.",
        _ => "Pronta a sparare.",
    };

    public void PremiGrilletto()
    {
        // A quick tap still pulls the trigger all the way
        _premuto = _tocco = true;
        _scattato = false;
    }

    public void LasciaGrilletto() => _premuto = false;

    public void CambiaSelettore()
    {
        Selettore = (Selettore)(((int)Selettore + 1) % 3);
        Suona?.Invoke("selettore");
    }

    /// <summary>The catch on the left side: lets the bolt go, or holds it open if the handle is all the way back.</summary>
    public void PremiFermo()
    {
        if (Trattenuto && Incastro == Guasto.Nessuno)
        {
            Trattenuto = false;
            Suona?.Invoke("rilascio");
        }
        else if (!Trattenuto && Leva > m.CorsaLeva * 0.9f)
        {
            Trattenuto = true;
            Suona?.Invoke("fermo");
        }
    }

    public void SganciaCaricatore()
    {
        _sgancio = 1;
        if (Inserito)
        {
            Inserito = false;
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
        if (!_manoSullaLeva)
        {
            _manoSullaLeva = true;
            _tirato = false;
            _eraAperto = Trattenuto;
        }

        // The stuck bolt gives only a few millimetres: each strong pull counts once
        if (Incastro == Guasto.Bloccato)
        {
            if (!_tirato && quanto > 0.05f)
            {
                _tirato = true;
                _strappi--;
                Suona?.Invoke("strappo");
                if (_strappi <= 0)
                {
                    Incastro = Guasto.Nessuno;
                }
            }

            if (Incastro == Guasto.Bloccato)
            {
                Leva = Math.Clamp(quanto * 0.08f, 0, 0.005f);
                return;
            }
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

    /// <summary>Takes away by hand what is stuck in the port.</summary>
    public void TogliIncastro()
    {
        if (Incastro == Guasto.Bossolo || (Incastro == Guasto.Cartuccia && Trattenuto))
        {
            Espulso?.Invoke(Incastro == Guasto.Cartuccia, Incastro == Guasto.Bossolo ? m.PosaBossolo : m.PosaCartuccia, 0.35f);
            Incastro = Guasto.Nessuno;
            Suona?.Invoke("togli");
        }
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

            if (Camera != Camera.Vuota && prima < Butta && Otturatore >= Butta && _inCiclo != Guasto.Bossolo)
            {
                Espulso?.Invoke(Camera != Camera.Bossolo, m.Esce(Otturatore), _ciclo >= 0 ? 1 : 0.45f);
                Camera = Camera.Vuota;
                Incastro = Incastro == Guasto.Difettoso ? Guasto.Nessuno : Incastro;
            }

            _puoPrendere |= Otturatore >= Prende;
        }
        else if (Otturatore < prima)
        {
            if (_puoPrendere && prima >= Butta && Otturatore < Butta)
            {
                _puoPrendere = false;
                if (Inserito && Colpi > 0 && Camera == Camera.Vuota && Incastro == Guasto.Nessuno)
                {
                    _entra = true;
                    Colpi--;
                }
            }

            if (_entra && Otturatore <= 0)
            {
                _entra = false;
                Camera = Camera.Colpo;
            }
        }
    }

    private void Spara()
    {
        _armato = false;
        var guasto = Prossimo != Guasto.Nessuno ? Prossimo : ACaso && Random.Shared.Next(12) == 0 ? (Guasto)Random.Shared.Next(1, 5) : Guasto.Nessuno;
        // A crooked round needs another round in the magazine
        if (guasto == Guasto.Cartuccia && (!Inserito || Colpi == 0))
        {
            guasto = Guasto.Bossolo;
        }

        Prossimo = Guasto.Nessuno;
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
            _strappi = 3;
            return;
        }

        _inCiclo = guasto;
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
        _fermo = Va(_fermo, Trattenuto ? 1 : 0, t / 0.03f);
        _selettore = Va(_selettore, (int)Selettore, t / 0.09f);
        if (!_caricatoreInMano)
        {
            var prima = Caricatore;
            Caricatore = Va(Caricatore, Inserito ? 0 : FuoriDelTutto, t * (Inserito ? 0.9f : 1.3f));
            if (Inserito && prima > 0 && Caricatore <= 0)
            {
                Suona?.Invoke("caricatore dentro");
            }
        }

        _tocco &= _dito < 1 && Selettore != Selettore.Sicura;
        if (_dito >= 0.75f && !_scattato && _ciclo < 0 && _cadenza <= 0 && Otturatore <= 0 && Incastro is Guasto.Nessuno or Guasto.Difettoso)
        {
            _scattato = Selettore != Selettore.Raffica || Camera != Camera.Colpo || !_armato;
            if (_armato && Camera == Camera.Colpo)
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
            _ciclo += t / Ciclo;
            var verso = m.Ciclo(_ciclo);
            var torna = verso < m.Ciclo(prima);
            if (torna && Trattiene())
            {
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
                _entra = false;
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
            if (Leva >= m.CorsaLeva * 0.97f && (Incastro == Guasto.Cartuccia || (Inserito && Colpi == 0)) && !Trattenuto)
            {
                Trattenuto = true;
                Suona?.Invoke("fermo");
            }
        }
        else if (Otturatore > 0 && !Trattenuto && Incastro is not (Guasto.Bossolo or Guasto.Cartuccia) && Otturatore > Leva)
        {
            _veloce += 90 * t;
            var nuovo = MathF.Max(Leva, Otturatore - _veloce * t);
            Sposta(nuovo);
            if (Otturatore <= Leva)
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
        if (!Inserito || Colpi > 0 || _inCiclo != Guasto.Nessuno || Otturatore < m.Corsa * 0.9f)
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
            "mod_magazine" => r with { Dove = r.Dove + m.Giu * Caricatore },
            // The game has two positions, a quarter turn apart, forward and down: full auto is as far on the other side, as on the real one
            "weapon_selector" => _selettore <= 1 ? Posa.Tra(m.Sicura, r, _selettore)
                : r with { Come = Quaternion.Slerp(r.Come, Quaternion.Normalize(r.Come * Quaternion.Inverse(m.Sicura.Come) * r.Come), _selettore - 1) },
            _ => r,
        };
    }

    /// <summary>The round or the case inside the weapon, if it is there: whole or empty, and where.</summary>
    public IEnumerable<(bool Intero, Posa Posa, bool Incastrato)> Dentro()
    {
        if (Incastro == Guasto.Bossolo)
        {
            yield return (false, m.PosaBossolo, true);
        }
        else if (Incastro == Guasto.Cartuccia)
        {
            yield return (true, m.PosaCartuccia, true);
        }

        if (Camera != Camera.Vuota)
        {
            yield return (Camera != Camera.Bossolo, m.Esce(Otturatore), false);
        }
        else if (_entra)
        {
            yield return (true, m.Entra(Otturatore), false);
        }
    }
}
