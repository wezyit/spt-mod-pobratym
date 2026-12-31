using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Pobratym.Models;

namespace Prova;

public readonly record struct Posa(Vector3 Dove, Quaternion Come)
{
    public Matrix4x4 Matrice => Matrix4x4.CreateFromQuaternion(Come) * Matrix4x4.CreateTranslation(Dove);
    public static Posa Tra(Posa a, Posa b, float k) => new(Vector3.Lerp(a.Dove, b.Dove, k), Quaternion.Slerp(a.Come, b.Come, k));
}

/// <summary>One of the game's animations, taken at equal steps: where each moving node is, seen from the frame of the weapon.</summary>
public sealed record Animazione(string Nome, float Durata, Dictionary<string, Posa[]> Nodi)
{
    public Posa Prima(string nodo) => Nodi[nodo][0];
    public Posa Ultima(string nodo) => Nodi[nodo][^1];
}

/// <summary>16 bit stereo at 44100, ready to play.</summary>
public sealed record Suono(string Nome, short[] Campioni);

/// <summary>Reads animations and sounds from the user's own copy of the game. Nothing is written anywhere.</summary>
public sealed class Gioco(GameFiles file)
{
    private const int Passi = 240;
    public static readonly string[] Mobili =
        ["weapon_bolt", "weapon_bolt_catch", "weapon_trigger", "weapon_selector", "weapon_release", "mod_charge", "mod_magazine", "patron_in_weapon", "shellport"];

    /// <summary>The animations of a weapon with these names (without the weapon's own beginning, as "fire"), from the controller its prefab uses.</summary>
    public Dictionary<string, Animazione> Animazioni(string chiave, IReadOnlyCollection<string> nomi)
    {
        var gestore = new AssetsManager();
        try
        {
            var aperti = new Dictionary<string, AssetsFileInstance>(StringComparer.OrdinalIgnoreCase);
            AssetsFileInstance? primo = null;
            var coda = new Queue<string>(file.WithDependencies(chiave).Where(file.Has));
            AssetsFileInstance? Apri(string cab)
            {
                while (!aperti.ContainsKey(cab) && coda.TryDequeue(out var k))
                {
                    var pacco = Pacco(gestore, k);
                    for (var i = 0; i < pacco.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
                    {
                        if (pacco.file.IsAssetsFile(i))
                        {
                            var dentro = gestore.LoadAssetsFileFromBundle(pacco, i);
                            aperti[pacco.file.BlockAndDirInfo.DirectoryInfos[i].Name] = dentro;
                            primo ??= dentro;
                        }
                    }
                }

                return aperti.GetValueOrDefault(cab);
            }

            (AssetsFileInstance, AssetFileInfo)? Segui(AssetsFileInstance da, AssetTypeValueField punta)
            {
                var (quale, id) = (punta["m_FileID"].AsInt, punta["m_PathID"].AsLong);
                var dove = id == 0 ? null : quale == 0 ? da : Apri(Path.GetFileName(da.file.Metadata.Externals[quale - 1].PathName));
                return dove?.file.GetAssetInfo(id) is { } info ? (dove, info) : null;
            }

            Apri("");
            var (assets, regia) = primo!.file.GetAssetsOfType(AssetClassID.MonoBehaviour).Select(i => gestore.GetBaseField(primo, i))
                .Where(m => !m["_originalAnimatorController"].IsDummy).Select(m => Segui(primo, m["_originalAnimatorController"])).FirstOrDefault(r => r is not null)
                ?? throw new InvalidDataException("l'arma non indica le sue animazioni");
            for (var giri = 0; regia.TypeId == (int)AssetClassID.AnimatorOverrideController && giri < 4; giri++)
            {
                (assets, regia) = Segui(assets, gestore.GetBaseField(assets, regia)["m_Controller"]) ?? throw new InvalidDataException("animazioni non trovate");
            }

            var trovate = new Dictionary<string, Animazione>();
            foreach (var punta in gestore.GetBaseField(assets, regia)["m_AnimationClips.Array"].Children)
            {
                if (Segui(assets, punta) is not var (casa, clip))
                {
                    continue;
                }

                var nome = NomeDi(casa, clip);
                var corto = nomi.FirstOrDefault(n => nome.EndsWith("_" + n, StringComparison.OrdinalIgnoreCase) && !nome[..^(n.Length + 1)].Contains('_'));
                if (corto is not null && !trovate.ContainsKey(corto))
                {
                    trovate[corto] = Leggi(nome, gestore.GetBaseField(casa, clip), Mobili.ToDictionary(n => Crc32("Weapon_root/Weapon_root_anim/weapon/" + n)));
                }
            }

            return trovate;
        }
        finally
        {
            gestore.UnloadAll();
        }
    }

    /// <summary>How a part opens and closes, from its own bundle. The nodes are paths from the root, without it.</summary>
    public (Animazione Apre, Animazione Chiude)? Apertura(string chiave, IEnumerable<string> nodi)
    {
        var gestore = new AssetsManager();
        try
        {
            var dentro = gestore.LoadAssetsFileFromBundle(Pacco(gestore, chiave), 0);
            var vie = nodi.ToDictionary(Crc32);
            Animazione? Cerca(string fine) => dentro.file.GetAssetsOfType(AssetClassID.AnimationClip).Where(i => NomeDi(dentro, i) is var n && n.EndsWith(fine, StringComparison.OrdinalIgnoreCase) && !n.Contains("idle", StringComparison.OrdinalIgnoreCase))
                .Select(i => Leggi(NomeDi(dentro, i), gestore.GetBaseField(dentro, i), vie)).FirstOrDefault();
            return Cerca("_open") is { } apre && Cerca("_close") is { } chiude ? (apre, chiude) : null;
        }
        finally
        {
            gestore.UnloadAll();
        }
    }

    private BundleFileInstance Pacco(AssetsManager gestore, string chiave)
    {
        var via = file.PathOf(chiave);
        return gestore.LoadBundleFile(new FileStream(via, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), via);
    }

    // Only the name, without reading the rest: there are dozens and some are long
    private static string NomeDi(AssetsFileInstance casa, AssetFileInfo info)
    {
        var lettore = casa.file.Reader;
        lettore.Position = info.GetAbsoluteByteOffset(casa.file);
        var lungo = lettore.ReadInt32();
        return lungo is > 0 and < 200 ? Encoding.UTF8.GetString(lettore.ReadBytes(lungo)) : "";
    }

    private static Animazione Leggi(string nome, AssetTypeValueField clip, Dictionary<uint, string> vie)
    {
        var muscoli = clip["m_MuscleClip"];
        var (inizio, fine) = (muscoli["m_StartTime"].AsFloat, muscoli["m_StopTime"].AsFloat);
        var dati = muscoli["m_Clip"]["data"];

        // Three stores, one after the other: pieces of cubic, equal samples, constants. See StockPoses in models/
        var parole = dati["m_StreamedClip"]["data.Array"].Children.Select(p => p.AsUInt).ToArray();
        var curve = Enumerable.Range(0, dati["m_StreamedClip"]["curveCount"].AsInt).Select(_ => new List<(float T, Vector4 C)>()).ToArray();
        for (var i = 0; i + 1 < parole.Length;)
        {
            var (t, chiavi) = (BitConverter.UInt32BitsToSingle(parole[i]), (int)parole[i + 1]);
            i += 2;
            for (var k = 0; k < chiavi && i + 4 < parole.Length; k++, i += 5)
            {
                float N(int n) => BitConverter.UInt32BitsToSingle(parole[i + n]);
                curve[parole[i]].Add((t, new(N(1), N(2), N(3), N(4))));
            }
        }

        var densi = dati["m_DenseClip"];
        var (righe, colonne, ritmo) = (densi["m_FrameCount"].AsInt, densi["m_CurveCount"].AsInt, densi["m_SampleRate"].AsFloat);
        var campioni = densi["m_SampleArray.Array"].Children.Select(p => p.AsFloat).ToArray();
        var fissi = dati["m_ConstantClip"]["data.Array"].Children.Select(p => p.AsFloat).ToArray();
        float Valore(int c, float t)
        {
            if (c < curve.Length)
            {
                var ultima = curve[c].FindLast(k => k.T <= t || float.IsNegativeInfinity(k.T));
                var u = float.IsInfinity(ultima.T) ? 0 : t - ultima.T;
                return ((ultima.C.X * u + ultima.C.Y) * u + ultima.C.Z) * u + ultima.C.W;
            }

            c -= curve.Length;
            if (c < colonne)
            {
                var q = Math.Clamp((t - inizio) * ritmo, 0, righe - 1);
                var (a, b) = ((int)q, Math.Min((int)q + 1, righe - 1));
                return float.Lerp(campioni[a * colonne + c], campioni[b * colonne + c], q - a);
            }

            return fissi[c - colonne];
        }

        var posti = new Dictionary<string, Vector3[]>();
        var giri = new Dictionary<string, Quaternion[]>();
        var colonna = 0;
        foreach (var legame in clip["m_ClipBindingConstant"]["genericBindings.Array"].Children)
        {
            var (osso, cosa) = (legame["typeID"].AsInt == (int)AssetClassID.Transform, legame["attribute"].AsUInt);
            if (osso && vie.TryGetValue(legame["path"].AsUInt, out var nodo))
            {
                float[] Quando(int s) => Enumerable.Range(colonna, cosa == 2 ? 4 : 3).Select(c => Valore(c, inizio + (fine - inizio) * s / Passi)).ToArray();
                var tutti = cosa is 1 or 2 or 4 ? Enumerable.Range(0, Passi + 1).Select(Quando).ToArray() : [];
                // From Unity's left hand to the right one, as in models/
                if (cosa == 1)
                {
                    posti[nodo] = Array.ConvertAll(tutti, v => new Vector3(-v[0], v[1], v[2]));
                }
                else if (cosa == 2)
                {
                    giri[nodo] = Array.ConvertAll(tutti, v => Quaternion.Normalize(new(v[0], -v[1], -v[2], v[3])));
                }
                else if (cosa == 4)
                {
                    giri[nodo] = Array.ConvertAll(tutti, v =>
                    {
                        var r = new Vector3(v[0], v[1], v[2]) * (MathF.PI / 180);
                        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, r.Y) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, r.X) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, r.Z);
                        return new Quaternion(q.X, -q.Y, -q.Z, q.W);
                    });
                }
            }

            colonna += !osso ? 1 : cosa == 2 ? 4 : 3;
        }

        return new(nome, fine - inizio, posti.Where(p => giri.ContainsKey(p.Key)).ToDictionary(p => p.Key, p => p.Value.Zip(giri[p.Key], (a, b) => new Posa(a, b)).ToArray()));
    }

    // How Unity's animations name what they move
    private static uint Crc32(string via) => Encoding.UTF8.GetBytes(via).Aggregate(uint.MaxValue, (crc, lettera) =>
    {
        crc ^= lettera;
        for (var bit = 0; bit < 8; bit++)
        {
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }

        return crc;
    }) ^ uint.MaxValue;

    public IEnumerable<Suono> Suoni(string chiave, Func<string, bool> quali)
    {
        var gestore = new AssetsManager();
        try
        {
            var pacco = Pacco(gestore, chiave);
            var dentro = gestore.LoadAssetsFileFromBundle(pacco, 0);
            foreach (var info in dentro.file.GetAssetsOfType(AssetClassID.AudioClip))
            {
                if (!quali(NomeDi(dentro, info)))
                {
                    continue;
                }

                var clip = gestore.GetBaseField(dentro, info);
                var posto = clip["m_Resource"];
                var voce = pacco.file.BlockAndDirInfo.DirectoryInfos.First(d => d.Name == Path.GetFileName(posto["m_Source"].AsString));
                var contenuto = new byte[posto["m_Size"].AsInt];
                pacco.file.DataReader.Position = voce.Offset + (long)posto["m_Offset"].AsULong;
                pacco.file.DataReader.BaseStream.ReadExactly(contenuto);
                yield return new(clip["m_Name"].AsString, Banca(contenuto, clip["m_Channels"].AsInt, clip["m_Frequency"].AsInt));
            }
        }
        finally
        {
            gestore.UnloadAll();
        }
    }

    // An FSB5 bank with one sound inside: plain 16 bit or IMA ADPCM, the two kinds the weapons use
    private static short[] Banca(byte[] b, int canali, int frequenza)
    {
        if (!b.AsSpan(0, 4).SequenceEqual("FSB5"u8))
        {
            throw new InvalidDataException("suono in un formato che non conosco");
        }

        int I(int dove) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(dove));
        var dati = b.AsSpan((I(4) == 0 ? 64 : 60) + I(12) + I(16), I(20));
        var quanti = (int)(BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(I(4) == 0 ? 64 : 60)) >> 34);
        var crudi = new short[quanti * canali];
        if (I(24) == 2)
        {
            for (var i = 0; i < crudi.Length && i * 2 + 1 < dati.Length; i++)
            {
                crudi[i] = BinaryPrimitives.ReadInt16LittleEndian(dati[(i * 2)..]);
            }
        }
        else if (I(24) == 7)
        {
            Ima(dati, canali, crudi);
        }
        else
        {
            throw new InvalidDataException($"suono di tipo {I(24)}, non lo leggo");
        }

        var lungo = (int)((long)quanti * 44100 / frequenza);
        var pronti = new short[lungo * 2];
        for (var i = 0; i < lungo; i++)
        {
            var da = (int)((long)i * frequenza / 44100) * canali;
            (pronti[i * 2], pronti[i * 2 + 1]) = (crudi[da], crudi[da + canali - 1]);
        }

        return pronti;
    }

    private static readonly int[] Salti = [-1, -1, -1, -1, 2, 4, 6, 8];
    private static readonly int[] Gradini = [7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767];

    // Blocks of 36 bytes for each channel: the first sample, then the steps to the other 63, 8 for each channel in turn
    private static void Ima(ReadOnlySpan<byte> dati, int canali, short[] esce)
    {
        for (int blocco = 0, primo = 0; (blocco + 1) * 36 * canali <= dati.Length && primo * canali < esce.Length; blocco++, primo += 64)
        {
            var b = dati.Slice(blocco * 36 * canali, 36 * canali);
            for (var c = 0; c < canali; c++)
            {
                int valore = BinaryPrimitives.ReadInt16LittleEndian(b[(c * 4)..]), gradino = Math.Clamp((int)b[c * 4 + 2], 0, 88);
                esce[primo * canali + c] = (short)valore;
                for (var n = 0; n < 63; n++)
                {
                    var doppio = b[canali * 4 + n / 8 * 4 * canali + c * 4 + n % 8 / 2];
                    var mezzo = n % 2 == 0 ? doppio & 15 : doppio >> 4;
                    var passo = Gradini[gradino];
                    var salto = (passo >> 3) + ((mezzo & 1) != 0 ? passo >> 2 : 0) + ((mezzo & 2) != 0 ? passo >> 1 : 0) + ((mezzo & 4) != 0 ? passo : 0);
                    valore = Math.Clamp(valore + ((mezzo & 8) != 0 ? -salto : salto), short.MinValue, short.MaxValue);
                    gradino = Math.Clamp(gradino + Salti[mezzo & 7], 0, 88);
                    if ((primo + n + 1) * canali + c is var dove && dove < esce.Length)
                    {
                        esce[dove] = (short)valore;
                    }
                }
            }
        }
    }
}
