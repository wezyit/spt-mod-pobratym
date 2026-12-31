using System.Collections.Concurrent;
using System.Numerics;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Pobratym.Models;

namespace Prova;

public enum TipoFonte { Torcia, Laser, Spia }

/// <summary>Something that gives light on a part, in one of its modes. Dove and Verso are those of the closed weapon.</summary>
/// <param name="Angolo">Of the whole cone, in degrees.</param>
/// <param name="Fascio">The picture the lamp throws.</param>
public sealed record Fonte(int Pezzo, int Modo, TipoFonte Tipo, bool Infrarossa, Vector3 Dove, Vector3 Verso, Vector3 Colore, float Forza, float Portata, float Angolo, Immagine? Fascio);

public enum TipoMira { Ottica, Punto, Ferro, Spalla }

/// <summary>A place where the eye goes to aim.</summary>
/// <param name="Lente">Middle of the lens one looks through.</param>
/// <param name="Campi">What a scope sees in each of its modes: the whole angle, in degrees.</param>
public sealed record Mira(int Pezzo, TipoMira Tipo, string Nome, Vector3 Occhio, Vector3 Avanti, Vector3 Su, Vector3 Lente = default, float RaggioLente = 0,
    IReadOnlyList<float>? Campi = null, Immagine? Segno = null, Vector3 Colore = default);

/// <summary>What the game says of a sight, a lamp or a laser, by where it is in the prefab.</summary>
public sealed record Scheda(IReadOnlyList<(string Via, TipoFonte Tipo, Vector3 Colore, float Forza, float Portata, float Angolo, Immagine? Fascio)> Fonti,
    IReadOnlyDictionary<int, float> Campi, Immagine? Segno, Vector3 Colore)
{
    /// <summary>The number in "mode_001", the game's name for each way a part can be set.</summary>
    public static int? Modo(string nome) => nome.Length == 8 && nome.StartsWith("mode_", StringComparison.Ordinal) && int.TryParse(nome[5..], out var n) ? n : null;

    public static Scheda Leggi(GameFiles file, string chiave, ConcurrentDictionary<string, Lazy<Immagine?>> immagini)
    {
        var gestore = new AssetsManager();
        try
        {
            var lettore = new ModelReader(file);
            var aperti = new Dictionary<string, AssetsFileInstance>(StringComparer.OrdinalIgnoreCase);
            var coda = new Queue<string>(file.WithDependencies(chiave).Where(file.Has));
            AssetsFileInstance? primo = null;
            AssetsFileInstance? Apri(string cab)
            {
                while (!aperti.ContainsKey(cab) && coda.TryDequeue(out var k))
                {
                    var via = file.PathOf(k);
                    var pacco = gestore.LoadBundleFile(new FileStream(via, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), via);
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

            (AssetsFileInstance Casa, AssetTypeValueField Dati, long Id)? Segui(AssetsFileInstance da, AssetTypeValueField punta)
            {
                var (quale, id) = (punta["m_FileID"].AsInt, punta["m_PathID"].AsLong);
                var dove = id == 0 ? null : quale == 0 ? da : Apri(Path.GetFileName(da.file.Metadata.Externals[quale - 1].PathName));
                return dove?.file.GetAssetInfo(id) is { } info ? (dove, gestore.GetBaseField(dove, info), id) : null;
            }

            Immagine? Figura(AssetsFileInstance da, AssetTypeValueField? punta, bool colore)
            {
                if (punta is null || Segui(da, punta) is not var (casa, t, id) || t["m_TextureFormat"].IsDummy)
                {
                    return null;
                }

                var nome = $"{casa.name}/{id}/{colore}";
                return immagini.GetOrAdd(nome, _ => new(() => Immagini.Prepara(nome, t["m_Width"].AsInt, t["m_Height"].AsInt, t["m_TextureFormat"].AsInt, t["m_MipCount"].AsInt, colore,
                    lettore.ReadTexture(chiave, casa.name, id)))).Value;
            }

            Apri("");
            var tutto = primo!;
            Vector3 Tinta(AssetTypeValueField c) => new(c["r"].AsFloat, c["g"].AsFloat, c["b"].AsFloat);
            AssetTypeValueField? Voce(AssetTypeValueField materiale, string elenco, string nome) =>
                materiale["m_SavedProperties"][elenco]["Array"].Children.FirstOrDefault(v => v["first"].AsString == nome)?["second"];

            // From a component up to the root, names joined as in a path
            string Via(AssetTypeValueField componente)
            {
                var nomi = new List<string>();
                var cosa = Segui(tutto, componente["m_GameObject"])?.Dati;
                while (cosa is not null)
                {
                    nomi.Insert(0, cosa["m_Name"].AsString);
                    var posto = Segui(tutto, cosa["m_Component.Array"].Children[0]["component"])!.Value.Dati;
                    cosa = Segui(tutto, posto["m_Father"]) is { } padre ? Segui(tutto, padre.Dati["m_GameObject"])?.Dati : null;
                }

                return string.Join('/', nomi);
            }

            var fonti = new List<(string, TipoFonte, Vector3, float, float, float, Immagine?)>();
            foreach (var luce in tutto.file.GetAssetsOfType(AssetClassID.Light).Select(i => gestore.GetBaseField(tutto, i)))
            {
                // Type 0 is a cone, 2 a point: the small light of a "laser on" lamp
                var cono = luce["m_Type"].AsInt == 0;
                fonti.Add((Via(luce), cono ? TipoFonte.Torcia : TipoFonte.Spia, Tinta(luce["m_Color"]), luce["m_Intensity"].AsFloat, luce["m_Range"].AsFloat, luce["m_SpotAngle"].AsFloat,
                    cono ? Figura(tutto, luce["m_Cookie"], false) : null));
            }

            var campi = new Dictionary<int, float>();
            foreach (var copione in tutto.file.GetAssetsOfType(AssetClassID.MonoBehaviour).Select(i => gestore.GetBaseField(tutto, i)))
            {
                if (!copione["BeamMaterial"].IsDummy)
                {
                    var colore = Segui(tutto, copione["BeamMaterial"]) is { } m && Voce(m.Dati, "m_Colors", "_Color") is { } c ? Tinta(c) : new(1, 0, 0);
                    fonti.Add((Via(copione), TipoFonte.Laser, colore, copione["LightIntensity"].AsFloat, copione["MaxDistance"].AsFloat, 0, null));
                }
                else if (!copione["_opticSettings"].IsDummy && Segui(tutto, copione["_opticSettings"]) is { } vede && Via(copione).Split('/').Select(Modo).LastOrDefault(m => m is not null) is { } modo)
                {
                    campi[modo] = vede.Dati["_camera"]["_discrete"]["_fieldOfView"].AsFloat;
                }
            }

            Immagine? segno = null;
            var tintaSegno = new Vector3(1, 0, 0);
            foreach (var materiale in tutto.file.GetAssetsOfType(AssetClassID.Material).Select(i => gestore.GetBaseField(tutto, i)))
            {
                if (Voce(materiale, "m_TexEnvs", "_MarkTex") is { } marca && Figura(tutto, marca["m_Texture"], false) is { } trovata)
                {
                    segno = trovata;
                    tintaSegno = Voce(materiale, "m_Colors", "_Color") is { } c ? Tinta(c) : tintaSegno;
                }
            }

            return new(fonti, campi, segno, tintaSegno);
        }
        finally
        {
            gestore.UnloadAll();
        }
    }
}
