using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pobratym.Team;

/// <param name="Name">In the language asked for.</param>
/// <param name="Weight">In kilograms, with the standard plates or parts.</param>
/// <param name="Armor">Protection class, or 0.</param>
public sealed record ItemChoice(string Id, string Name, string ShortName, double Weight, int Armor);

public sealed record BuildChoice(string Id, string Name, bool Standard, double Weight);

public enum SupplyKind { Medicine, Grenade }

/// <summary>
/// The game's items, read from SPT_Data. Loading takes about a second and some memory: keep one while the
/// screen is open. Items added by other mods are not in these files, so they are not offered.
/// </summary>
public sealed class Catalog
{
    private const string EquipmentTemplate = "55d7217a4bdc2d86028b456d";
    private const string Medicine = "543be5664bdc2dd4348b4569";
    private const string Grenade = "543be6564bdc2df4348b4568";

    private static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.AllowReadingFromString };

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
    /// <param name="language">The game's name for the language, such as "it" or "en".</param>
    public static Catalog Load(string sptRuntime, string language = "it")
    {
        var database = Path.Combine(sptRuntime, "SPT_Data", "database");
        var items = Read<Dictionary<string, RawItem>>(Path.Combine(database, "templates", "items.json"));
        var globals = Read<RawGlobals>(Path.Combine(database, "globals.json"));
        var handbook = Read<RawHandbook>(Path.Combine(database, "templates", "handbook.json"));
        var locales = Path.Combine(database, "locales", "global");
        var locale = Path.Combine(locales, language + ".json");
        var names = Read<Dictionary<string, string>>(File.Exists(locale) ? locale : Path.Combine(locales, "en.json"));
        return new Catalog(items, globals.ItemPresets, handbook.Items.Select(item => item.Id).ToHashSet(), names);
    }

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
    [JsonPropertyName("armorClass")] public int ArmorClass { get; set; }
}

internal sealed class RawSlot
{
    [JsonPropertyName("_name")] public string Name { get; set; } = "";
    [JsonPropertyName("_max_count")] public int MaxCount { get; set; }
    [JsonPropertyName("_props")] public RawFilters Props { get; set; } = new();

    public string[] Filter => Props.Filters?.SelectMany(filter => filter.Filter ?? []).ToArray() ?? [];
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

    public RawBuildItem? Root => Items.FirstOrDefault(item => item.Id == RootId);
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
