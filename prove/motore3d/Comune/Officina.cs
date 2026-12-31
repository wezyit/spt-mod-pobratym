using System.Numerics;

namespace Prova;

/// <summary>A soft spot of light or smoke, always turned to the eye.</summary>
public readonly record struct Soffio(Vector3 Dove, float Largo, float Forza, bool Fiamma, Vector3? Tinta = null);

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
        if (!Usa)
        {
            Mirate(null);
        }

        _mano = null;
        _nuvole.Clear();
        (_indietro, _indietroVeloce, _alzata, _alzataVeloce, _scarrella, _rinculo) = (0, 0, 0, 0, -1, Matrix4x4.Identity);
        SottoComando = null;
        Sotto = null;
        if (Meccanica is null && _congegno is { } c)
        {
            // A closed weapon with one in the chamber
            Meccanica = new(c.Movimenti) { Capienza = 30 };
            Meccanica.Suona += cosa => Suona?.Invoke(cosa == "sparo" && Assetto.Silenziatore ? "sparo silenziato" : cosa, cosa == "sparo" ? MathF.Min(1, 0.62f * _bocca) : 1);
            Meccanica.Sparato += Colpo;
            Meccanica.Espulso += Lancia;
        }

        if (Usa)
        {
            Scegli(null);
        }

        Monta();

        Cambiato?.Invoke();
    }

    /// <summary>Everything back in place, and the weapon as new.</summary>
    public void DaCapo()
    {
        Meccanica = null;
        _sciolti.Clear();
        Spegni();
        foreach (var p in _pezzi.Values)
        {
            (p.CorreMeta, p.Aperto, p.Fatto) = (default, false, 1);
        }

        Smonta(0);
        Modo(Usa);
    }

    private Assetto Assetto => Meccanica?.Assetto ?? Assetto.Completo;

    // How loud and bright the muzzle is: 1 with a flash hider on a 14.5 inch barrel
    private float _bocca = 1;
    private int? _castello, _canna;
    private Vector3 _volata;

    private bool Montato(Pezzo p)
    {
        for (Pezzo? q = p; q is not null; q = q.Padre is { } padre ? _pezzi.GetValueOrDefault(padre)?.Pezzo : null)
        {
            if (Staccato(q.Id))
            {
                return false;
            }
        }

        return true;
    }

    // What the parts that are on make of the weapon. Only by kind of part: a kind the weapon never had is not missing
    private void Monta()
    {
        if (_congegno is not { } c || Meccanica is not { } mecca)
        {
            return;
        }

        var pezzi = _pezzi.Values.Select(s => s.Pezzo).ToArray();
        bool Ce(Func<Pezzo, bool> quale) => pezzi.Where(quale).ToArray() is var suoi && (suoi.Length == 0 || suoi.Any(Montato));
        static bool Tubo(Pezzo p) => p.Posto == "mod_stock" && p.Modello.Contains("ar15");
        static bool Calcio(Pezzo p) => p.Posto?.StartsWith("mod_stock", StringComparison.Ordinal) == true && !p.Modello.Contains("_tube_");
        static bool Silenzia(Pezzo p) => p.Modello.Contains("/silencers/");
        (_castello, _canna) = (pezzi.FirstOrDefault(p => p.Posto == "mod_reciever")?.Id, pezzi.FirstOrDefault(p => p.Posto == "mod_barrel")?.Id);
        mecca.Assetto = new(Ce(p => p.Posto == "mod_barrel"), Ce(p => p.Posto == "mod_gas_block"), Ce(Tubo), Ce(Calcio), Ce(p => p.Posto == "mod_charge"),
            Ce(p => p.Posto == "mod_magazine"), Ce(p => p.Posto == "mod_reciever"), pezzi.Any(p => Silenzia(p) && Montato(p)));

        // Fire comes out of the last part of the barrel that is still on
        var avanti = -_suoIndietro;
        var bocche = pezzi.Where(p => (p.Posto == "mod_barrel" || p.Posto == "mod_muzzle") && Montato(p)).Select(p => c.Volate.TryGetValue(p.Id, out var v) ? v : Punta(p.Id)).ToArray();
        _volata = bocche.Length > 0 ? bocche.MaxBy(v => Vector3.Dot(v, avanti)) : c.Telaio.Translation;
        var corta = System.Text.RegularExpressions.Regex.Match(pezzi.FirstOrDefault(p => p.Id == _canna)?.Modello ?? "", @"_(\d{3})mm") is { Success: true } q ? int.Parse(q.Groups[1].Value) : 370;
        ControllaMira();
        _bocca = Math.Clamp(MathF.Pow(370f / corta, 0.7f), 0.7f, 1.6f) * (mecca.Assetto.Silenziatore ? 0.8f : bocche.Length > 1 ? 1 : 1.5f);
    }

    // The front end of a part, on the line of the bore
    private Vector3 Punta(int id)
    {
        var s = _pezzi[id].Scatola;
        var avanti = -_suoIndietro;
        var linea = _congegno!.Volate.Count > 0 ? _congegno.Volate.Values.First() : s.Centro;
        return linea + avanti * (Vector3.Dot(s.Centro - linea, avanti) + Vector3.Dot(s.Misura, Vector3.Abs(avanti)) / 2);
    }

    // Taken off while using the weapon, a part goes to lie on the floor, on the side one is looking from
    private Vector3 PerTerra(Stato p)
    {
        var tutto = _pezzi.Values.Where(q => { for (int? i = q.Pezzo.Id; i is { } n; i = _pezzi.GetValueOrDefault(n)?.Pezzo.Padre) { if (n == p.Pezzo.Id) { return true; } } return false; }).Aggregate(Scatola.Vuota, (a, q) => a.Con(q.Scatola));
        var lato = Vector3.Dot(Occhio - _centro, _suoFianco) >= 0 ? 1 : -1;
        return new Vector3(0, Pavimento + 0.002f - tutto.Min.Y, 0) + _suoFianco * (lato * 0.11f);
    }

    public void PulisciBossoli()
    {
        _sciolti.Clear();
        Cambiato?.Invoke();
    }

    /// <summary>From the place at rest to the place now.</summary>
    private Matrix4x4 Moto(string? snodo, int pezzo)
    {
        if (snodo is not null && Arma!.Aperture.TryGetValue(pezzo, out var a) && a.Nodi.TryGetValue(snodo, out var passi) && _pezzi.TryGetValue(pezzo, out var p))
        {
            var quali = p.Aperto ? passi.Apre : passi.Chiude;
            return quali[(int)MathF.Round(p.Fatto * (quali.Length - 1))] * Moto(null, pezzo);
        }

        // The game hangs these two on the lower receiver, but they live in the upper one
        var lontano = Spostamento(pezzo);
        if (_castello is { } alto && snodo is ("weapon_bolt" or "mod_charge"))
        {
            lontano += Spostamento(alto);
        }

        var m = Matrix4x4.CreateTranslation(lontano);
        if (_congegno is not { } c || Meccanica is not { } mecca)
        {
            return m;
        }

        // What is off the weapon doesn't feel the shot
        if (Somma(pezzo, p => p.Ora).Length() < 0.03f)
        {
            m = _rinculo * m;
        }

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

        foreach (var (intero, posa, incastrato, inCanna) in mecca.Dentro())
        {
            foreach (var d in intero ? c.Colpo : c.Bossolo)
            {
                yield return (d, d.Posto * posa.Matrice * c.Telaio * Moto(null, (inCanna && !mecca.Assetto.Canna ? _canna : _castello) ?? Arma!.Pezzi[0].Id), incastrato && SottoComando == "incastro");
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
    public float Luce(Disegno d) => _mirando ? 0 : Usa ? (SottoComando is { } c && c == d.Snodo ? 0.8f : d.Snodo is not null && !Arma!.Aperture.ContainsKey(d.Pezzo) ? 0 : d.Pezzo == Aperto ? 0.35f : SottoComando is null && d.Pezzo == Sotto ? 0.25f : 0) : d.Pezzo == Scelto ? 1 : d.Pezzo == Sotto ? 0.45f : 0;

    public IEnumerable<Soffio> Soffi() => _nuvole.Select(n =>
    {
        var k = n.Eta / n.Vita;
        return new Soffio(n.Dove, n.Largo + n.Cresce * MathF.Sqrt(k), n.Forza * (n.Fiamma ? 1 - k * k : (1 - k) * MathF.Min(1, k * 12)), n.Fiamma);
    }).Concat(Riflessi());

    /// <summary>The flash that lights the weapon: where, and how strong.</summary>
    public (Vector3 Dove, float Forza) Lampo => _nuvole.Find(n => n.Fiamma) is { } f ? (f.Dove, f.Forza * (1 - f.Eta / f.Vita)) : default;

    private void Colpo()
    {
        var a = Assetto;
        // Without the butt there is only the hand to hold it
        var spinta = (a.Calcio ? 1 : 1.6f) * (a.Silenziatore ? 0.9f : 1);
        (_indietroVeloce, _alzataVeloce) = (_indietroVeloce + 1.1f * spinta, _alzataVeloce + 1.5f * spinta);
        var bocca = Vector3.Transform(_volata, _rinculo);
        // In a suppressor that rested there is air: what is left of the powder burns in it, and the first shot shines more
        var primo = a.Silenziatore && _riposo > 8 ? 2.2f : 1;
        (_abbaglio, _riposo) = (MathF.Max(_abbaglio, a.Silenziatore ? 0.16f * primo : MathF.Min(1, 0.75f * _bocca)), 0);
        _tubo = MathF.Min(_tubo, 1 - 0.6f * _abbaglio);
        _nuvole.Add(new() { Dove = bocca - _suoIndietro * 0.03f, Veloce = default, Vita = a.Silenziatore ? 0.012f : 0.022f, Largo = a.Silenziatore ? 0.03f : 0.09f * _bocca, Cresce = 0.02f, Forza = a.Silenziatore ? 0.2f * primo : MathF.Min(1, 0.8f * _bocca), Fiamma = true });
        if (!a.Gas && Arma!.Pezzi.FirstOrDefault(p => p.Posto == "mod_gas_block") is { } presa && _pezzi.TryGetValue(presa.Id, out var gas))
        {
            // The hole in the barrel is open: the gas goes out there
            for (var i = 0; i < 2; i++)
            {
                _nuvole.Add(new() { Dove = Vector3.Transform(Punta(presa.Id) + _suoIndietro * gas.Scatola.Misura.Z / 2, _rinculo), Veloce = Vector3.UnitY * (0.9f - 0.3f * i) + Caso() * 0.1f, Vita = 0.5f, Largo = 0.012f, Cresce = 0.07f, Forza = 0.14f });
            }
        }

        for (var i = 0; i < 3; i++)
        {
            _nuvole.Add(new() { Dove = bocca - _suoIndietro * 0.02f * i, Veloce = -_suoIndietro * (0.5f - 0.12f * i) + Caso() * 0.06f + Vector3.UnitY * 0.08f, Vita = 0.7f + 0.2f * i, Largo = 0.015f, Cresce = 0.075f, Forza = 0.09f });
        }
    }

    private float _abbaglio, _tubo = 1, _riposo = 60;

    /// <summary>What a shot does to the image intensifier: where the glare is, how strong, and how much the tube still sees. It takes about a fifth of a second to come back.</summary>
    public (Vector3 Dove, float Forza, float Tubo) Abbaglio => (_congegno is null ? default : Vector3.Transform(_volata, _rinculo), _abbaglio, _tubo);

    private static Vector3 Caso() => new(Random.Shared.NextSingle() * 2 - 1, Random.Shared.NextSingle() * 2 - 1, Random.Shared.NextSingle() * 2 - 1);

    private void Lancia(bool intero, Posa posa, float forza)
    {
        var m = posa.Matrice * _congegno!.Telaio * _rinculo;
        Matrix4x4.Decompose(m, out _, out var come, out _);
        // A weak one only falls: there is nothing that throws it
        var spinta = forza < 0.2f ? Vector3.UnitY * -4 : _suoFianco * 1.15f + Vector3.UnitY * 1.6f + _suoIndietro * 0.6f + Caso() * 0.45f;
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

        if (_botta >= 0)
        {
            var prima = _botta;
            _botta += t / 0.45f;
            if (prima < 0.6f && _botta >= 0.6f)
            {
                Suona?.Invoke("botta", 1);
                mecca.BattiCalcio();
                _indietroVeloce -= 0.5f;
            }

            _botta = _botta >= 1 ? -1 : _botta;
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
        _rinculo = Matrix4x4.CreateTranslation(-_perno) * Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(-_suoIndietro, Vector3.UnitY)), _alzata) * Matrix4x4.CreateTranslation(_perno + _suoIndietro * _indietro) * Colpetto();
        foreach (var n in _nuvole)
        {
            n.Eta += t;
            n.Dove += n.Veloce * t;
            n.Veloce *= MathF.Exp(-3 * t);
        }

        _nuvole.RemoveAll(n => n.Eta >= n.Vita);
        _riposo += t;
        _abbaglio = _abbaglio < 0.004f ? 0 : _abbaglio * MathF.Exp(-t / 0.03f);
        _tubo = _tubo > 0.996f ? 1 : 1 - (1 - _tubo) * MathF.Exp(-t / 0.09f);
        return !mecca.Ferma || _scarrella >= 0 || _botta >= 0 || trema || _nuvole.Count > 0 || _tubo < 1 || _sciolti.Exists(s => !s.Fermo);
    }

    private float _botta = -1;

    // Muzzle up, then butt down on the ground, and back
    private Matrix4x4 Colpetto()
    {
        if (_botta < 0)
        {
            return Matrix4x4.Identity;
        }

        static float Liscio(float k) => (k = Math.Clamp(k, 0, 1)) * k * (3 - 2 * k);
        var su = Liscio(_botta / 0.4f) * (1 - Liscio((_botta - 0.7f) / 0.3f));
        var giu = Liscio((_botta - 0.42f) / 0.18f) * (1 - Liscio((_botta - 0.65f) / 0.3f));
        return Matrix4x4.CreateTranslation(-_perno) * Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(-_suoIndietro, Vector3.UnitY)), su * 0.55f)
            * Matrix4x4.CreateTranslation(_perno + new Vector3(0, su * 0.05f - giu * 0.09f, 0));
    }

    /// <summary>The other hand, while the first holds the charging handle: on the bolt catch, or the butt against the ground.</summary>
    public void AltraMano()
    {
        if (_mano is ("mod_charge", _, _, _) && Meccanica is { } mecca)
        {
            if (mecca.Incastro == Guasto.Bloccato && mecca.Assetto.Calcio)
            {
                _botta = _botta < 0 ? 0 : _botta;
            }
            else
            {
                mecca.PremiFermo();
            }

            Cambiato?.Invoke();
        }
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
        // Behind the sights the whole window is for aiming: the controls have their keys
        if (_mirando || _congegno is not { } c || Meccanica is not { } mecca)
        {
            return null;
        }

        var (origine, verso) = Raggi(dove);
        foreach (var (_, posa, incastrato, inCanna) in mecca.Dentro())
        {
            // One still in the chamber can't be seen from outside: the fingers go in by the open port
            var punto = Vector3.Transform(Vector3.Transform(MezzoBossolo, (inCanna ? mecca.M.PosaCartuccia : posa).Matrice * c.Telaio), _rinculo);
            var lungo = Vector3.Dot(punto - origine, verso);
            if (incastrato && (origine + verso * lungo - punto).Length() < (inCanna ? 0.024f : 0.016f) && (inCanna || Tocca(dove) is not var (_, davanti, _) || (davanti - origine).Length() > lungo - 0.03f))
            {
                return ("incastro", punto);
            }
        }

        foreach (var (x, y) in new[] { (0f, 0f), (0.008f, 0), (-0.008f, 0), (0, 0.012f), (0, -0.012f) })
        {
            if (Tocca(dove + new Vector2(x, y)) is not var (id, punto, snodo) || Staccato(id))
            {
                continue;
            }

            if (Array.IndexOf(Comandi, snodo) >= 0)
            {
                return (snodo!, punto);
            }
        }

        return null;
    }

    public string? Aiuto => SottoComando switch
    {
        "mod_charge" => _mano is null ? "Leva di armamento: trascinala indietro e lasciala" : Meccanica?.Incastro == Guasto.Bloccato ? "Tieni tirato e premi il tasto destro: batti il calcio a terra" : "Tutta indietro, il tasto destro blocca l'otturatore aperto",
        "weapon_trigger" => "Grilletto: premi, e tieni premuto per la raffica",
        "weapon_selector" => "Selettore: clic per cambiare",
        "weapon_bolt_catch" => "Fermo dell'otturatore: clic per chiuderlo",
        "weapon_release" => "Sgancio del caricatore: clic",
        "mod_magazine" => Meccanica?.Inserito == true ? "Caricatore: clic per dargli un colpo da sotto (tap), trascinalo in giù per toglierlo" : "Caricatore: clic per metterne uno pieno",
        "incastro" => Meccanica?.Incastro == Guasto.Cartuccia ? "Cartuccia storta: clic per toglierla" : "Bossolo in fondo alla camera: clic per toglierlo con le dita",
        _ when Usa && Sotto is { } id && _pezzi.TryGetValue(id, out var p) && p.Pezzo.Padre is not null => $"{p.Pezzo.Nome}{(Arma!.Modi.ContainsKey(id) ? $", adesso {NomeModo(id, Modo(id))}" : "")}: clic per vedere cosa fa",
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
            case "mod_magazine" when Meccanica!.Inserito: Meccanica.Batti(); break;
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
        Mirate(null);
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
