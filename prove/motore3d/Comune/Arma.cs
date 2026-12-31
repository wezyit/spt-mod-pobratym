using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Pobratym.Models;

namespace Prova;

public sealed class Maglia(Vector3[] punti, Vector3[] normali, Vector4[]? tangenti, Vector2[]? uv, int[] indici)
{
    public Vector3[] Punti { get; private set; } = punti;
    public Vector3[] Normali { get; private set; } = normali;
    public Vector4[]? Tangenti { get; private set; } = tangenti;
    public Vector2[]? Uv { get; private set; } = uv;
    public int[] Indici { get; private set; } = indici;
    public void Libera() => (Punti, Normali, Tangenti, Uv, Indici) = ([], [], null, null, []);
}

/// <summary>A texture as the graphics card wants it: all its sizes, one after the other. Format is Unity's number, 4 for plain RGBA.</summary>
public sealed record Immagine(string Chiave, int Larghezza, int Altezza, int Formato, int Livelli, bool Colore, byte[] Dati)
{
    public byte[] Dati { get; private set; } = Dati;
    public void Libera() => Dati = [];
}

public sealed record Vernice(string Nome, Vector4 Colore, Immagine? Mappa, Immagine? Rilievo, Immagine? Lucido, bool RilievoCompatto,
    bool Vetro, bool Ritaglio, float Soglia, float Forza, float Nitidezza);

/// <summary>One mesh group with one material, in its place on the closed weapon. Snodo is what it moves with, null when it is fixed.</summary>
/// <param name="Modo">Seen only when its part is set this way: the switch of a torch, the lever of a scope.</param>
/// <param name="Lente">The glass one aims through.</param>
public sealed record Disegno(int Pezzo, Maglia Maglia, int Inizio, int Quanti, Vernice Vernice, Matrix4x4 Posto, string? Snodo = null, int? Modo = null, TipoMira? Lente = null);

/// <summary>What makes the weapon work, besides its fixed parts. The places are those of the weapon at rest.</summary>
public sealed record Congegno(Movimenti Movimenti, Matrix4x4 Telaio, IReadOnlyDictionary<string, Matrix4x4> Snodi,
    IReadOnlyList<Disegno> Colpo, IReadOnlyList<Disegno> Bossolo, IReadOnlyList<Matrix4x4> NelCaricatore, int PezzoCaricatore, IReadOnlyDictionary<int, Vector3> Volate);

/// <summary>A part that opens, as the legs of a bipod: how far each node is from its place at rest, at equal steps of the game's own animations.</summary>
public sealed record Apertura(float Apre, float Chiude, IReadOnlyDictionary<string, (Matrix4x4[] Apre, Matrix4x4[] Chiude)> Nodi);

public sealed record Pezzo(int Id, int? Padre, string? Posto, string Nome, string Modello);

public sealed record Arma(string Nome, IReadOnlyList<Pezzo> Pezzi, IReadOnlyList<Disegno> Disegni, IReadOnlyList<string> Problemi, Congegno? Congegno = null)
{
    public IReadOnlyList<Fonte> Fonti { get; private init; } = [];
    public IReadOnlyList<Mira> Mire { get; private init; } = [];

    /// <summary>How many ways each part can be set, for those with more than one.</summary>
    public IReadOnlyDictionary<int, int> Modi { get; private init; } = new Dictionary<int, int>();
    public IReadOnlyDictionary<int, Apertura> Aperture { get; private init; } = new Dictionary<int, Apertura>();

    /// <summary>Where a stock can stop on its tube, from the shortest, seen from where it is mounted.</summary>
    public IReadOnlyDictionary<int, Vector3[]> Scatti { get; private init; } = new Dictionary<int, Vector3[]>();
    public IEnumerable<Immagine> Figure => Mire.Select(m => m.Segno).Concat(Fonti.Select(f => f.Fascio)).OfType<Immagine>().Distinct();

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    // A part hangs on its mount turned by 90 degrees on X
    private static readonly Quaternion SulPosto = new(MathF.Sqrt(0.5f), 0, 0, MathF.Sqrt(0.5f));

    private const string Munizione = "assets/content/items/ammo/patrons/patron_556x45_m855.bundle";

    public sealed record Voce(string Nome, Pezzo[] Pezzi);

    private sealed record Parte(string Name, int Parent, float[] Position, float[] Rotation, float[] Scale, bool Hidden);
    private sealed record Disegnato(int Part, int Mesh, int[] Materials, bool? Worn);
    private sealed record Fetta(int Start, int Count);
    private sealed record Forma(string Name, int Vertices, int Position, int? Normal, int? Tangent, int? Uv, int Index, bool Wide, int Indices, Fetta[] Groups);
    private sealed record Figura(string Bundle, string File, string Id, string Name, int Width, int Height, int Format, int Sizes, bool Color);
    private sealed record Colore(string Name, string Shader, float[] Color, int? Map, int? Normal, int? Gloss, Dictionary<string, float> Values);
    private sealed record Descrizione(Parte[] Parts, Disegnato[] Drawn, Forma[] Shapes, Colore[] Paints, Figura[] Pictures);

    /// <summary>Once the engine has its own copy on the graphics card, ours only takes memory.</summary>
    public void Libera()
    {
        foreach (var d in Disegni.Concat(Congegno?.Colpo ?? []).Concat(Congegno?.Bossolo ?? []))
        {
            d.Maglia.Libera();
            d.Vernice.Mappa?.Libera();
            d.Vernice.Rilievo?.Libera();
            d.Vernice.Lucido?.Libera();
        }

        foreach (var figura in Figure)
        {
            figura.Libera();
        }

        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
    }

    public static Voce[] Elenco()
    {
        using var file = typeof(Arma).Assembly.GetManifestResourceStream("armi.json")!;
        return JsonSerializer.Deserialize<Voce[]>(file, Json)!;
    }

    public static Arma Leggi(string spt, Voce voce)
    {
        var lettore = new ModelReader(new GameFiles(spt));
        var problemi = new ConcurrentQueue<string>();
        var immagini = new ConcurrentDictionary<string, Lazy<Immagine?>>();
        var letti = new (Descrizione D, Maglia[] M, Vernice[] V)?[voce.Pezzi.Length];
        (Descrizione D, Maglia[] M, Vernice[] V)? munizione = null;
        Movimenti? movimenti = null;
        var schede = new Scheda?[voce.Pezzi.Length];
        var moti = new (Animazione Apre, Animazione Chiude)?[voce.Pezzi.Length];
        Parallel.For(-2, letti.Length, i =>
        {
            try
            {
                if (i == -2)
                {
                    movimenti = new(new Gioco(new GameFiles(spt)).Animazioni(voce.Pezzi[0].Modello, Movimenti.Animazioni));
                    return;
                }

                if (i == -1)
                {
                    munizione = LeggiPezzo(lettore, Munizione, immagini, problemi);
                    return;
                }

                var modello = voce.Pezzi[i].Modello;
                letti[i] = LeggiPezzo(lettore, modello, immagini, problemi);
                if (new[] { "/tactical/", "/scopes/", "/flashlights/" }.Any(modello.Contains))
                {
                    schede[i] = Scheda.Leggi(new(spt), modello, immagini);
                }

                if (modello.Contains("/animated_mods/") && letti[i] is var (tutto, _, _))
                {
                    var parti = tutto.Parts;
                    string Via(int p) => parti[p].Parent < 0 ? "" : parti[parti[p].Parent].Parent < 0 ? parti[p].Name : $"{Via(parti[p].Parent)}/{parti[p].Name}";
                    moti[i] = new Gioco(new GameFiles(spt)).Apertura(modello, Enumerable.Range(1, parti.Length - 1).Select(Via).Distinct());
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException)
            {
                problemi.Enqueue($"{(i == -2 ? "Animazioni" : i == -1 ? "Munizione" : voce.Pezzi[i].Nome)}: {e.Message}");
            }
        });

        var disegni = new List<Disegno>();
        var posti = new Dictionary<int, (string[] Nomi, Matrix4x4[] Mondi, string?[] Snodi)>();
        var fonti = new List<Fonte>();
        var mire = new List<Mira>();
        var modi = new Dictionary<int, int>();
        var aperture = new Dictionary<int, Apertura>();
        var scatti = new Dictionary<int, Vector3[]>();
        for (var i = 0; i < letti.Length; i++)
        {
            var pezzo = voce.Pezzi[i];
            if (letti[i] is not var (d, maglie, vernici))
            {
                continue;
            }

            Matrix4x4? sopra = null;
            string? portato = null;
            if (pezzo.Padre is { } padre)
            {
                if (!posti.TryGetValue(padre, out var suo) || Array.FindIndex(suo.Nomi, n => n.Equals(pezzo.Posto, StringComparison.OrdinalIgnoreCase)) is not (>= 0 and var dove))
                {
                    problemi.Enqueue($"{pezzo.Nome}: manca il punto di aggancio {pezzo.Posto}");
                    continue;
                }

                sopra = Matrix4x4.CreateFromQuaternion(SulPosto) * suo.Mondi[dove];
                portato = suo.Snodi[dove];
                // A tube has a mount for each of its notches, all on one line
                if (pezzo.Posto!.StartsWith("mod_stock_0", StringComparison.Ordinal))
                {
                    var qui = suo.Mondi[dove].Translation;
                    var linea = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, suo.Mondi[0]));
                    var posizioni = suo.Nomi.Zip(suo.Mondi).Where(n => n.First.StartsWith("mod_stock_0", StringComparison.Ordinal)).Select(n => n.Second.Translation - qui)
                        .Where(v => (v - linea * Vector3.Dot(v, linea)).Length() < 0.003f).Select(v => linea * Vector3.Dot(v, linea)).OrderByDescending(v => Vector3.Dot(v, linea)).ToArray();
                    if (posizioni.Length > 1)
                    {
                        scatti[pezzo.Id] = posizioni;
                    }
                }
            }

            var mondi = new Matrix4x4[d.Parts.Length];
            var nascosti = new bool[d.Parts.Length];
            var snodi = new string?[d.Parts.Length];
            var suoModo = new int?[d.Parts.Length];
            var vie = new string[d.Parts.Length];
            for (var p = 0; p < mondi.Length; p++)
            {
                var parte = d.Parts[p];
                var scala = Matrix4x4.CreateScale(parte.Scale[0], parte.Scale[1], parte.Scale[2]);
                // On a mount the root loses its own place and turn, as in the panel's preview
                mondi[p] = parte.Parent < 0 && sopra is { } s ? scala * s
                    : scala * Matrix4x4.CreateFromQuaternion(new(parte.Rotation[0], parte.Rotation[1], parte.Rotation[2], parte.Rotation[3]))
                      * Matrix4x4.CreateTranslation(parte.Position[0], parte.Position[1], parte.Position[2])
                      * (parte.Parent < 0 ? Matrix4x4.Identity : mondi[parte.Parent]);
                suoModo[p] = Scheda.Modo(parte.Name) ?? (parte.Parent < 0 ? null : suoModo[parte.Parent]);
                vie[p] = parte.Parent < 0 ? parte.Name : $"{vie[parte.Parent]}/{parte.Name}";
                nascosti[p] = (parte.Hidden && Scheda.Modo(parte.Name) is null) || (parte.Parent >= 0 && nascosti[parte.Parent]);
                snodi[p] = (moti[i] is { } moto && moto.Apre.Nodi.Keys.Any(k => vie[p].EndsWith("/" + k, StringComparison.Ordinal))) || pezzo.Padre is null && Gioco.Mobili.Contains(parte.Name) ? parte.Name : parte.Parent < 0 ? portato : snodi[parte.Parent];
            }

            if (moti[i] is { } suoi)
            {
                Matrix4x4[] Lontano(int p, Animazione a, string nodo) => Matrix4x4.Invert(mondi[p], out var via) ? Array.ConvertAll(a.Nodi[nodo], q => via * q.Matrice * mondi[d.Parts[p].Parent]) : [];
                aperture[pezzo.Id] = new(suoi.Apre.Durata, suoi.Chiude.Durata, suoi.Apre.Nodi.Keys.Where(suoi.Chiude.Nodi.ContainsKey)
                    .Select(k => (Nodo: k, P: Array.FindIndex(vie, v => v.EndsWith("/" + k, StringComparison.Ordinal)))).Where(n => n.P >= 0)
                    .ToDictionary(n => d.Parts[n.P].Name, n => (Lontano(n.P, suoi.Apre, n.Nodo), Lontano(n.P, suoi.Chiude, n.Nodo))));
            }

            posti[pezzo.Id] = (d.Parts.Select(p => p.Name).ToArray(), mondi, snodi);
            if (suoModo.Max() is > 0 and var ultimo)
            {
                modi[pezzo.Id] = ultimo + 1;
            }

            if (schede[i] is { } scheda)
            {
                Guarda(pezzo, scheda, d, vie, mondi, suoModo, maglie, fonti, mire);
            }

            foreach (var cosa in d.Drawn.Where(c => c.Worn != true && !nascosti[c.Part]))
            {
                var fette = d.Shapes[cosa.Mesh].Groups;
                for (var f = 0; f < Math.Min(fette.Length, cosa.Materials.Length); f++)
                {
                    if (cosa.Materials[f] >= 0 && fette[f].Count > 0)
                    {
                        disegni.Add(new(pezzo.Id, maglie[cosa.Mesh], fette[f].Start, fette[f].Count, vernici[cosa.Materials[f]], mondi[cosa.Part], snodi[cosa.Part], suoModo[cosa.Part],
                            d.Parts[cosa.Part].Name.StartsWith("linza", StringComparison.Ordinal) ? mire.Find(m => m.Pezzo == pezzo.Id)?.Tipo : null));
                    }
                }
            }
        }

        Ferro(voce, posti, mire);
        return new(voce.Nome, voce.Pezzi, disegni, problemi.ToArray(), Congegna(voce, posti, movimenti, munizione)) { Fonti = fonti, Mire = mire, Modi = modi, Aperture = aperture, Scatti = scatti };
    }

    // Lamps, lasers and sights of a part. In the game's prefabs its own Z looks forward and its Y up
    private static void Guarda(Pezzo pezzo, Scheda scheda, Descrizione d, string[] vie, Matrix4x4[] mondi, int?[] modi, Maglia[] maglie, List<Fonte> fonti, List<Mira> mire)
    {
        var avanti = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, mondi[0]));
        var su = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, mondi[0]));
        foreach (var f in scheda.Fonti)
        {
            // The light of a torch is a little behind its glass, for a softer edge: it starts from the parent, on the glass
            var p = Array.IndexOf(vie, f.Via);
            if (p >= 0 && modi[p] is { } modo)
            {
                var posto = f.Tipo == TipoFonte.Torcia && d.Parts[p].Parent is >= 0 and var sopra ? sopra : p;
                fonti.Add(new(pezzo.Id, modo, f.Tipo, f.Via.Split('/').Any(n => n.StartsWith("IR_", StringComparison.Ordinal) || n.StartsWith("IL_", StringComparison.Ordinal)),
                    mondi[posto].Translation, avanti, f.Colore, f.Forza, f.Portata, f.Angolo, f.Fascio));
            }
        }

        if (d.Drawn.FirstOrDefault(c => d.Parts[c.Part].Name.StartsWith("linza", StringComparison.Ordinal)) is not { } vetro
            || Array.FindIndex(d.Parts, p => p.Name.StartsWith("mod_aim_camera", StringComparison.Ordinal)) is not (>= 0 and var occhio))
        {
            return;
        }

        var bordo = Array.ConvertAll(maglie[vetro.Mesh].Punti, v => Vector3.Transform(v, mondi[vetro.Part]));
        var lente = bordo.Aggregate(Vector3.Zero, (a, b) => a + b) / bordo.Length;
        var raggio = bordo.Max(v => (v - lente).Length());
        var campi = Enumerable.Range(0, scheda.Campi.Count).Where(scheda.Campi.ContainsKey).Select(m => scheda.Campi[m]).ToArray();
        // Behind a scope the eye is where the widest view is as large as the lens: there it doesn't magnify, as on the real one
        var dove = campi.Length == 0 ? mondi[occhio].Translation : lente - avanti * (raggio / MathF.Tan(campi.Max() * MathF.PI / 360));
        mire.Add(new(pezzo.Id, campi.Length > 0 ? TipoMira.Ottica : TipoMira.Punto, pezzo.Nome, dove, avanti, su, lente, raggio, campi, scheda.Segno, scheda.Colore));
    }

    // The weapon's own sights: from the notch behind to the post in front. The eye goes as near as one really holds it: the game stays farther, to show more
    private static void Ferro(Voce voce, Dictionary<int, (string[] Nomi, Matrix4x4[] Mondi, string?[] Snodi)> posti, List<Mira> mire)
    {
        Vector3? Dove(int id, string nome) => posti.TryGetValue(id, out var p) && Array.IndexOf(p.Nomi, nome) is >= 0 and var i ? p.Mondi[i].Translation : null;
        foreach (var pezzo in voce.Pezzi.Where(p => p.Posto?.Contains("sight_rear") == true))
        {
            if (Dove(pezzo.Id, "mod_align_rear") is { } dietro && Dove(pezzo.Id, "mod_aim_camera") is { } occhio
                && voce.Pezzi.Select(p => Dove(p.Id, "mod_align_front")).FirstOrDefault(p => p is not null) is { } davanti)
            {
                var avanti = Vector3.Normalize(davanti - dietro);
                mire.Add(new(pezzo.Id, TipoMira.Ferro, "Tacca e mirino", dietro - avanti * MathF.Min(0.1f, (occhio - dietro).Length()), avanti, Vector3.TransformNormal(Vector3.UnitY, posti[pezzo.Id].Mondi[0])));
            }
        }
    }

    private static Congegno? Congegna(Voce voce, Dictionary<int, (string[] Nomi, Matrix4x4[] Mondi, string?[] Snodi)> posti, Movimenti? movimenti, (Descrizione D, Maglia[] M, Vernice[] V)? munizione)
    {
        if (movimenti is null || munizione is not var (d, maglie, vernici) || !posti.TryGetValue(voce.Pezzi[0].Id, out var corpo)
            || voce.Pezzi.FirstOrDefault(p => p.Posto == "mod_magazine") is not { } caricatore || !posti.TryGetValue(caricatore.Id, out var suoi))
        {
            return null;
        }

        // Seen from its own root, whole and empty. The one not in use is off in the prefab, but it is there
        Disegno[] Uno(string quale) => d.Drawn.Where(c => d.Parts[c.Part].Name.EndsWith($"_{quale}_LOD0", StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => d.Shapes[c.Mesh].Groups.Take(c.Materials.Length).Select((f, i) =>
            {
                var parte = d.Parts[c.Part];
                return new Disegno(-1, maglie[c.Mesh], f.Start, f.Count, vernici[c.Materials[i]],
                    Matrix4x4.CreateFromQuaternion(new(parte.Rotation[0], parte.Rotation[1], parte.Rotation[2], parte.Rotation[3])) * Matrix4x4.CreateFromQuaternion(SulPosto));
            })).ToArray();

        var posto = Array.IndexOf(corpo.Nomi, "weapon");
        var telaio = corpo.Mondi[posto];
        var avanti = Vector3.TransformNormal(-Vector3.UnitY, telaio);
        return new(movimenti, telaio, Gioco.Mobili.Where(corpo.Nomi.Contains).ToDictionary(n => n, n => corpo.Mondi[Array.IndexOf(corpo.Nomi, n)]), Uno("full"), Uno("shell"),
            suoi.Nomi.Zip(suoi.Mondi).Where(n => n.First.StartsWith("patron_", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n.First).Select(n => n.Second).ToArray(), caricatore.Id,
            posti.Select(p => (p.Key, Punti: p.Value.Nomi.Zip(p.Value.Mondi).Where(n => n.First.StartsWith("muzzleflash", StringComparison.OrdinalIgnoreCase) || n.First == "fireport").Select(n => n.Second.Translation).ToArray()))
                .Where(p => p.Punti.Length > 0).ToDictionary(p => p.Key, p => p.Punti.MaxBy(v => Vector3.Dot(v, avanti))));
    }

    private static (Descrizione, Maglia[], Vernice[]) LeggiPezzo(ModelReader lettore, string chiave, ConcurrentDictionary<string, Lazy<Immagine?>> immagini, ConcurrentQueue<string> problemi)
    {
        var file = lettore.ReadModel(chiave);
        var lunga = BinaryPrimitives.ReadInt32LittleEndian(file);
        var d = JsonSerializer.Deserialize<Descrizione>(file.AsSpan(4, lunga), Json)!;
        var inizio = 4 + lunga;
        T[] Numeri<T>(int da, int quanti) where T : unmanaged => MemoryMarshal.Cast<byte, T>(file.AsSpan(inizio + da))[..quanti].ToArray();
        var maglie = d.Shapes.Select(s =>
        {
            var punti = Numeri<Vector3>(s.Position, s.Vertices);
            var indici = s.Wide ? Numeri<int>(s.Index, s.Indices) : Array.ConvertAll(Numeri<ushort>(s.Index, s.Indices), i => (int)i);
            return new Maglia(punti, s.Normal is { } n ? Numeri<Vector3>(n, s.Vertices) : Normali(punti, indici),
                s.Tangent is { } t ? Numeri<Vector4>(t, s.Vertices) : null, s.Uv is { } u ? Numeri<Vector2>(u, s.Vertices) : null, indici);
        }).ToArray();

        Immagine? Prendi(int? quale, bool colore)
        {
            if (quale is not { } q)
            {
                return null;
            }

            var f = d.Pictures[q];
            var nome = $"{f.File}/{f.Id}/{colore}";
            return immagini.GetOrAdd(nome, _ => new(() =>
            {
                try
                {
                    return Immagini.Prepara(nome, f.Width, f.Height, f.Format, f.Sizes, colore, lettore.ReadTexture(f.Bundle, f.File, long.Parse(f.Id)));
                }
                catch (Exception e) when (e is IOException or InvalidDataException)
                {
                    problemi.Enqueue($"{f.Name}: {e.Message}");
                    return null;
                }
            })).Value;
        }

        var vernici = d.Paints.Select(p =>
        {
            var ombra = p.Shader.ToLowerInvariant();
            var modo = ombra.Contains("standard") ? p.Values.GetValueOrDefault("_Mode") : 0;
            var vetro = modo >= 2 || new[] { "glass", "transparent", "collimator", "optic" }.Any(ombra.Contains) || p.Name.EndsWith("_glass", StringComparison.Ordinal);
            var rilievo = Prendi(p.Normal, false);
            return new Vernice(p.Name, new(p.Color[0], p.Color[1], p.Color[2], p.Color[3]), Prendi(p.Map, true), rilievo, Prendi(p.Gloss, false),
                rilievo?.Formato is 12 or 25, vetro, modo == 1 || ombra.Contains("cutout"), p.Values.GetValueOrDefault("_Cutoff", 0.5f),
                p.Values.GetValueOrDefault("_Specularness", 1), p.Values.GetValueOrDefault("_Glossness", 1));
        }).ToArray();
        return (d, maglie, vernici);
    }

    private static Vector3[] Normali(Vector3[] punti, int[] indici)
    {
        var normali = new Vector3[punti.Length];
        for (var i = 0; i + 2 < indici.Length; i += 3)
        {
            var n = Vector3.Cross(punti[indici[i + 1]] - punti[indici[i]], punti[indici[i + 2]] - punti[indici[i]]);
            for (var k = 0; k < 3; k++)
            {
                normali[indici[i + k]] += n;
            }
        }

        return Array.ConvertAll(normali, n => n == default ? Vector3.UnitY : Vector3.Normalize(n));
    }
}

public static class Immagini
{
    // Uncompressed formats, by where red, green, blue and alpha sit in each pixel
    private static readonly Dictionary<int, int[]> Semplici = new()
    {
        [1] = [1, -1, -1, -1, 0], [3] = [3, 0, 1, 2, -1], [4] = [4, 0, 1, 2, 3], [5] = [4, 1, 2, 3, 0], [14] = [4, 2, 1, 0, 3], [63] = [1, 0, 0, 0, -1],
    };

    /// <summary>Bytes of a 4x4 block, or 0 when the format isn't compressed.</summary>
    public static int Blocco(int formato) => formato switch { 10 or 26 => 8, 12 or 25 or 27 => 16, _ => 0 };

    public static int Lungo(int formato, int larga, int alta) =>
        Blocco(formato) is > 0 and var b ? (larga + 3) / 4 * ((alta + 3) / 4) * b : larga * alta * 4;

    public static Immagine Prepara(string chiave, int larga, int alta, int formato, int livelli, bool colore, byte[] dati)
    {
        if (Blocco(formato) > 0)
        {
            return new(chiave, larga, alta, formato, livelli, colore, dati);
        }

        if (!Semplici.TryGetValue(formato, out var come))
        {
            throw new InvalidDataException($"formato {formato} della texture non supportato");
        }

        var punti = new byte[larga * alta * 4];
        for (var i = 0; i < larga * alta; i++)
        {
            for (var c = 0; c < 4; c++)
            {
                punti[i * 4 + c] = come[c + 1] < 0 ? (byte)255 : dati[i * come[0] + come[c + 1]];
            }
        }

        return new(chiave, larga, alta, 4, 1, colore, punti);
    }
}
