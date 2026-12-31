using System.Numerics;

namespace Prova;

/// <summary>What happens on the bench, the same for both engines: camera, choosing a part, taking it off, dragging it. No drawing here.</summary>
public sealed partial class Banco
{
    public const float Lente = 28;

    private readonly record struct Scatola(Vector3 Min, Vector3 Max)
    {
        public static readonly Scatola Vuota = new(new(float.MaxValue), new(float.MinValue));
        public bool Piena => Max.X >= Min.X;
        public Vector3 Centro => (Min + Max) / 2;
        public Vector3 Misura => Max - Min;
        public Scatola Con(Scatola b) => new(Vector3.Min(Min, b.Min), Vector3.Max(Max, b.Max));
        public Scatola Spostata(Vector3 v) => new(Min + v, Max + v);
    }

    private sealed class Stato
    {
        public required Pezzo Pezzo;
        public Scatola Scatola = Scatola.Vuota;
        public Vector3 Fuori, Ora, Meta;

        // Along its tube, and how far it has opened: still on the weapon
        public Vector3 Corre, CorreMeta;
        public bool Aperto;
        public float Fatto = 1;
    }

    // What can be touched: the triangles that move together, in their place at rest
    private sealed record Gruppo(int Pezzo, string? Snodo, int? Modo, Scatola Scatola, Vector3[] Triangoli);

    private readonly Dictionary<int, Stato> _pezzi = [];
    private readonly List<Gruppo> _gruppi = [];
    private float _giro = 1.15f, _alza = 0.12f, _distanza = 2, _vicino = 0.1f, _lontano = 5, _misura = 1;
    private float _giroMeta = 1.15f, _alzaMeta = 0.12f, _distanzaMeta = 2;
    private Vector3 _centro, _centroMeta, _casa, _casaAperta;
    private float _aperta, _chiusa;
    private (int Id, Vector3 Punto, Vector3 Prima)? _trascina;

    public Arma? Arma { get; private set; }
    public int? Scelto { get; private set; }
    public int? Sotto { get; private set; }
    public float Smontaggio { get; private set; }
    public float Aspetto { get; private set; } = 1.6f;
    public Vector3 Centro => _centro;
    public float Raggio => _misura / 2;
    public Vector3 Occhio => Ripresa.Occhio;
    public bool Trascina => _trascina is not null;

    /// <summary>Something to draw again.</summary>
    public event Action? Cambiato;

    /// <summary>The choice changed.</summary>
    public event Action? Scelta;

    private static Vector3 Direzione(float giro, float alza) => new(MathF.Sin(giro) * MathF.Cos(alza), MathF.Sin(alza), MathF.Cos(giro) * MathF.Cos(alza));

    public void Mostra(Arma arma)
    {
        Arma = arma;
        _pezzi.Clear();
        _gruppi.Clear();
        _trascina = null;
        Scelto = Sotto = null;
        Smontaggio = 0;
        foreach (var pezzo in arma.Pezzi)
        {
            var stato = new Stato { Pezzo = pezzo };
            foreach (var insieme in arma.Disegni.Where(d => d.Pezzo == pezzo.Id).GroupBy(d => (d.Snodo, d.Modo)))
            {
                var triangoli = insieme.SelectMany(d => Enumerable.Range(d.Inizio, d.Quanti).Select(i => Vector3.Transform(d.Maglia.Punti[d.Maglia.Indici[i]], d.Posto))).ToArray();
                var scatola = triangoli.Aggregate(Scatola.Vuota, (c, punto) => c.Con(new(punto, punto)));
                stato.Scatola = stato.Scatola.Con(scatola);
                _gruppi.Add(new(pezzo.Id, insieme.Key.Snodo, insieme.Key.Modo, scatola, triangoli));
            }

            if (stato.Scatola.Piena)
            {
                _pezzi[pezzo.Id] = stato;
            }
        }

        Spegni();
        MisuraPezzi();
        Prepara();
        Inquadra();
        (_giro, _alza, _distanza, _centro) = (_giroMeta, _alzaMeta, _distanzaMeta, _centroMeta);
        Scelta?.Invoke();
        Cambiato?.Invoke();
    }

    // Where each part goes when it is off: the rules of the panel's bench (viewer.js, #measureParts)
    private void MisuraPezzi()
    {
        var radice = _pezzi.Values.First(p => p.Pezzo.Padre is null);
        var tutto = _pezzi.Values.Aggregate(Scatola.Vuota, (a, b) => a.Con(b.Scatola));
        var spazio = tutto.Misura.Length() * 0.025f;
        Vector3? Dove(string parola) => _pezzi.Values.FirstOrDefault(p => p.Pezzo.Posto?.Contains(parola) == true)?.Scatola.Centro;
        var volata = Dove("muzzle") ?? Dove("barrel");
        var calcio = Dove("stock");
        var avanti = (volata is { } v ? v.Z - (calcio ?? tutto.Centro).Z : 1) < 0 ? -1 : 1;
        (float Z, float Y) Via(Stato p)
        {
            var posto = p.Pezzo.Posto ?? "";
            if (posto.Contains("barrel") || posto.Contains("muzzle"))
            {
                return (avanti, 0);
            }

            if (posto.Contains("stock") || posto.Contains("charge"))
            {
                return (-avanti, 0);
            }

            if (posto.Contains("magazine") || posto.Contains("grip"))
            {
                return (0, -1);
            }

            var livello = (posto.Contains("handguard") ? Dove("barrel") : null) ?? _pezzi.GetValueOrDefault(p.Pezzo.Padre ?? -1)?.Scatola.Centro ?? tutto.Centro;
            return (0, p.Scatola.Centro.Y < livello.Y ? -1 : 1);
        }

        var spostati = new Dictionary<int, Vector3> { [radice.Pezzo.Id] = default };
        var posati = new List<Scatola> { radice.Scatola };
        var coda = new Queue<int>([radice.Pezzo.Id]);
        var aperto = radice.Scatola;
        while (coda.TryDequeue(out var padre))
        {
            foreach (var pezzo in _pezzi.Values.Where(p => p.Pezzo.Padre == padre))
            {
                var portato = spostati[padre];
                var scatola = pezzo.Scatola.Spostata(portato);
                var (z, y) = Via(pezzo);
                var (accanto, sopra) = z != 0 ? (spazio, -spazio * 0.2f) : (-spazio * 0.2f, spazio);
                var mossa = Vector3.Zero;
                for (var giri = 0; giri < 60; giri++)
                {
                    var urto = posati.Where(b => b.Min.Z < scatola.Max.Z + accanto && b.Max.Z > scatola.Min.Z - accanto
                        && b.Min.Y < scatola.Max.Y + sopra && b.Max.Y > scatola.Min.Y - sopra).Cast<Scatola?>().FirstOrDefault();
                    if (urto is not { } u)
                    {
                        break;
                    }

                    var passo = new Vector3(0,
                        y > 0 ? u.Max.Y - scatola.Min.Y + spazio * 1.01f : y < 0 ? u.Min.Y - scatola.Max.Y - spazio * 1.01f : 0,
                        z > 0 ? u.Max.Z - scatola.Min.Z + spazio * 1.01f : z < 0 ? u.Min.Z - scatola.Max.Z - spazio * 1.01f : 0);
                    mossa += passo;
                    scatola = scatola.Spostata(passo);
                }

                posati.Add(scatola);
                aperto = aperto.Con(scatola);
                spostati[pezzo.Pezzo.Id] = portato + mossa;
                pezzo.Fuori = mossa;
                coda.Enqueue(pezzo.Pezzo.Id);
            }
        }

        // Room for a stock pulled all the way out
        tutto = Arma!.Scatti.Where(c => _pezzi.ContainsKey(c.Key)).Aggregate(tutto, (t, c) => t.Con(_pezzi[c.Key].Scatola.Spostata(c.Value[^1])));
        (_casa, _casaAperta) = (tutto.Centro, aperto.Centro);
        _misura = aperto.Misura.Length();
        float Lontano(Scatola s) => MathF.Max(s.Misura.Y, new Vector2(s.Misura.X, s.Misura.Z).Length() / Aspetto) / 2 / MathF.Tan(Lente * MathF.PI / 360) * 1.12f + s.Misura.X;
        (_chiusa, _aperta) = (Lontano(tutto), Lontano(aperto));
        (_vicino, _lontano) = (_chiusa * 0.12f, MathF.Max(_aperta, _chiusa) * 1.6f);
    }

    public void Inquadra()
    {
        (_giroMeta, _alzaMeta) = (1.15f, 0.12f);
        _centroMeta = Vector3.Lerp(_casa, _casaAperta, Smontaggio);
        _distanzaMeta = _chiusa + (_aperta - _chiusa) * Smontaggio;
        Cambiato?.Invoke();
    }

    public void Finestra(double larga, double alta)
    {
        if (alta > 1)
        {
            Aspetto = (float)(larga / alta);
            Cambiato?.Invoke();
        }
    }

    public void Smonta(float quanto)
    {
        var prima = Smontaggio;
        Smontaggio = Math.Clamp(quanto, 0, 1);
        foreach (var p in _pezzi.Values)
        {
            p.Meta = p.Fuori * Smontaggio;
        }

        Monta();

        _centroMeta += (_casaAperta - _casa) * (Smontaggio - prima);
        _distanzaMeta = Math.Clamp(_distanzaMeta * (_chiusa + (_aperta - _chiusa) * Smontaggio) / (_chiusa + (_aperta - _chiusa) * prima), _vicino, _lontano);
        Cambiato?.Invoke();
    }

    /// <summary>Takes one part off, or puts it back.</summary>
    public void Stacca(int id)
    {
        if (_pezzi.TryGetValue(id, out var p) && p.Pezzo.Padre is not null)
        {
            p.Meta = p.Meta.Length() > 0.001f ? Vector3.Zero : Usa ? PerTerra(p) : p.Fuori.Length() > 0.03f ? p.Fuori : p.Fuori + new Vector3(0, 0.06f, 0);
            Monta();
            Cambiato?.Invoke();
        }
    }

    public bool Staccato(int id) => _pezzi.TryGetValue(id, out var p) && p.Meta.Length() > 0.001f;

    /// <summary>Where a stock is on its tube: which of the notches.</summary>
    public int Scatto(int id) => Arma!.Scatti.TryGetValue(id, out var tutti) && _pezzi.TryGetValue(id, out var p) ? Array.IndexOf(tutti, tutti.MinBy(v => (v - p.CorreMeta).Length())) : 0;

    public void Allunga(int id, int scatto)
    {
        if (Arma?.Scatti.TryGetValue(id, out var tutti) == true && _pezzi.TryGetValue(id, out var p) && scatto != Scatto(id))
        {
            p.CorreMeta = tutti[scatto];
            Suona?.Invoke("calcio", 1);
            Cambiato?.Invoke();
        }
    }

    public bool EAperto(int id) => _pezzi.TryGetValue(id, out var p) && p.Aperto;

    public void Apri(int id, bool aperto)
    {
        if (Arma?.Aperture.ContainsKey(id) == true && _pezzi.TryGetValue(id, out var p) && p.Aperto != aperto)
        {
            // Turned back halfway, it starts from about where it was
            (p.Aperto, p.Fatto) = (aperto, 1 - p.Fatto);
            Suona?.Invoke(aperto ? "bipiede apre" : "bipiede chiude", 1);
            Cambiato?.Invoke();
        }
    }

    /// <summary>How far a part is from its place, with what carries it.</summary>
    public Vector3 Spostamento(int id) => Somma(id, p => p.Ora + p.Corre);

    private Vector3 Somma(int id, Func<Stato, Vector3> cosa)
    {
        var v = Vector3.Zero;
        for (int? i = id; i is { } n && _pezzi.TryGetValue(n, out var p); i = p.Pezzo.Padre)
        {
            v += cosa(p);
        }

        return v;
    }

    public Matrix4x4 Vista => Ripresa is var r ? Matrix4x4.CreateLookAt(r.Occhio, r.Occhio + r.Avanti, r.Su) : default;

    public (float Vicino, float Lontano) Piani => (_dentro > 0 ? 0.01f : MathF.Max(0.005f, _distanza - _misura * 1.2f), Accese().Any() ? 120 : _distanza + _misura * 1.5f);

    /// <summary>One step of the movement. False when everything is still, and there is nothing to draw.</summary>
    public bool Avanza(float secondi, float? vista = null)
    {
        var k = 1 - MathF.Exp(-(vista ?? secondi) * 18);
        var mosso = false;
        float Verso(float da, float a, float fine)
        {
            if (MathF.Abs(a - da) <= fine)
            {
                return a;
            }

            mosso = true;
            return da + (a - da) * k;
        }

        _giro = Verso(_giro, _giroMeta, 0.0003f);
        _alza = Verso(_alza, _alzaMeta, 0.0003f);
        _distanza = Verso(_distanza, _distanzaMeta, _distanzaMeta * 0.0005f);
        Vector3 Va(Vector3 da, Vector3 a) => new(Verso(da.X, a.X, 0.0001f), Verso(da.Y, a.Y, 0.0001f), Verso(da.Z, a.Z, 0.0001f));
        _centro = Va(_centro, _centroMeta);
        foreach (var p in _pezzi.Values)
        {
            p.Ora = _trascina?.Id == p.Pezzo.Id ? p.Meta : Va(p.Ora, p.Meta);
            p.Corre = Va(p.Corre, p.CorreMeta);
            if (p.Fatto < 1 && Arma!.Aperture.TryGetValue(p.Pezzo.Id, out var a))
            {
                p.Fatto = MathF.Min(1, p.Fatto + secondi * Velocita / (p.Aperto ? a.Apre : a.Chiude));
                mosso = true;
            }
        }

        mosso |= AvanzaMira(vista is null ? secondi : 1);
        return Lavora(secondi) || mosso;
    }

    public void Gira(float x, float y)
    {
        if (GiraMira(x, y))
        {
            return;
        }

        _giroMeta -= x * 0.008f;
        _alzaMeta = Math.Clamp(_alzaMeta + y * 0.006f, -1.45f, 1.45f);
        Cambiato?.Invoke();
    }

    public void Sposta(float x, float y, float alta)
    {
        if (SpostaMira(x, y, 0))
        {
            return;
        }

        var passo = _distanza * 2 * MathF.Tan(Lente * MathF.PI / 360) / alta;
        var (destra, su, _) = Assi();
        _centroMeta += destra * (-x * passo) + su * (y * passo);
        Cambiato?.Invoke();
    }

    /// <summary>Zooms towards what is under the pointer.</summary>
    public void Ingrandisci(float scatti, Vector2 dove)
    {
        if (SpostaMira(0, 0, scatti))
        {
            return;
        }

        var nuova = Math.Clamp(_distanzaMeta * MathF.Exp(-scatti * 0.16f), _vicino, _lontano);
        var (origine, verso) = Raggi(dove);
        var (_, _, avanti) = Assi();
        var punto = origine + verso * (Vector3.Dot(_centro - origine, avanti) / Vector3.Dot(verso, avanti));
        _centroMeta += (punto - _centroMeta) * (1 - nuova / _distanzaMeta);
        _distanzaMeta = nuova;
        Cambiato?.Invoke();
    }

    private (Vector3 Destra, Vector3 Su, Vector3 Avanti) Assi() => Ripresa is var r ? (r.Destra, r.Su, r.Avanti) : default;

    /// <param name="dove">From -1 to 1, Y up.</param>
    private (Vector3 Origine, Vector3 Verso) Raggi(Vector2 dove)
    {
        var (occhio, destra, su, avanti, lente) = Ripresa;
        var t = MathF.Tan(lente * MathF.PI / 360);
        return (occhio, Vector3.Normalize(avanti + destra * (dove.X * t * Aspetto) + su * (dove.Y * t)));
    }

    /// <summary>The part under the pointer and the point hit.</summary>
    public (int Id, Vector3 Punto, string? Snodo)? Tocca(Vector2 dove)
    {
        var (origine, verso) = Raggi(dove);
        var vicino = float.MaxValue;
        Gruppo? chi = null;
        foreach (var p in _gruppi.Where(g => g.Modo is not { } m || m == Modo(g.Pezzo)))
        {
            // The ray goes where the part was at rest, instead of moving all its triangles
            Matrix4x4.Invert(Moto(p.Snodo, p.Pezzo), out var indietro);
            var da = Vector3.Transform(origine, indietro);
            var la = Vector3.TransformNormal(verso, indietro);
            var a = (p.Scatola.Min - da) / la;
            var b = (p.Scatola.Max - da) / la;
            var (min, max) = (Vector3.Min(a, b), Vector3.Max(a, b));
            if (MathF.Max(min.X, MathF.Max(min.Y, min.Z)) > MathF.Min(max.X, MathF.Min(max.Y, max.Z)))
            {
                continue;
            }

            var t = p.Triangoli;
            for (var i = 0; i + 2 < t.Length; i += 3)
            {
                var (e1, e2) = (t[i + 1] - t[i], t[i + 2] - t[i]);
                var h = Vector3.Cross(la, e2);
                var det = Vector3.Dot(e1, h);
                if (MathF.Abs(det) < 1e-12f)
                {
                    continue;
                }

                var s = da - t[i];
                var u = Vector3.Dot(s, h) / det;
                var q = Vector3.Cross(s, e1);
                var w = Vector3.Dot(la, q) / det;
                var lontano = Vector3.Dot(e2, q) / det;
                if (u >= 0 && w >= 0 && u + w <= 1 && lontano > 0 && lontano < vicino)
                {
                    (vicino, chi) = (lontano, p);
                }
            }
        }

        return chi is { } c ? (c.Pezzo, origine + verso * vicino, c.Snodo) : null;
    }

    public void Passa(Vector2? dove)
    {
        var comando = Usa && dove is { } q ? Comando(q)?.Nome : null;
        var ora = comando is null && dove is { } d ? Tocca(d)?.Id : null;
        if (ora != Sotto || comando != SottoComando)
        {
            (Sotto, SottoComando) = (ora, comando);
            Cambiato?.Invoke();
        }
    }

    public void Scegli(int? id)
    {
        if (id != Scelto)
        {
            Scelto = id;
            Scelta?.Invoke();
            Cambiato?.Invoke();
        }
    }

    /// <summary>Starts dragging the chosen part if the pointer is on it: anywhere else the mouse turns the weapon.</summary>
    public bool Afferra(Vector2 dove)
    {
        if (Tocca(dove) is not var (id, punto, _) || id != Scelto || _pezzi[id].Pezzo.Padre is null)
        {
            return false;
        }

        _pezzi[id].Meta = _pezzi[id].Ora;
        _trascina = (id, punto, _pezzi[id].Ora);
        return true;
    }

    public void Porta(Vector2 dove)
    {
        if (_trascina is not var (id, punto, prima))
        {
            return;
        }

        var (origine, verso) = Raggi(dove);
        var (_, _, avanti) = Assi();
        _pezzi[id].Meta = prima + origine + verso * (Vector3.Dot(punto - origine, avanti) / Vector3.Dot(verso, avanti)) - punto;
        Cambiato?.Invoke();
    }

    /// <summary>Lets the part go: near its mount it snaps back in.</summary>
    public void Lascia()
    {
        if (_trascina is var (id, _, _) && _pezzi[id].Meta.Length() < 0.035f)
        {
            _pezzi[id].Meta = Vector3.Zero;
        }

        _trascina = null;
        Monta();
        Cambiato?.Invoke();
    }

    public int Triangoli => _gruppi.Sum(p => p.Triangoli.Length) / 3;
}
