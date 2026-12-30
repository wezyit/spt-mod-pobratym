using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Pobratym.Models;

internal sealed record Part(string Name, int Parent, float[] Position, float[] Rotation, float[] Scale, bool Hidden);

/// <param name="Bones">Paths in the skeleton, for what bends with the body.</param>
/// <param name="Variants">Other shapes of the same piece, such as a backpack worn over armour.</param>
/// <param name="Worn">True when it is only for the body, false when only for the item by itself, null when for both.</param>
internal sealed record Drawn(int Part, int Mesh, int[] Materials, string[]? Bones, Dictionary<string, int>? Variants, bool? Worn);

internal sealed record Slice(int Start, int Count);

internal sealed record Shape(
    string Name, int Vertices, int Position, int? Normal, int? Tangent, int? Uv, int? Weights, int? Joints, int Index, bool Wide, int Indices, Slice[] Groups,
    float[][]? BindPoses);

internal sealed record Picture(string Bundle, string File, string Id, string Name, int Width, int Height, int Format, int Sizes, bool Color);

internal sealed record Paint(string Name, string Shader, float[] Color, int? Map, int? Normal, int? Gloss, Dictionary<string, float> Values);

/// <summary>How the game turns the item for its own icon, seen from the front, and how wide the lens is, in degrees.</summary>
internal sealed record Icon(float[] Rotation, float Lens);

internal sealed record Description(List<Part> Parts, List<Drawn> Drawn, List<Shape> Shapes, List<Paint> Paints, List<Picture> Pictures, Icon? Icon, List<Fold>? Folds = null);

/// <summary>Walks a prefab and collects what is needed to draw it at full detail.</summary>
internal sealed class ModelBuilder(ModelReader.Session session)
{
    private readonly List<Part> _parts = [];
    private readonly List<Drawn> _drawn = [];
    private readonly List<Shape> _shapes = [];
    private readonly List<Paint> _paints = [];
    private readonly List<Picture> _pictures = [];
    private readonly Dictionary<(AssetsFileInstance, long), int> _seen = [];
    private readonly MemoryStream _data = new();

    // What the game's own components say about the prefab
    private readonly HashSet<long> _lowDetail = [];
    private readonly Dictionary<long, string[]> _bones = [];
    private readonly Dictionary<long, Dictionary<string, AssetTypeValueField>> _variants = [];
    private readonly Dictionary<long, Icon> _icons = [];
    private long _loot, _dress, _weapon;
    private AssetTypeValueField? _controller;

    public (Description Description, byte[] Data) Build()
    {
        var assets = session.Main;
        var root = FindRoot(assets);
        ReadComponents(assets);
        var icon = _icons.TryGetValue(root, out var own) ? own : _icons.Values.FirstOrDefault();
        if (_weapon != 0)
        {
            // A weapon's prefab is an empty box that names its model
            root = _weapon;
        }

        Walk(assets, root, -1, null);
        return (new Description(_parts, _drawn, _shapes, _paints, _pictures, icon, ReadFolds(assets)), _data.ToArray());
    }

    private List<Fold>? ReadFolds(AssetsFileInstance assets)
    {
        if (_controller is null)
        {
            return null;
        }

        try
        {
            return new StockPoses(session).Read(assets, _controller, _parts);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or KeyNotFoundException or NotSupportedException or NullReferenceException or ArgumentException or IndexOutOfRangeException)
        {
            // Animations that can't be read leave the weapon as its prefab is
            return null;
        }
    }

    private long FindRoot(AssetsFileInstance assets)
    {
        var name = Path.GetFileNameWithoutExtension(session.Key);
        var list = session.Read(assets, assets.file.GetAssetsOfType(AssetClassID.AssetBundle)[0])["m_Container.Array"].Children
            .Select(e => (Name: e["first"].AsString, Id: e["second"]["asset"]["m_PathID"].AsLong))
            .Where(e => assets.file.GetAssetInfo(e.Id)?.TypeId == (int)AssetClassID.GameObject).ToArray();
        return list.Length == 0
            ? throw new InvalidDataException($"{session.Key} non contiene un modello")
            : list.OrderByDescending(e => Path.GetFileNameWithoutExtension(e.Name).Equals(name, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(e => e.Name.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)).First().Id;
    }

    private void ReadComponents(AssetsFileInstance assets)
    {
        foreach (var info in assets.file.GetAssetsOfType(AssetClassID.LODGroup))
        {
            var levels = session.Read(assets, info)["m_LODs.Array"].Children
                .Select(l => l["renderers.Array"].Children.Select(r => r["renderer"]["m_PathID"].AsLong).ToArray()).ToArray();
            foreach (var renderer in levels.Skip(1).SelectMany(l => l).Except(levels.FirstOrDefault() ?? []))
            {
                _lowDetail.Add(renderer);
            }
        }

        var skins = new Dictionary<long, long>();
        var skinVariants = new List<(long Skin, Dictionary<string, AssetTypeValueField> Shapes)>();
        foreach (var info in assets.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
        {
            var script = session.Read(assets, info);
            if (Has(script, "_bonePaths"))
            {
                var renderer = script["_skinnedMeshRenderer"]["m_PathID"].AsLong;
                _bones[renderer] = script["_bonePaths.Array"].Children.Select(b => b.AsString).ToArray();
                skins[info.PathId] = renderer;
            }
            else if (Has(script, "Skin") && Has(script, "Data"))
            {
                skinVariants.Add((script["Skin"]["m_PathID"].AsLong, Shapes(script["Data"])));
            }
            else if (Has(script, "_meshFilter") && Has(script, "_data"))
            {
                _variants[script["_meshFilter"]["m_PathID"].AsLong] = Shapes(script["_data"]);
            }
            else if (Has(script, "LootPrefab") && Has(script, "DressPrefab"))
            {
                _loot = script["LootPrefab"]["m_PathID"].AsLong;
                _dress = script["DressPrefab"]["m_PathID"].AsLong;
            }
            else if (Has(script, "pivotRotation") && Has(script["Icon"], "rotation"))
            {
                _icons[script["m_GameObject"]["m_PathID"].AsLong] = new Icon(Turn(script["Icon"]["rotation"]), script["Icon"]["perspective"].AsFloat);
            }
            else if (Has(script, "_weaponObject"))
            {
                _weapon = script["_weaponObject"]["m_PathID"].AsLong;
                _controller = Has(script, "_originalAnimatorController") ? script["_originalAnimatorController"] : null;
            }
        }

        foreach (var (skin, shapes) in skinVariants)
        {
            if (skins.TryGetValue(skin, out var renderer))
            {
                _variants[renderer] = shapes;
            }
        }
    }

    private static bool Has(AssetTypeValueField field, string name) => !field[name].IsDummy;

    private static Dictionary<string, AssetTypeValueField> Shapes(AssetTypeValueField data) =>
        data.Children.Where(c => Has(c, "m_PathID")).ToDictionary(c => c.FieldName, c => c);

    private void Walk(AssetsFileInstance assets, long objectId, int parent, bool? worn)
    {
        var thing = session.Read(assets, assets.file.GetAssetInfo(objectId));
        worn = objectId == _dress ? true : objectId == _loot ? false : worn;
        var components = thing["m_Component.Array"].Children
            .Select(c => c["component"]["m_PathID"].AsLong).Select(assets.file.GetAssetInfo).Where(i => i is not null).ToArray();
        var place = session.Read(assets, components.First(c => c.TypeId is (int)AssetClassID.Transform or (int)AssetClassID.RectTransform));

        var index = _parts.Count;
        // The dressed version is switched off in the file and the game switches it on, so its flag means nothing
        _parts.Add(new Part(thing["m_Name"].AsString, parent, Point(place["m_LocalPosition"]), Turn(place["m_LocalRotation"]), Size(place["m_LocalScale"]),
            !thing["m_IsActive"].AsBool && objectId != _dress && objectId != _loot));

        long filter = 0;
        AssetTypeValueField? mesh = null;
        foreach (var component in components)
        {
            if (component.TypeId == (int)AssetClassID.MeshFilter)
            {
                filter = component.PathId;
                mesh = session.Read(assets, component)["m_Mesh"];
            }
        }

        foreach (var component in components)
        {
            if (component.TypeId is (int)AssetClassID.MeshRenderer or (int)AssetClassID.SkinnedMeshRenderer && !_lowDetail.Contains(component.PathId))
            {
                var renderer = session.Read(assets, component);
                var skinned = component.TypeId == (int)AssetClassID.SkinnedMeshRenderer;
                // 3: the piece only casts a shadow
                if (renderer["m_Enabled"].AsBool && renderer["m_CastShadows"].AsInt != 3 && AddShape(assets, skinned ? renderer["m_Mesh"] : mesh) is { } shape)
                {
                    var paints = renderer["m_Materials.Array"].Children.Select(m => AddPaint(assets, m)).ToArray();
                    var variants = _variants.GetValueOrDefault(skinned ? component.PathId : filter)?
                        .Select(v => (v.Key, Shape: AddShape(assets, v.Value))).Where(v => v.Shape is not null).ToDictionary(v => v.Key, v => v.Shape!.Value);
                    _drawn.Add(new Drawn(index, shape, paints, _bones.GetValueOrDefault(component.PathId), variants, worn));
                }
            }
        }

        foreach (var child in place["m_Children.Array"].Children)
        {
            var transform = session.Read(assets, assets.file.GetAssetInfo(child["m_PathID"].AsLong));
            Walk(assets, transform["m_GameObject"]["m_PathID"].AsLong, index, worn);
        }
    }

    private int? AddShape(AssetsFileInstance from, AssetTypeValueField? pointer)
    {
        if (pointer is null || session.Follow(from, pointer) is not var (assets, info))
        {
            return null;
        }

        if (_seen.TryGetValue((assets, info.PathId), out var known))
        {
            return known;
        }

        var shape = new MeshReader(_data).Read(session.Read(assets, info), place => session.Stream(assets, place));
        if (shape is null)
        {
            return null;
        }

        _shapes.Add(shape);
        return _seen[(assets, info.PathId)] = _shapes.Count - 1;
    }

    private int AddPaint(AssetsFileInstance from, AssetTypeValueField pointer)
    {
        if (session.Follow(from, pointer) is not var (assets, info))
        {
            return -1;
        }

        if (_seen.TryGetValue((assets, info.PathId), out var known))
        {
            return known;
        }

        var material = session.Read(assets, info);
        var saved = material["m_SavedProperties"];
        var textures = saved["m_TexEnvs.Array"].Children.ToDictionary(t => t["first"].AsString, t => t["second"]["m_Texture"]);
        var colors = saved["m_Colors.Array"].Children.ToDictionary(c => c["first"].AsString, c => c["second"]);
        var values = saved["m_Floats.Array"].Children.ToDictionary(f => f["first"].AsString, f => f["second"].AsFloat);
        int? Texture(params string[] names) => names.Select(n => textures.TryGetValue(n, out var t) ? AddPicture(assets, t) : null).FirstOrDefault(t => t is not null);
        var color = colors.GetValueOrDefault("_Color");
        string[] kept = ["_Glossness", "_Specularness", "_Glossiness", "_Metallic", "_Cutoff", "_Mode", "_BumpScale"];
        _paints.Add(new Paint(material["m_Name"].AsString, session.ShaderName(material["m_Shader"]["m_PathID"].AsLong),
            color is null ? [1, 1, 1, 1] : [color["r"].AsFloat, color["g"].AsFloat, color["b"].AsFloat, color["a"].AsFloat],
            Texture("_MainTex", "_BaseMap"), Texture("_BumpMap", "_NormalMap"), Texture("_SpecMap", "_SpecGlossMap"),
            kept.Where(values.ContainsKey).ToDictionary(k => k, k => values[k])));
        return _seen[(assets, info.PathId)] = _paints.Count - 1;
    }

    private int? AddPicture(AssetsFileInstance from, AssetTypeValueField pointer)
    {
        if (session.Follow(from, pointer) is not var (assets, info) || info.TypeId != (int)AssetClassID.Texture2D)
        {
            return null;
        }

        if (_seen.TryGetValue((assets, info.PathId), out var known))
        {
            return known;
        }

        var texture = session.Read(assets, info);
        // The number is sent as text: JavaScript would round it
        _pictures.Add(new Picture(session.Key, assets.name, info.PathId.ToString(), texture["m_Name"].AsString, texture["m_Width"].AsInt, texture["m_Height"].AsInt,
            texture["m_TextureFormat"].AsInt, texture["m_MipCount"].AsInt, texture["m_ColorSpace"].AsInt == 1));
        return _seen[(assets, info.PathId)] = _pictures.Count - 1;
    }

    private static float[] Point(AssetTypeValueField v) => [-v["x"].AsFloat, v["y"].AsFloat, v["z"].AsFloat];
    private static float[] Turn(AssetTypeValueField q) => [q["x"].AsFloat, -q["y"].AsFloat, -q["z"].AsFloat, q["w"].AsFloat];
    private static float[] Size(AssetTypeValueField v) => [v["x"].AsFloat, v["y"].AsFloat, v["z"].AsFloat];
}
