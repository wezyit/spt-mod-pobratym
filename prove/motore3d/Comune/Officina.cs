using System.Numerics;

namespace Prova;

/// <summary>A soft spot of light or smoke, always turned to the eye.</summary>
public readonly record struct Soffio(Vector3 Dove, float Largo, float Forza, bool Fiamma);

/// <summary>The weapon that works: what the mouse does to its controls, recoil, cases on the floor. Still no drawing here.</summary>
public sealed partial class Banco
{
    private sealed class Sciolto
    {
        public required bool Intero;
        public Vector3 Dove, Veloce, Giro;
        public Quaternion Come = Quaternion.Identity;
        public bool Fermo, Sentito;
    }

    private sealed class Nuvola
    {
        public Vector3 Dove, Veloce;
        public float Eta, Vita, Largo, Cresce, Forza;
        public bool Fiamma;
    }

    private const float Gravita = 9.81f, RaggioBossolo = 0.0048f, SottoArma = 0.05f;
    private const int MassimoSciolti = 80;
    // The middle of a case, seen from its base
    private static readonly Vector3 MezzoBossolo = new(0, -0.022f, 0);

    private readonly List<Sciolto> _sciolti = [];
    private readonly List<Nuvola> _nuvole = [];
    private Congegno? _congegno;
    private (string Nome, Vector3 Punto, Vector3 Asse, float Prima)? _mano;
    private float _indietro, _indietroVeloce, _alzata, _alzataVeloce, _scarrella = -1;
    private Vector3 _suoFianco, _suoIndietro, _perno;
    private Matrix4x4 _rinculo = Matrix4x4.Identity;

    /// <summary>True: the mouse works the controls. False: it takes the weapon apart.</summary>
    public bool Usa { get; private set; }
    public Meccanica? Meccanica { get; private set; }
    public float Velocita { get; set; } = 1;
    public string? SottoComando { get; private set; }
    public bool ManoOccupata => _mano is not null;
    public float Pavimento { get; private set; }
    public int Bossoli => _sciolti.Count;

    /// <summary>A sound of the weapon and how loud.</summary>
    public event Action<string, float>? Suona;

    private void Prepara()
    {
        _congegno = Arma!.Congegno;
        _sciolti.Clear();
        Meccanica = null;
        Pavimento = _pezzi.Values.Min(p => p.Scatola.Min.Y) - SottoArma;
        if (_congegno is { } c)
        {
            (_suoFianco, _suoIndietro) = (Vector3.TransformNormal(c.Movimenti.Fianco, c.Telaio), Vector3.TransformNormal(Vector3.UnitY, c.Telaio));
            _perno = Vector3.Transform(new(0, -0.02f, -0.03f), c.Telaio);
        }

        Modo(_congegno is not null);
    }

    public void Modo(bool usa)
    {
        Usa = usa && _congegno is not null;
        _mano = null;
        _nuvole.Clear();
        _sciolti.Clear();
        (_indietro, _indietroVeloce, _alzata, _alzataVeloce, _scarrella, _rinculo) = (0, 0, 0, 0, -1, Matrix4x4.Identity);
        SottoComando = null;
        Sotto = null;
        if (_congegno is { } c)
        {
            // Back to a closed weapon with one in the chamber
            Meccanica = new(c.Movimenti) { Capienza = 30 };
            Meccanica.Suona += cosa => Suona?.Invoke(cosa == "sparo" && c.Silenziata ? "sparo silenziato" : cosa, cosa == "sparo" ? 0.7f : 1);
            Meccanica.Sparato += Colpo;
            Meccanica.Espulso += Lancia;
        }

        if (Usa)
        {
            Scegli(null);
            Smonta(0);
        }

        Cambiato?.Invoke();
    }

    public void PulisciBossoli()
    {
        _sciolti.Clear();
        Cambiato?.Invoke();
    }

    /// <summary>From the place at rest to the place now.</summary>
    private Matrix4x4 Moto(string? snodo, int pezzo)
    {
        var m = Matrix4x4.CreateTranslation(Spostamento(pezzo));
        if (_congegno is not { } c || Meccanica is not { } mecca)
        {
            return m;
        }

        m = _rinculo * m;
        return snodo is not null && c.Snodi.TryGetValue(snodo, out var riposo) && Matrix4x4.Invert(riposo, out var via) ? via * mecca.Dove(snodo).Matrice * c.Telaio * m : m;
    }

    public Matrix4x4 Mondo(Disegno d) => d.Posto * Moto(d.Snodo, d.Pezzo);

    /// <summary>Rounds and cases: in the weapon, in the magazine, on the floor.</summary>
    public IEnumerable<(Disegno Disegno, Matrix4x4 Mondo, bool Acceso)> Sciolti()
    {
        if (_congegno is not { } c || Meccanica is not { } mecca)
        {
            yield break;
        }

        foreach (var (intero, posa, incastrato) in mecca.Dentro())
        {
            foreach (var d in intero ? c.Colpo : c.Bossolo)
            {
                yield return (d, d.Posto * posa.Matrice * c.Telaio * Moto(null, Arma!.Pezzi[0].Id), incastrato && SottoComando == "incastro");
            }
        }

        var caricatore = Moto("mod_magazine", c.PezzoCaricatore);
        foreach (var posto in c.NelCaricatore.Take(mecca.Colpi))
        {
            foreach (var d in c.Colpo)
            {
                yield return (d, d.Posto * posto * caricatore, false);
            }
        }

        foreach (var s in _sciolti)
        {
            foreach (var d in s.Intero ? c.Colpo : c.Bossolo)
            {
                yield return (d, d.Posto * Matrix4x4.CreateTranslation(-MezzoBossolo) * Matrix4x4.CreateFromQuaternion(s.Come) * Matrix4x4.CreateTranslation(s.Dove), false);
            }
        }
    }

    /// <summary>How much a part is lit because it is chosen or under the pointer.</summary>
    public float Luce(Disegno d) => Usa ? (SottoComando is { } c && c == d.Snodo ? 0.8f : 0) : d.Pezzo == Scelto ? 1 : d.Pezzo == Sotto ? 0.45f : 0;

    public IEnumerable<Soffio> Soffi() => _nuvole.Select(n =>
    {
        var k = n.Eta / n.Vita;
        return new Soffio(n.Dove, n.Largo + n.Cresce * MathF.Sqrt(k), n.Forza * (n.Fiamma ? 1 - k * k : (1 - k) * MathF.Min(1, k * 12)), n.Fiamma);
    });

    /// <summary>The flash that lights the weapon: where, and how strong.</summary>
    public (Vector3 Dove, float Forza) Lampo => _nuvole.Find(n => n.Fiamma) is { } f ? (f.Dove, f.Forza * (1 - f.Eta / f.Vita)) : default;

    private void Colpo()
    {
        var c = _congegno!;
        (_indietroVeloce, _alzataVeloce) = (_indietroVeloce + 1.1f, _alzataVeloce + 1.5f);
        var bocca = Vector3.Transform(c.Volata, _rinculo);
        var forza = c.Silenziata ? 0.25f : 1;
        _nuvole.Add(new() { Dove = bocca - _suoIndietro * 0.03f, Veloce = default, Vita = c.Silenziata ? 0.012f : 0.022f, Largo = c.Silenziata ? 0.03f : 0.09f, Cresce = 0.02f, Forza = forza, Fiamma = true });
        for (var i = 0; i < 3; i++)
        {
            _nuvole.Add(new() { Dove = bocca - _suoIndietro * 0.02f * i, Veloce = -_suoIndietro * (0.5f - 0.12f * i) + Caso() * 0.06f + Vector3.UnitY * 0.08f, Vita = 0.7f + 0.2f * i, Largo = 0.015f, Cresce = 0.075f, Forza = 0.09f });
        }
    }

    private static Vector3 Caso() => new(Random.Shared.NextSingle() * 2 - 1, Random.Shared.NextSingle() * 2 - 1, Random.Shared.NextSingle() * 2 - 1);

    private void Lancia(bool intero, Posa posa, float forza)
    {
        var m = posa.Matrice * _congegno!.Telaio * _rinculo;
        Matrix4x4.Decompose(m, out _, out var come, out _);
        var spinta = _suoFianco * 1.15f + Vector3.UnitY * 1.6f + _suoIndietro * 0.6f + Caso() * 0.45f;
        var giro = Vector3.UnitY * MathF.Sign(Vector3.Dot(Vector3.Cross(_suoIndietro, _suoFianco), Vector3.UnitY)) * 38 + Caso() * 14;
        _sciolti.Add(new() { Intero = intero, Dove = Vector3.Transform(MezzoBossolo, m), Come = come, Veloce = spinta * forza, Giro = giro * forza });
        if (_sciolti.Count > MassimoSciolti)
        {
            _sciolti.RemoveAt(0);
        }

        if (!intero && forza >= 1)
        {
            _nuvole.Add(new() { Dove = m.Translation, Veloce = _suoFianco * 0.35f + Vector3.UnitY * 0.15f, Vita = 0.6f, Largo = 0.012f, Cresce = 0.06f, Forza = 0.12f });
        }
    }

    // One step of everything that works by itself. False when it is all still
    private bool Lavora(float secondi)
    {
        if (Meccanica is not { } mecca)
        {
            return false;
        }

        var t = secondi * Velocita;
        if (_scarrella >= 0)
        {
            // The handle worked from the keyboard: a hand takes about a fifth of a second
            _scarrella += t / 0.2f;
            mecca.TiraLeva(MathF.Min(1, _scarrella) * mecca.M.CorsaLeva);
            if (_scarrella >= 1.15f)
            {
                _scarrella = -1;
                mecca.LasciaLeva();
            }
        }

        mecca.Avanza(t);
        for (var resta = t; resta > 0; resta -= 0.002f)
        {
            var passo = MathF.Min(resta, 0.002f);
            _indietroVeloce += (-900 * _indietro - 48 * _indietroVeloce) * passo;
            _alzataVeloce += (-700 * _alzata - 42 * _alzataVeloce) * passo;
            _indietro += _indietroVeloce * passo;
            _alzata += _alzataVeloce * passo;
            foreach (var s in _sciolti)
            {
                Cade(s, passo);
            }
        }

        var trema = MathF.Abs(_indietro) + MathF.Abs(_alzata) > 1e-5f || MathF.Abs(_indietroVeloce) + MathF.Abs(_alzataVeloce) > 1e-3f;
        if (!trema)
        {
            (_indietro, _indietroVeloce, _alzata, _alzataVeloce) = (0, 0, 0, 0);
        }

        // The muzzle goes up around the shoulder
        _rinculo = Matrix4x4.CreateTranslation(-_perno) * Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(-_suoIndietro, Vector3.UnitY)), _alzata) * Matrix4x4.CreateTranslation(_perno + _suoIndietro * _indietro);
        foreach (var n in _nuvole)
        {
            n.Eta += t;
            n.Dove += n.Veloce * t;
            n.Veloce *= MathF.Exp(-3 * t);
        }

        _nuvole.RemoveAll(n => n.Eta >= n.Vita);
        return !mecca.Ferma || _scarrella >= 0 || trema || _nuvole.Count > 0 || _sciolti.Exists(s => !s.Fermo);
    }

    private void Cade(Sciolto s, float t)
    {
        if (s.Fermo)
        {
            return;
        }

        s.Veloce.Y -= Gravita * t;
        // More air than there really is: a case that lands a metre and a half away is never seen again
        var aria = MathF.Exp(-6 * t);
        (s.Veloce.X, s.Veloce.Z) = (s.Veloce.X * aria, s.Veloce.Z * aria);
        s.Dove += s.Veloce * t;
        if (s.Giro.Length() is > 0.01f and var quanto)
        {
            s.Come = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(s.Giro / quanto, quanto * t) * s.Come);
        }

        // The case is a rod: its lower end touches first
        var asse = Vector3.Transform(Vector3.UnitY, s.Come);
        var mezzo = MathF.Abs(asse.Y) * MathF.Abs(MezzoBossolo.Y) + RaggioBossolo;
        var sotto = Pavimento + mezzo - s.Dove.Y;
        if (sotto < 0)
        {
            return;
        }

        s.Dove.Y += sotto;
        if (s.Veloce.Y < -0.25f)
        {
            if (!s.Sentito)
            {
                s.Sentito = true;
                Suona?.Invoke("bossolo", 0.55f);
            }

            s.Veloce = new(s.Veloce.X * 0.6f, -s.Veloce.Y * 0.38f, s.Veloce.Z * 0.6f);
            s.Giro = s.Giro * 0.55f + Caso() * 6;
            return;
        }

        // Lies down, rolls a little and stops
        var frena = MathF.Exp(-7 * t);
        s.Veloce = new(s.Veloce.X * frena, 0, s.Veloce.Z * frena);
        var steso = new Vector3(asse.X, 0, asse.Z);
        steso = steso.Length() > 0.05f ? Vector3.Normalize(steso) : Vector3.UnitX;
        s.Giro = new Vector3(0, s.Giro.Y * frena, 0) + Vector3.Cross(asse, steso) * 22;
        if (MathF.Abs(asse.Y) < 0.02f && new Vector2(s.Veloce.X, s.Veloce.Z).Length() < 0.01f && MathF.Abs(s.Giro.Y) < 0.2f)
        {
            s.Fermo = true;
        }
    }

    private static readonly string[] Comandi = ["mod_charge", "weapon_trigger", "weapon_selector", "weapon_bolt_catch", "weapon_release", "mod_magazine"];

    /// <summary>The control under the pointer. The small ones are taken also from a little beside.</summary>
    private (string Nome, Vector3 Punto)? Comando(Vector2 dove)
    {
        if (_congegno is not { } c || Meccanica is not { } mecca)
        {
            return null;
        }

        var (origine, verso) = Raggi(dove);
        foreach (var (_, posa, incastrato) in mecca.Dentro())
        {
            var punto = Vector3.Transform(Vector3.Transform(MezzoBossolo, posa.Matrice * c.Telaio), _rinculo);
            var lungo = Vector3.Dot(punto - origine, verso);
            if (incastrato && (origine + verso * lungo - punto).Length() < 0.016f && (Tocca(dove) is not var (_, davanti, _) || (davanti - origine).Length() > lungo - 0.03f))
            {
                return ("incastro", punto);
            }
        }

        foreach (var (x, y) in new[] { (0f, 0f), (0.008f, 0), (-0.008f, 0), (0, 0.012f), (0, -0.012f) })
        {
            if (Tocca(dove + new Vector2(x, y)) is var (_, punto, snodo) && Array.IndexOf(Comandi, snodo) >= 0)
            {
                return (snodo!, punto);
            }
        }

        return null;
    }

    public string? Aiuto => SottoComando switch
    {
        "mod_charge" => "Leva di armamento: trascinala indietro e lasciala",
        "weapon_trigger" => "Grilletto: premi, e tieni premuto per la raffica",
        "weapon_selector" => "Selettore: clic per cambiare",
        "weapon_bolt_catch" => "Fermo dell'otturatore: clic per chiuderlo",
        "weapon_release" => "Sgancio del caricatore: clic",
        "mod_magazine" => Meccanica?.Inserito == true ? "Caricatore: trascinalo in giù per toglierlo" : "Caricatore: clic per rimetterlo pieno",
        "incastro" => "Clic per toglierlo",
        _ => null,
    };

    /// <summary>The mouse goes down. True when it took a control, so the weapon must not turn.</summary>
    public bool Premi(Vector2 dove)
    {
        if (!Usa || Meccanica is not { } mecca || Comando(dove) is not var (nome, punto))
        {
            return false;
        }

        _mano = nome switch
        {
            "mod_charge" => (nome, punto, _suoIndietro, mecca.Leva),
            "mod_magazine" => (nome, punto, Vector3.Normalize(Vector3.TransformNormal(mecca.M.Giu, _congegno!.Telaio)), mecca.Caricatore),
            _ => (nome, punto, default, 0),
        };
        switch (nome)
        {
            case "weapon_trigger": mecca.PremiGrilletto(); break;
            case "weapon_selector": mecca.CambiaSelettore(); break;
            case "weapon_bolt_catch": mecca.PremiFermo(); break;
            case "weapon_release": mecca.SganciaCaricatore(); break;
            case "incastro": mecca.TogliIncastro(); break;
        }

        Cambiato?.Invoke();
        return true;
    }

    public void Muovi(Vector2 dove)
    {
        if (_mano is not var (nome, punto, asse, prima) || asse == default)
        {
            return;
        }

        // The point of the line of travel closest to where the mouse looks
        var (origine, verso) = Raggi(dove);
        var (b, via) = (Vector3.Dot(asse, verso), origine - punto);
        var quanto = prima + (Vector3.Dot(via, asse) - b * Vector3.Dot(via, verso)) / MathF.Max(0.04f, 1 - b * b);
        if (nome == "mod_charge")
        {
            Meccanica!.TiraLeva(quanto);
        }
        else
        {
            Meccanica!.PortaCaricatore(quanto);
        }

        Cambiato?.Invoke();
    }

    /// <param name="mosso">False for a simple click.</param>
    public void Molla(bool mosso)
    {
        if (_mano is not var (nome, _, _, _))
        {
            return;
        }

        _mano = null;
        switch (nome)
        {
            case "weapon_trigger": Meccanica!.LasciaGrilletto(); break;
            case "mod_charge": Meccanica!.LasciaLeva(); break;
            case "mod_magazine" when mosso: Meccanica!.LasciaCaricatore(); break;
            case "mod_magazine": Meccanica!.RimettiCaricatore(); break;
        }

        Cambiato?.Invoke();
    }

    /// <summary>The same controls from the keyboard.</summary>
    public void Fai(Action<Meccanica> cosa)
    {
        if (Usa && Meccanica is { } mecca)
        {
            cosa(mecca);
            Cambiato?.Invoke();
        }
    }

    public void Scarrella()
    {
        if (Usa && _scarrella < 0 && _mano is null)
        {
            _scarrella = 0;
            Cambiato?.Invoke();
        }
    }

    /// <summary>Goes to look at the weapon from one side, or close to what works.</summary>
    public void Guarda(bool espulsione, bool vicino)
    {
        var lato = espulsione ? _suoFianco : -_suoFianco;
        _giroMeta = MathF.Atan2(lato.X, lato.Z) + (vicino ? 0.25f : 0.12f) * MathF.Sign(Vector3.Dot(Vector3.Cross(Vector3.UnitY, lato), _suoIndietro));
        _alzaMeta = vicino ? 0.22f : 0.2f;
        // The short way round
        _giroMeta += MathF.Round((_giro - _giroMeta) / MathF.Tau) * MathF.Tau;
        if (vicino && _congegno is { } c)
        {
            _centroMeta = Vector3.Transform(new(0, espulsione ? -0.36f : -0.31f, -0.02f), c.Telaio);
            _distanzaMeta = 0.62f;
        }
        else
        {
            (_centroMeta, _distanzaMeta) = (_casa, _chiusa);
        }

        Cambiato?.Invoke();
    }
}
