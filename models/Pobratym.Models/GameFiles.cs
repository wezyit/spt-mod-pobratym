using System.Text.Json;

namespace Pobratym.Models;

/// <summary>Finds the bundles of the game and of the installed mods on this PC. Nothing is copied: the models are read from here each time.</summary>
public sealed class GameFiles
{
    private readonly Dictionary<string, Entry> _bundles = new(StringComparer.OrdinalIgnoreCase);

    private sealed record Entry(string Path, string[] Dependencies);

    /// <param name="sptFolder">The folder with EscapeFromTarkov_Data and SPT_Runtime.</param>
    public GameFiles(string sptFolder)
    {
        var game = Path.Combine(sptFolder, "EscapeFromTarkov_Data", "StreamingAssets", "Windows");
        using (var list = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(game, "Windows.json"))))
        {
            foreach (var bundle in list.RootElement.EnumerateObject())
            {
                _bundles[bundle.Name] = new Entry(Inside(game, bundle.Name), Strings(bundle.Value, "Dependencies"));
            }
        }

        var mods = Path.Combine(sptFolder, "SPT_Runtime", "user", "mods");
        foreach (var mod in Directory.Exists(mods) ? Directory.GetDirectories(mods) : [])
        {
            AddMod(mod);
        }
    }

    /// <summary>Mods that couldn't be read, with the reason: their items have no preview.</summary>
    public List<string> Problems { get; } = [];

    public bool Has(string key) => _bundles.TryGetValue(key, out var entry) && File.Exists(entry.Path);

    public string PathOf(string key) => _bundles.TryGetValue(key, out var entry)
        ? entry.Path
        : throw new FileNotFoundException($"Nessun file per il modello {key}");

    /// <summary>When the file was last changed, by a game update or a new version of the mod.</summary>
    public DateTime ChangedAt(string key) => Has(key) ? File.GetLastWriteTimeUtc(_bundles[key].Path) : default;

    /// <summary>The bundle itself and all it may take meshes, materials and textures from, nearest first.</summary>
    public IEnumerable<string> WithDependencies(string key)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { key };
        var queue = new Queue<string>(seen);
        while (queue.TryDequeue(out var next))
        {
            if (!Has(next))
            {
                continue;
            }

            yield return next;
            foreach (var dependency in _bundles[next].Dependencies)
            {
                if (seen.Add(dependency))
                {
                    queue.Enqueue(dependency);
                }
            }
        }
    }

    // SPT mods list their bundles in bundles.json and keep them under bundles/
    private void AddMod(string mod)
    {
        var file = Path.Combine(mod, "bundles.json");
        if (!File.Exists(file))
        {
            return;
        }

        try
        {
            using var list = JsonDocument.Parse(File.ReadAllBytes(file), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            foreach (var bundle in list.RootElement.GetProperty("manifest").EnumerateArray())
            {
                var key = bundle.GetProperty("key").GetString()!;
                _bundles[key] = new Entry(Inside(Path.Combine(mod, "bundles"), key), Strings(bundle, "dependencyKeys"));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or InvalidDataException)
        {
            Problems.Add($"{Path.GetFileName(mod)}: {e.Message}");
        }
    }

    private static string[] Strings(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Select(d => d.GetString()!).ToArray() : [];

    /// <summary>A name in a mod's list must not lead out of its folder.</summary>
    private static string Inside(string folder, string name)
    {
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, name.Replace('\\', '/')));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : throw new InvalidDataException($"percorso non valido: {name}");
    }
}
