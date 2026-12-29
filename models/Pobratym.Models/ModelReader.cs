using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Pobratym.Models;

/// <summary>
/// Turns an item or a piece of body into what the page draws: parts, meshes and materials in one file, textures apart.
/// Positions are turned from Unity's left-handed space to WebGL's right-handed one by flipping X.
/// </summary>
public sealed class ModelReader(GameFiles files)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // Which bundle holds each of Unity's internal files, learned while reading
    private readonly Dictionary<string, string> _homes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private Dictionary<long, string>? _shaders;

    /// <summary>Layout: length of the JSON (4 bytes), the JSON padded to a multiple of 4, then the numbers it points to.</summary>
    public byte[] ReadModel(string key)
    {
        using var session = new Session(this, key);
        var model = new ModelBuilder(session).Build();
        var header = JsonSerializer.SerializeToUtf8Bytes(model.Description, Json);
        var padded = (header.Length + 3) & ~3;
        var result = new byte[4 + padded + model.Data.Length];
        BinaryPrimitives.WriteInt32LittleEndian(result, padded);
        result.AsSpan(4, padded).Fill((byte)' ');
        header.CopyTo(result, 4);
        model.Data.CopyTo(result, 4 + padded);
        return result;
    }

    /// <summary>The texture's bytes as the graphics card wants them, from the largest size to the smallest.</summary>
    /// <param name="skip">How many bytes to leave out at the start: the largest sizes, for who draws small.</param>
    public byte[] ReadTexture(string key, string file, long id, int skip = 0)
    {
        using var session = new Session(this, key);
        var (assets, _) = session.Open(file) ?? throw new FileNotFoundException($"Texture non trovata in {key}");
        var info = assets.file.GetAssetInfo(id) ?? throw new FileNotFoundException($"Texture non trovata in {key}");
        var texture = session.Read(assets, info);
        var inline = texture["image data"].AsByteArray;
        return inline.Length > 0 ? inline[Math.Clamp(skip, 0, inline.Length)..] : session.Stream(assets, texture["m_StreamData"], skip);
    }

    internal string ShaderName(long id)
    {
        lock (_gate)
        {
            if (_shaders is null)
            {
                _shaders = [];
                if (files.Has("shaders"))
                {
                    using var session = new Session(this, "shaders");
                    var assets = session.Main;
                    var list = session.Read(assets, assets.file.GetAssetsOfType(AssetClassID.AssetBundle)[0]);
                    foreach (var entry in list["m_Container.Array"].Children)
                    {
                        _shaders[entry["second"]["asset"]["m_PathID"].AsLong] = entry["first"].AsString;
                    }
                }
            }

            return _shaders.GetValueOrDefault(id, "");
        }
    }

    /// <summary>The bundles opened to read one model; closing it releases the game's files.</summary>
    internal sealed class Session : IDisposable
    {
        private readonly ModelReader _owner;
        private readonly AssetsManager _manager = new();
        private readonly Dictionary<string, BundleFileInstance> _open = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<AssetsFileInstance, BundleFileInstance> _parents = [];

        public Session(ModelReader owner, string key)
        {
            _owner = owner;
            Key = key;
            Main = Load(OpenBundle(key), null)!;
        }

        public string Key { get; }
        public AssetsFileInstance Main { get; }
        public string ShaderName(long id) => _owner.ShaderName(id);
        public AssetTypeValueField Read(AssetsFileInstance assets, AssetFileInfo info) => _manager.GetBaseField(assets, info);

        /// <summary>Follows a pointer, also into another bundle. Null when it points to nothing or to a file that isn't there.</summary>
        public (AssetsFileInstance Assets, AssetFileInfo Info)? Follow(AssetsFileInstance from, AssetTypeValueField pointer)
        {
            var file = pointer["m_FileID"].AsInt;
            var id = pointer["m_PathID"].AsLong;
            if (id == 0)
            {
                return null;
            }

            var assets = file == 0 ? from : Open(Path.GetFileName(from.file.Metadata.Externals[file - 1].PathName))?.Assets;
            return assets?.file.GetAssetInfo(id) is { } info ? (assets, info) : null;
        }

        public (AssetsFileInstance Assets, string Key)? Open(string file)
        {
            string? known;
            lock (_owner._gate)
            {
                known = _owner._homes.GetValueOrDefault(file);
            }

            foreach (var key in known is null ? _owner.Files.WithDependencies(Key) : [known])
            {
                if (Load(OpenBundle(key), file) is { } assets)
                {
                    return (assets, key);
                }
            }

            return null;
        }

        /// <summary>Bytes that Unity keeps outside of the object, in a second file of the same bundle.</summary>
        public byte[] Stream(AssetsFileInstance assets, AssetTypeValueField place, int skip = 0)
        {
            var size = place["size"].AsInt - Math.Max(0, skip);
            if (size <= 0)
            {
                return [];
            }

            var bundle = _parents[assets].file;
            var name = Path.GetFileName(place["path"].AsString);
            var entry = bundle.BlockAndDirInfo.DirectoryInfos.First(d => d.Name == name);
            var bytes = new byte[size];
            bundle.DataReader.Position = entry.Offset + (long)place["offset"].AsULong + Math.Max(0, skip);
            bundle.DataReader.BaseStream.ReadExactly(bytes);
            return bytes;
        }

        private BundleFileInstance OpenBundle(string key)
        {
            if (!_open.TryGetValue(key, out var bundle))
            {
                var path = _owner.Files.PathOf(key);
                bundle = _open[key] = _manager.LoadBundleFile(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), path);
                lock (_owner._gate)
                {
                    foreach (var entry in bundle.file.BlockAndDirInfo.DirectoryInfos)
                    {
                        _owner._homes[entry.Name] = key;
                    }
                }
            }

            return bundle;
        }

        private AssetsFileInstance? Load(BundleFileInstance bundle, string? file)
        {
            var entries = bundle.file.BlockAndDirInfo.DirectoryInfos;
            for (var i = 0; i < entries.Count; i++)
            {
                if (file is null ? bundle.file.IsAssetsFile(i) : entries[i].Name.Equals(file, StringComparison.OrdinalIgnoreCase))
                {
                    var assets = _manager.LoadAssetsFileFromBundle(bundle, i);
                    _parents[assets] = bundle;
                    return assets;
                }
            }

            return null;
        }

        public void Dispose() => _manager.UnloadAll();
    }

    internal GameFiles Files => files;
}
