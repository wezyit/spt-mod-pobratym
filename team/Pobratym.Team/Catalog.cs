using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pobratym.Team;

/// <param name="Name">In the language asked for.</param>
/// <param name="Weight">In kilograms, with the standard plates or parts.</param>
/// <param name="Armor">Protection class, or 0.</param>
public sealed record ItemChoice(string Id, string Name, string ShortName, double Weight, int Armor);

public sealed record BuildChoice(string Id, string Name, bool Standard, double Weight);

/// <summary>A place on an item where another one goes, such as a scope rail on a weapon or the plate pocket of a vest.</summary>
/// <param name="Name">The game's name, such as "mod_scope". It is also the Slot of the item mounted there.</param>
/// <param name="Required">The item doesn't work without something here.</param>
public sealed record PartSlot(string Name, bool Required);

/// <param name="Slot">Where it is mounted on the parent.</param>
/// <param name="Model">The file with its 3D model: see <see cref="Catalog.PrefabOf"/>.</param>
public sealed record ModelPiece(string Id, string? Parent, string? Slot, string Model);

public enum SupplyKind { Medicine, Grenade }

/// <summary>
/// The game's items. At every start the server saves the ones it really has, added by other mods too, in a file that
/// can be read when it is off; before its first start only the ones in SPT_Data are known.
/// Loading takes about a second and some memory: keep one while the screen is open.
/// </summary>
public sealed class Catalog
{
    public const string FileName = "catalog.json";
    private const string EquipmentTemplate = "55d7217a4bdc2d86028b456d";
    private const string Medicine = "543be5664bdc2dd4348b4569";
    private const string Grenade = "543be6564bdc2df4348b4568";

    private static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.AllowReadingFromString, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    private readonly Dictionary<string, RawItem> _items;
    private readonly Dictionary<string, RawBuild> _builds;
    private readonly Dictionary<string, List<RawBuild>> _buildsOf;
    private readonly HashSet<string> _inHandbook;
    private readonly Dictionary<string, string> _names;
    private readonly Dictionary<string, string[]> _slotFilters;

    private Catalog(Dictionary<string, RawItem> items, Dictionary<string, RawBuild> builds, HashSet<string> inHandbook, Dictionary<string, string> names)
    {
        _items = items;
        _builds = builds;
        _inHandbook = inHandbook;
        _names = names;
        _slotFilters = items[EquipmentTemplate].Props.Slots!.ToDictionary(slot => slot.Name, slot => slot.Filter);
        _buildsOf = builds.Values
            .Where(build => build.Root is not null && build.Items.All(item => items.ContainsKey(item.Template)))
            .GroupBy(build => build.Root!.Template)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(build => build.StandardOf == group.Key).ToList());
    }

    /// <param name="sptRuntime">The folder that holds SPT_Data, such as F:\SPT\SPT_Runtime.</param>
    /// <param name="language">The game's name for the language: "it" or "en".</param>
    /// <param name="modFolder">Where the mod is, when it is not in its usual folder.</param>
    public static Catalog Load(string sptRuntime, string language = "it", string? modFolder = null)
    {
        var saved = Path.Combine(modFolder ?? Path.Combine(sptRuntime, "user", "mods", "Pobratym"), FileName);
        if (File.Exists(saved))
        {
            try
            {
                var file = Read<SavedCatalog>(saved);
                if (file.Version == SavedCatalog.Current)
                {
                    return new Catalog(file.Items, file.Builds, file.Handbook, NamesIn(file.Names, language));
                }
            }
            catch (JsonException)
            {
                // The server writes a new one at its next start
            }
        }

        var database = Path.Combine(sptRuntime, "SPT_Data", "database");
        var items = Read<Dictionary<string, RawItem>>(Path.Combine(database, "templates", "items.json"));
        var globals = Read<RawGlobals>(Path.Combine(database, "globals.json"));
        var handbook = Read<RawHandbook>(Path.Combine(database, "templates", "handbook.json"));
        var names = new[] { language, "en" }.Distinct()
            .Select(code => (code, path: Path.Combine(database, "locales", "global", code + ".json")))
            .Where(locale => File.Exists(locale.path))
            .ToDictionary(locale => locale.code, locale => Read<Dictionary<string, string>>(locale.path));
        return new Catalog(items, globals.ItemPresets, handbook.Items.Select(item => item.Id).ToHashSet(), NamesIn(names, language));
    }

    /// <summary>
    /// Saves what the server has in memory, once every mod has added its own. Items and builds are the server's objects
    /// in the same JSON as SPT_Data; only the parts used here are kept.
    /// </summary>
    /// <param name="names">For each language, the game's texts.</param>
    public static void Save(string modFolder, string itemsJson, string buildsJson, IEnumerable<string> handbook, IReadOnlyDictionary<string, Dictionary<string, string>> names)
    {
        var items = Parse<Dictionary<string, RawItem>>(itemsJson);
        var builds = Parse<Dictionary<string, RawBuild>>(buildsJson);
        var file = new SavedCatalog
        {
            Version = SavedCatalog.Current,
            Items = items,
            Builds = builds,
            Handbook = [.. handbook],
            Names = names.ToDictionary(language => language.Key, language => items.Keys.SelectMany(id => new[] { id + " Name", id + " ShortName" })
                .Concat(builds.Keys)
                .Where(key => language.Value.ContainsKey(key))
                .ToDictionary(key => key, key => language.Value[key])),
        };
        var path = Path.Combine(modFolder, FileName);
        // The panel may be reading it right now
        using (var stream = File.Create(path + ".tmp"))
        {
            JsonSerializer.Serialize(stream, file, Json);
        }

        File.Move(path + ".tmp", path, overwrite: true);
    }

    /// <summary>Items of other mods are often named in English only.</summary>
    private static Dictionary<string, string> NamesIn(Dictionary<string, Dictionary<string, string>> names, string language)
    {
        var all = new Dictionary<string, string>(names.GetValueOrDefault("en") ?? []);
        foreach (var (key, name) in names.GetValueOrDefault(language) ?? [])
        {
            if (name.Length > 0)
            {
                all[key] = name;
            }
        }

        return all;
    }

    private static T Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, Json) ?? throw new JsonException("Vuoto.");

    private static T Read<T>(string path)
    {
        using var file = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(file, Json) ?? throw new JsonException($"{path} è vuoto.");
    }

    // ---- What can be chosen ----

    public IReadOnlyList<ItemChoice> For(GearSlot slot) => Choices(id => Fits(id, slot));

    public IReadOnlyList<ItemChoice> Supplies(SupplyKind kind) => Choices(id => Is(id, kind == SupplyKind.Medicine ? Medicine : Grenade));

    /// <summary>The game's ready-made builds of a weapon, the standard one first.</summary>
    public IReadOnlyList<BuildChoice> Builds(string weapon) =>
        [.. _buildsOf.GetValueOrDefault(weapon, []).Select((build, i) =>
            new BuildChoice(build.Id, _names.GetValueOrDefault(build.Id) is { Length: > 0 } name ? name : NameOf(weapon), i == 0, WeightOf(build)))];

    /// <summary>The cartridges a weapon can fire.</summary>
    public IReadOnlyList<ItemChoice> Ammo(string weapon) => AmmoFilter(weapon) is { Length: > 0 } filter ? Choices(id => Matches(id, filter)) : [];

    /// <summary>A weapon without a chamber of its own, such as a revolver, says what it fires only in its magazine.</summary>
    private string[] AmmoFilter(string weapon) =>
        Find(weapon)?.Props.Chambers is { Length: > 0 } chambers
            ? chambers[0].Filter
            : BuildOf(weapon, null)?.Items.Select(item => _items[item.Template].Props.Cartridges?.FirstOrDefault()?.Filter).FirstOrDefault(filter => filter is not null) ?? [];

    // ---- What fits on what ----

    /// <summary>Where parts go on an item: attachments on a weapon or on another attachment, plates in a vest, visors on a helmet.</summary>
    public IReadOnlyList<PartSlot> PartsOf(string id) => [.. (Find(id)?.Props.Slots ?? []).Where(slot => !HoldsRound(slot.Name)).Select(slot => new PartSlot(slot.Name, slot.Required))];

    /// <summary>The chambers of a revolver's cylinder look like places for parts.</summary>
    internal static bool HoldsRound(string slot) => slot.StartsWith("camora", StringComparison.Ordinal);

    public IReadOnlyList<ItemChoice> PartsFor(string id, string slot) =>
        Find(id)?.Props.Slots?.FirstOrDefault(place => place.Name == slot)?.Filter is { Length: > 0 } filter ? Choices(part => Matches(part, filter)) : [];

    /// <summary>Two parts that can't be on the same weapon, even in different places.</summary>
    public bool Conflict(string one, string other) =>
        Find(one)?.Props.ConflictingItems?.Contains(other) == true || Find(other)?.Props.ConflictingItems?.Contains(one) == true;

    /// <summary>Two items that can't be worn together, such as a full-face helmet and a mask.</summary>
    public bool Clash(GearSlot slotA, string a, GearSlot slotB, string b) => Blocks(a, slotB) || Blocks(b, slotA) || Conflict(a, b);

    private bool Blocks(string item, GearSlot slot) => Find(item)?.Props is { } props && slot switch
    {
        GearSlot.ArmorVest => props.BlocksArmorVest,
        GearSlot.Earpiece => props.BlocksEarpiece,
        GearSlot.Eyewear => props.BlocksEyewear,
        GearSlot.Headwear => props.BlocksHeadwear,
        GearSlot.FaceCover => props.BlocksFaceCover,
        _ => false,
    };

    /// <summary>The file with the item's 3D model, inside StreamingAssets/Windows of the game or in the bundles of the mod that adds it.</summary>
    public string? PrefabOf(string id) => Find(id)?.Props.Prefab?.Path is { Length: > 0 } path ? path : null;

    /// <summary>
    /// What to draw to show an item with its parts, the item itself first: a weapon or a helmet in one of the ready-made builds, the
    /// standard one when none is named. Empty when it has no model.
    /// </summary>
    public IReadOnlyList<ModelPiece> ModelOf(string id, string? build = null)
    {
        if (BuildOf(id, build) is not { Root: { } root } known)
        {
            return build is null && PrefabOf(id) is { } alone ? [new ModelPiece(id, null, null, alone)] : [];
        }

        if (PrefabOf(id) is not { } model)
        {
            return [];
        }

        var pieces = new List<ModelPiece> { new(root.Id, null, null, model) };
        for (var i = 0; i < pieces.Count; i++)
        {
            var holder = pieces[i].Id;
            pieces.AddRange((from item in known.Items
                            where item.Parent == holder && item.Slot != "cartridges" && !HoldsRound(item.Slot ?? "") && pieces.All(piece => piece.Id != item.Id)
                            let path = PrefabOf(item.Template)
                            where path is not null
                            select new ModelPiece(item.Id, holder, item.Slot, path)).ToList());
        }

        return pieces;
    }

    public string NameOf(string id) => _names.GetValueOrDefault(id + " Name") is { Length: > 0 } name ? name : Find(id)?.Name ?? id;

    public bool IsWeapon(GearSlot slot) => slot is GearSlot.FirstPrimaryWeapon or GearSlot.SecondPrimaryWeapon or GearSlot.Holster;

    public bool Fits(string id, GearSlot slot) =>
        _slotFilters.TryGetValue(slot.ToString(), out var filter) && IsOffered(id) && Matches(id, filter)
        // Weapons without a ready-made build are unfinished or mounted guns; without cartridges, single-use launchers
        && (!IsWeapon(slot) || (_buildsOf.ContainsKey(id) && AmmoFilter(id).Any(IsOffered)));

    public bool IsSupply(string id) => IsOffered(id) && (Is(id, Medicine) || Is(id, Grenade));

    private IReadOnlyList<ItemChoice> Choices(Func<string, bool> wanted) =>
        [.. _items.Values.Where(item => item.Type == "Item" && IsOffered(item.Id) && wanted(item.Id))
            .Select(item => new ItemChoice(item.Id, NameOf(item.Id), _names.GetValueOrDefault(item.Id + " ShortName") ?? "", WeightWithParts(item.Id), ArmorOf(item.Id)))
            .OrderBy(choice => choice.Name, StringComparer.CurrentCultureIgnoreCase)];

    private bool IsOffered(string id) => _inHandbook.Contains(id) && Find(id) is { Type: "Item", Props.QuestItem: false };

    // ---- What the kit is made of ----

    internal RawItem? Find(string? id) => id is not null && _items.TryGetValue(id, out var item) ? item : null;

    internal bool Is(string id, string ancestor)
    {
        for (var current = Find(id); current is not null; current = Find(current.Parent))
        {
            if (current.Id == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    internal bool Matches(string id, IEnumerable<string> filter) => filter.Any(allowed => Is(id, allowed));

    /// <summary>The ready-made build of a weapon, armour, rig or helmet. Null when the item has no parts.</summary>
    internal RawBuild? BuildOf(string item, string? build)
    {
        var builds = _buildsOf.GetValueOrDefault(item);
        return build is null ? builds?.FirstOrDefault() : builds?.FirstOrDefault(candidate => candidate.Id == build);
    }

    private double WeightWithParts(string id) => BuildOf(id, null) is { } build ? WeightOf(build) : Find(id)?.Props.Weight ?? 0;

    private double WeightOf(RawBuild build) => Math.Round(build.Items.Sum(item => _items[item.Template].Props.Weight), 2);

    /// <summary>The class is written on the plates and inserts, not on the vest.</summary>
    private int ArmorOf(string id) =>
        Math.Max(Find(id)?.Props.ArmorClass ?? 0, BuildOf(id, null)?.Items.Max(item => _items[item.Template].Props.ArmorClass) ?? 0);
}

// ---- The parts of the game's files that are needed ----

internal sealed class RawItem
{
    [JsonPropertyName("_id")] public string Id { get; set; } = "";
    [JsonPropertyName("_name")] public string Name { get; set; } = "";
    [JsonPropertyName("_parent")] public string? Parent { get; set; }
    [JsonPropertyName("_type")] public string Type { get; set; } = "";
    [JsonPropertyName("_props")] public RawProps Props { get; set; } = new();
}

internal sealed class RawProps
{
    public double Weight { get; set; }
    public double Ergonomics { get; set; }
    public double Recoil { get; set; }
    public double RecoilForceUp { get; set; }
    public double RecoilForceBack { get; set; }
    public double Accuracy { get; set; }
    public double? CenterOfImpact { get; set; }
    public double Velocity { get; set; }
    public double Loudness { get; set; }
    [JsonPropertyName("bFirerate")] public double FireRate { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int StackMaxSize { get; set; }
    public bool QuestItem { get; set; }
    public bool BlocksArmorVest { get; set; }
    public bool BlocksEarpiece { get; set; }
    public bool BlocksEyewear { get; set; }
    public bool BlocksHeadwear { get; set; }
    public bool BlocksFaceCover { get; set; }
    public string[]? ConflictingItems { get; set; }
    public RawSlot[]? Slots { get; set; }
    public RawSlot[]? Chambers { get; set; }
    public RawSlot[]? Cartridges { get; set; }
    public RawGrid[]? Grids { get; set; }
    [JsonPropertyName("defAmmo")] public string? DefaultAmmo { get; set; }
    public string? ReloadMode { get; set; }
    public RawPrefab? Prefab { get; set; }
    [JsonPropertyName("armorClass")] public int ArmorClass { get; set; }
}

internal sealed class RawSlot
{
    [JsonPropertyName("_name")] public string Name { get; set; } = "";
    [JsonPropertyName("_max_count")] public int MaxCount { get; set; }
    [JsonPropertyName("_required")] public bool Required { get; set; }
    [JsonPropertyName("_props")] public RawFilters Props { get; set; } = new();

    [JsonIgnore] public string[] Filter => Props.Filters?.SelectMany(filter => filter.Filter ?? []).ToArray() ?? [];
}

internal sealed class RawPrefab
{
    [JsonPropertyName("path")] public string? Path { get; set; }
}

internal sealed class SavedCatalog
{
    public const int Current = 2;
    public int Version { get; set; }
    public Dictionary<string, RawItem> Items { get; set; } = [];
    public Dictionary<string, RawBuild> Builds { get; set; } = [];
    public HashSet<string> Handbook { get; set; } = [];
    public Dictionary<string, Dictionary<string, string>> Names { get; set; } = [];
}

internal sealed class RawGrid
{
    [JsonPropertyName("_name")] public string Name { get; set; } = "";
    [JsonPropertyName("_props")] public RawFilters Props { get; set; } = new();
}

internal sealed class RawFilters
{
    [JsonPropertyName("cellsH")] public int Columns { get; set; }
    [JsonPropertyName("cellsV")] public int Rows { get; set; }
    [JsonPropertyName("filters")] public RawFilter[]? Filters { get; set; }
}

internal sealed class RawFilter
{
    public string[]? Filter { get; set; }
    public string[]? ExcludedFilter { get; set; }
}

internal sealed class RawGlobals
{
    public Dictionary<string, RawBuild> ItemPresets { get; set; } = [];
}

internal sealed class RawBuild
{
    [JsonPropertyName("_id")] public string Id { get; set; } = "";
    [JsonPropertyName("_parent")] public string RootId { get; set; } = "";
    [JsonPropertyName("_encyclopedia")] public string? StandardOf { get; set; }
    [JsonPropertyName("_items")] public RawBuildItem[] Items { get; set; } = [];

    [JsonIgnore] public RawBuildItem? Root => Items.FirstOrDefault(item => item.Id == RootId);
}

internal sealed class RawBuildItem
{
    [JsonPropertyName("_id")] public string Id { get; set; } = "";
    [JsonPropertyName("_tpl")] public string Template { get; set; } = "";
    [JsonPropertyName("parentId")] public string? Parent { get; set; }
    [JsonPropertyName("slotId")] public string? Slot { get; set; }
}

internal sealed class RawHandbook
{
    public RawHandbookItem[] Items { get; set; } = [];
}

internal sealed class RawHandbookItem
{
    public string Id { get; set; } = "";
}
