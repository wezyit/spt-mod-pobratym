using System.Numerics;

namespace Prova;

/// <summary>Something to point at, only to see where dot, reticle and light fall: a bare corridor with four boards. The drawing is in stanza.glsl.</summary>
public static class Stanza
{
    public const float Largo = 3, Alto = 3.2f, Indietro = -4, Fondo = 110, Spalla = 1.5f;

    /// <summary>Middle, and half the width. They are half as tall again. At 10, 25, 50 and 100 metres.</summary>
    public static readonly Vector4[] Tavole = [new(-1.7f, 1.5f, 10, 0.25f), new(0.9f, 1.5f, 25, 0.25f), new(-0.95f, 1.5f, 50, 0.25f), new(0, 1.5f, 100, 0.25f)];

    /// <summary>Where a straight line from inside ends.</summary>
    public static Vector3 Colpita(Vector3 da, Vector3 verso)
    {
        float Fino(float o, float d, float min, float max) => MathF.Abs(d) < 1e-6f ? float.MaxValue : ((d > 0 ? max : min) - o) / d;
        var t = MathF.Min(Fino(da.X, verso.X, -Largo, Largo), MathF.Min(Fino(da.Y, verso.Y, 0, Alto), Fino(da.Z, verso.Z, Indietro, Fondo)));
        foreach (var b in Tavole)
        {
            var q = (b.Z - da.Z) / verso.Z;
            var p = da + verso * q;
            if (q > 0 && q < t && MathF.Abs(p.X - b.X) < b.W && MathF.Abs(p.Y - b.Y) < b.W * 1.5f)
            {
                t = q;
            }
        }

        return da + verso * t;
    }
}

/// <summary>A thread of light in the air, or the cone of a lamp.</summary>
public readonly record struct Scia(Vector3 Da, Vector3 A, float LargoDa, float LargoA, Vector3 Colore, bool Cono);

/// <summary>Lamps, lasers, and the eye behind the sights.</summary>
public sealed partial class Banco
{
    // In the sights the lens of the view is wider: about what a screen takes of what one sees
    private const float LenteMira = 45, OcchioInQua = 0.012f;
    private readonly Dictionary<int, int> _modi = [];
    private Mira? _mira;
    private bool _mirando;
    private float _dentro, _luci = 1, _punta, _puntaSu;
    private Vector2 _puntaMeta;
    private Vector3 _occhioMira, _occhioMiraMeta;

    public Mira? Mirando => _mirando ? _mira : null;

    /// <summary>From 0, at the bench, to 1, with the eye behind the sights.</summary>
    public float Dentro => _dentro * _dentro * (3 - 2 * _dentro);
    public bool Buio { get; set { field = value; Cambiato?.Invoke(); } }
    public bool Notturno { get; set { field = value; Cambiato?.Invoke(); } }

    /// <summary>How bright the room is.</summary>
    public float Luci => _luci;

    /// <summary>Someone else may be told: the view went in or out of the sights.</summary>
    public event Action? MiraCambiata;

    public int Modo(int pezzo) => _modi.GetValueOrDefault(pezzo);
    public bool SiVede(Disegno d) => d.Modo is not { } m || m == Modo(d.Pezzo);

    private void Spegni()
    {
        _modi.Clear();
        _accesi.Clear();
        _luminosita.Clear();
        _ultimo = null;
        (_mira, _mirando, _dentro, _punta, _puntaSu, _puntaMeta) = (null, false, 0, 0, 0, default);
        MiraCambiata?.Invoke();
    }

    public const int LuminositaMassima = 10;
    private readonly Dictionary<int, int> _accesi = [], _luminosita = [];
    private int? _ultimo;

    /// <summary>The part whose functions are being shown: it stays lit.</summary>
    public int? Aperto { get; set { field = value; Cambiato?.Invoke(); } }

    public void ImpostaModo(int pezzo, int modo)
    {
        if (Arma?.Modi.TryGetValue(pezzo, out var quanti) != true || modo == Modo(pezzo))
        {
            return;
        }

        _modi[pezzo] = modo % quanti;
        if (Fa(pezzo))
        {
            _ultimo = pezzo;
        }

        Suona?.Invoke("selettore", 0.7f);
        Cambiato?.Invoke();
    }

    /// <summary>The next way a part can be set: off, laser, torch, or the other enlargement.</summary>
    public void CambiaModo(int pezzo)
    {
        if (Arma?.Modi.TryGetValue(pezzo, out var quanti) == true)
        {
            ImpostaModo(pezzo, (Modo(pezzo) + 1) % quanti);
        }
    }

    private bool Fa(int pezzo) => Arma!.Fonti.Any(f => f.Pezzo == pezzo && f.Tipo != TipoFonte.Spia);
    private bool Acceso(int pezzo, int modo) => Arma!.Fonti.Any(f => f.Pezzo == pezzo && f.Modo == modo && f.Tipo != TipoFonte.Spia);
    private IEnumerable<int> Dispositivi => (Arma?.Modi.Keys ?? Enumerable.Empty<int>()).Where(p => Fa(p) && Montato(_pezzi[p].Pezzo)).Order();
    public bool HaInfrarossi(int pezzo) => Arma?.Fonti.Any(f => f.Pezzo == pezzo && f.Infrarossa) == true;

    /// <summary>All the lamps and lasers off, or on again as they were.</summary>
    public void AccendiSpegni()
    {
        var tutti = Dispositivi.ToArray();
        if (tutti.Where(p => Acceso(p, Modo(p))).ToArray() is { Length: > 0 } accesi)
        {
            _accesi.Clear();
            foreach (var p in accesi)
            {
                _accesi[p] = Modo(p);
                ImpostaModo(p, Enumerable.Range(0, Arma!.Modi[p]).First(m => !Acceso(p, m)));
            }

            return;
        }

        foreach (var p in tutti.Where(p => _accesi.Count == 0 || _accesi.ContainsKey(p)))
        {
            ImpostaModo(p, _accesi.GetValueOrDefault(p, Enumerable.Range(0, Arma!.Modi[p]).First(m => Acceso(p, m))));
        }
    }

    /// <summary>The next mode of the lamp or laser used last.</summary>
    public void ModoSuccessivo()
    {
        if (Dispositivi.OrderByDescending(p => p == _ultimo).Cast<int?>().FirstOrDefault() is { } id)
        {
            CambiaModo(id);
        }
    }

    /// <summary>How bright the dot of a sight is, from 0, off.</summary>
    public int Luminosita(int pezzo) => _luminosita.GetValueOrDefault(pezzo, 7);

    public void ImpostaLuminosita(int pezzo, int quanto)
    {
        _luminosita[pezzo] = quanto;
        Cambiato?.Invoke();
    }

    /// <summary>The first part that gives this light when it is set right.</summary>
    public int? Chi(TipoFonte tipo) => Arma?.Fonti.FirstOrDefault(f => f.Tipo == tipo && !f.Infrarossa)?.Pezzo;

    /// <summary>The part with more than one enlargement.</summary>
    public int? Ingrandimenti => Arma?.Mire.FirstOrDefault(m => m.Campi?.Count > 1)?.Pezzo;

    public string NomeModo(int pezzo, int modo)
    {
        if (Arma!.Mire.FirstOrDefault(m => m.Pezzo == pezzo) is { Campi: { Count: > 1 } campi })
        {
            return $"{MathF.Round(campi.Max() / campi[modo]):0}x";
        }

        var sue = Arma.Fonti.Where(f => f.Pezzo == pezzo && f.Modo == modo && f.Tipo != TipoFonte.Spia).ToArray();
        if (sue.Length == 0)
        {
            return "spento";
        }

        return string.Join(" e ", sue.Select(f => (f.Tipo, f.Infrarossa) switch
        {
            (TipoFonte.Laser, false) => "laser visibile", (TipoFonte.Laser, true) => "laser infrarosso", (_, false) => "luce bianca", _ => "luce infrarossa",
        }).Order());
    }

    // An infrared one is there also for the naked eye, which doesn't see it
    private IEnumerable<(Fonte Fonte, Vector3 Dove, Vector3 Verso)> Accese() => (Arma?.Fonti ?? []).Where(f => f.Modo == Modo(f.Pezzo) && (!f.Infrarossa || Notturno)).Select(f =>
    {
        var m = Moto(null, f.Pezzo);
        return (f, Vector3.Transform(f.Dove, m), Vector3.Normalize(Vector3.TransformNormal(f.Verso, m)));
    });

    private static Vector3 Visto(Fonte f) => f.Infrarossa ? new(1) : f.Colore;

    /// <summary>The lamps that are on, seen from the room.</summary>
    public IEnumerable<(Vector3 Dove, Vector3 Verso, Vector3 Colore, float Portata, float Angolo, Immagine? Fascio)> Fari()
    {
        var stanza = InStanza;
        return Accese().Where(a => a.Fonte.Tipo == TipoFonte.Torcia)
            .Select(a => (Vector3.Transform(a.Dove, stanza), Vector3.TransformNormal(a.Verso, stanza), Visto(a.Fonte) * a.Fonte.Forza * (Notturno ? 0.8f : 1), a.Fonte.Portata, a.Fonte.Angolo, a.Fonte.Fascio));
    }

    /// <summary>Where the lasers end, seen from the room.</summary>
    public IEnumerable<(Vector3 Dove, float Largo, Vector3 Colore)> Punti()
    {
        var stanza = InStanza;
        return Accese().Where(a => a.Fonte.Tipo == TipoFonte.Laser).Select(a =>
        {
            var da = Vector3.Transform(a.Dove, stanza);
            var fine = Stanza.Colpita(da, Vector3.TransformNormal(a.Verso, stanza));
            // As large as the game makes it: 17 mm near, 20 cm at the end of its hundred metres
            return (fine, float.Lerp(0.017f, 0.2f, Math.Clamp((fine - da).Length() / a.Fonte.Portata, 0, 1)) / 4, Visto(a.Fonte));
        });
    }

    /// <summary>What is seen in the air between the lamps and what they hit.</summary>
    public IEnumerable<Scia> Scie()
    {
        var stanza = InStanza;
        var scuro = 1 - 0.6f * _luci;
        var guarda = Ripresa.Avanti;
        foreach (var (f, dove, verso) in Accese())
        {
            if (f.Tipo == TipoFonte.Laser)
            {
                var lungo = (Stanza.Colpita(Vector3.Transform(dove, stanza), Vector3.TransformNormal(verso, stanza)) - Vector3.Transform(dove, stanza)).Length();
                yield return new(dove, dove + verso * lungo, 0.0007f, 0.0007f, Visto(f) * scuro * (Notturno ? 1.6f : 0.55f), false);
                if (Notturno)
                {
                    // Dust and damp in the air shine around it
                    yield return new(dove, dove + verso * lungo, 0.005f, 0.012f, Visto(f) * scuro * 0.16f, false);
                }
            }
            else if (f.Tipo == TipoFonte.Torcia)
            {
                var lungo = Notturno ? 7 : 1.8f;
                yield return new(dove, dove + verso * lungo, 0.011f, 0.011f + lungo * MathF.Tan(f.Angolo * MathF.PI / 360) * 0.8f, Visto(f) * scuro * (Notturno ? float.Lerp(0.42f, 0.07f, MathF.Abs(Vector3.Dot(guarda, verso))) : 0.16f * f.Forza), true);
            }
        }
    }

    // The glass of a lamp that is on dazzles who is in front of it; the small light says it is on
    private IEnumerable<Soffio> Riflessi() => Accese().Select(a =>
    {
        var verso = MathF.Max(0, Vector3.Dot(Vector3.Normalize(Occhio - a.Dove), a.Verso));
        return a.Fonte.Tipo switch
        {
            TipoFonte.Spia => new Soffio(a.Dove, 0.0035f, 0.9f, true, a.Fonte.Colore),
            TipoFonte.Laser when Notturno => new Soffio(a.Dove + a.Verso * 0.002f, 0.02f + 0.12f * MathF.Pow(verso, 6), 0.9f, true, Visto(a.Fonte)),
            TipoFonte.Laser => new Soffio(a.Dove + a.Verso * 0.002f, 0.006f + 0.05f * MathF.Pow(verso, 12), 0.8f, true, Visto(a.Fonte)),
            _ when Notturno => new Soffio(a.Dove + a.Verso * 0.003f, 0.07f + 0.25f * MathF.Pow(verso, 2), 0.7f + 0.6f * verso, true, Visto(a.Fonte)),
            _ => new Soffio(a.Dove + a.Verso * 0.003f, 0.02f + 0.16f * MathF.Pow(verso, 4), 0.35f + 0.9f * verso, true, Visto(a.Fonte)),
        };
    });

    /// <summary>The sights one can go behind now.</summary>
    public IEnumerable<Mira> MirePronte => (Arma?.Mire ?? []).Where(m => _pezzi.TryGetValue(m.Pezzo, out var p) && Montato(p.Pezzo));

    /// <summary>Over the shoulder: the whole weapon, and what it lights.</summary>
    public Mira? DaDietro => _congegno is not { } c ? null : new(-1, TipoMira.Spalla, "Da dietro",
        Vector3.Transform(new(0, 0, 0), c.Telaio) + _suoIndietro * 0.42f + Vector3.UnitY * 0.2f + _suoFianco * 0.16f,
        Vector3.Normalize(-_suoIndietro * 6 - Vector3.UnitY * 0.2f - _suoFianco * 0.16f), Vector3.UnitY);

    public void Mirate(Mira? quale)
    {
        _mirando = quale is not null && Usa;
        if (_mirando)
        {
            if (_dentro < 0.01f)
            {
                // The board at 25 metres is the first thing one sees
                _mira = quale;
                (_punta, _puntaSu) = (0, 0);
                for (var i = 0; i < 3; i++)
                {
                    var verso = Stanza.Tavole[1] - new Vector4(Vector3.Transform(quale!.Pezzo < 0 ? _volata : quale.Occhio, InStanza), 0);
                    (_punta, _puntaSu) = (MathF.Atan2(verso.X, verso.Z), MathF.Atan2(verso.Y, verso.Z));
                }

                _puntaMeta = new(_punta, _puntaSu);
            }

            _mira = quale;
            _occhioMiraMeta = default;
        }

        MiraCambiata?.Invoke();
        Cambiato?.Invoke();
    }

    // Without the piece there is nothing to aim through
    private void ControllaMira()
    {
        if (Mirando is { Pezzo: >= 0 and var id } && (!_pezzi.TryGetValue(id, out var p) || !Montato(p.Pezzo)))
        {
            Mirate(null);
        }
    }

    private bool AvanzaMira(float secondi)
    {
        var k = 1 - MathF.Exp(-secondi * 14);
        var (dentro, luci) = (_mirando ? 1f : 0, Buio ? 0.07f : 1);
        var fermo = true;
        float Verso(float da, float a, float fine)
        {
            fermo &= MathF.Abs(a - da) <= fine;
            return MathF.Abs(a - da) <= fine ? a : da + (a - da) * k;
        }

        _dentro = _dentro < dentro ? MathF.Min(dentro, _dentro + secondi / 0.35f) : MathF.Max(dentro, _dentro - secondi / 0.35f);
        _luci = Verso(_luci, luci, 0.001f);
        _punta = Verso(_punta, _puntaMeta.X, 0.00002f);
        _puntaSu = Verso(_puntaSu, _puntaMeta.Y, 0.00002f);
        _occhioMira = new(Verso(_occhioMira.X, _occhioMiraMeta.X, 0.00002f), Verso(_occhioMira.Y, _occhioMiraMeta.Y, 0.00002f), Verso(_occhioMira.Z, _occhioMiraMeta.Z, 0.0002f));
        return !fermo || _dentro != dentro;
    }

    // Aiming turns the room around the weapon, which stays still in front of the eye
    private bool GiraMira(float x, float y)
    {
        if (!_mirando)
        {
            return false;
        }

        // In the scope the hand slows down with the enlargement
        var piano = 0.0012f * (_mira is { Tipo: TipoMira.Ottica, Campi: { } campi } m ? campi[Modo(m.Pezzo)] / campi.Max() : 1);
        _puntaMeta = new(Math.Clamp(_puntaMeta.X + x * piano, -0.5f, 0.5f), Math.Clamp(_puntaMeta.Y - y * piano, -0.25f, 0.25f));
        Cambiato?.Invoke();
        return true;
    }

    // The eye is never still behind the sights: from a little aside the dot stays on the target, in the scope the shadow comes in
    private bool SpostaMira(float x, float y, float scatti)
    {
        if (!_mirando)
        {
            return false;
        }

        _occhioMiraMeta = new(Math.Clamp(_occhioMiraMeta.X + x * 0.00003f, -OcchioInQua, OcchioInQua), Math.Clamp(_occhioMiraMeta.Y - y * 0.00003f, -OcchioInQua, OcchioInQua),
            Math.Clamp(_occhioMiraMeta.Z - scatti * 0.012f, _mira!.Tipo == TipoMira.Punto ? -0.12f : -0.02f, 0.12f));
        Cambiato?.Invoke();
        return true;
    }

    /// <summary>Where the picture is taken from.</summary>
    public (Vector3 Occhio, Vector3 Destra, Vector3 Su, Vector3 Avanti, float Lente) Ripresa
    {
        get
        {
            var fuori = -Direzione(_giro, _alza);
            var (occhio, avanti, su, lente) = (_centro - fuori * _distanza, fuori, Vector3.UnitY, Lente);
            if (_mira is { } m && Dentro is > 0 and var k)
            {
                var suo = m.Pezzo < 0 ? default : Spostamento(m.Pezzo);
                var destra = Vector3.Cross(m.Avanti, m.Su);
                var la = m.Occhio + suo + destra * _occhioMira.X + m.Su * _occhioMira.Y - m.Avanti * _occhioMira.Z;
                occhio = Vector3.Lerp(occhio, la, k);
                avanti = Vector3.Normalize(Vector3.Lerp(avanti, m.Avanti, k));
                su = Vector3.Normalize(Vector3.Lerp(su, m.Su, k));
                lente = float.Lerp(lente, LenteMira, k);
            }

            var fianco = Vector3.Normalize(Vector3.Cross(avanti, su));
            return (occhio, fianco, Vector3.Cross(fianco, avanti), avanti, lente);
        }
    }

    /// <summary>From the bench to the room: X to the right, Y up, Z towards the boards.</summary>
    public Matrix4x4 InStanza
    {
        get
        {
            var (avanti, su) = (-_suoIndietro, Vector3.UnitY);
            if (_congegno is null)
            {
                return Matrix4x4.Identity;
            }

            if (_mira is { } m && m.Pezzo >= 0)
            {
                (avanti, su) = (m.Avanti, m.Su);
            }

            var destra = Vector3.Normalize(Vector3.Cross(avanti, su));
            su = Vector3.Cross(destra, avanti);
            var assi = new Matrix4x4(destra.X, su.X, avanti.X, 0, destra.Y, su.Y, avanti.Y, 0, destra.Z, su.Z, avanti.Z, 0, 0, 0, 0, 1);
            var (ss, cs) = MathF.SinCos(_puntaSu);
            var (sp, cp) = MathF.SinCos(_punta);
            var alza = new Matrix4x4(1, 0, 0, 0, 0, cs, -ss, 0, 0, ss, cs, 0, 0, 0, 0, 1);
            var gira = new Matrix4x4(cp, 0, -sp, 0, 0, 1, 0, 0, sp, 0, cp, 0, 0, 0, 0, 1);
            return Matrix4x4.CreateTranslation(-_perno) * assi * alza * gira * Matrix4x4.CreateTranslation(0, Stanza.Spalla, 0);
        }
    }
}
