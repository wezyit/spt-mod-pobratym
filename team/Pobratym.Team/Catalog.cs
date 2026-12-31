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

/// <param name="Standard">The plate that comes with it, null when the place is empty. What else fits is in <see cref="Catalog.PartsFor"/>.</param>
public sealed record PlateSlot(string Name, bool Required, string? Standard);

public sealed record Category(string Id, string Name);

/// <param name="Slot">Where it is mounted on the parent.</param>
/// <param name="Model">The file with its 3D model: see <see cref="Catalog.PrefabOf"/>.</param>
public sealed record ModelPiece(string Id, string? Parent, string? Slot, string Model);

/// <param name="Damage">Of one projectile, on flesh.</param>
/// <param name="Penetration">About ten for each armour class it goes through.</param>
/// <param name="ArmorDamage">Percent.</param>
/// <param name="Projectiles">More than one for buckshot.</param>
public sealed record RoundStats(int Damage, int Penetration, int ArmorDamage, int Projectiles);

public enum SupplyKind { Medicine, Grenade }

/// <summary>
/// The game's items. At every start the server saves the ones it really has, added by other mods too, in a file that
/// can be read when it is off; before its first start only the ones in SPT_Data are known.
/// Loading takes about a second and some memory: keep one while the screen is open.
/// </summary>
public sealed class Catalog
{
    public const string FileName = "catalog.json";
    /// <summary>The bones that every character of the game shares.</summary>
    public const string Skeleton = "assets/content/characters/character/skeleton.bundle";
    private const string EquipmentTemplate = "55d7217a4bdc2d86028b456d";
    private const string Medicine = "543be5664bdc2dd4348b4569";
    private const string Grenade = "543be6564bdc2df4348b4568";

    private static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.AllowReadingFromString, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    private readonly Dictionary<string, RawItem> _items;
    private readonly Dictionary<string, RawBuild> _builds;
    private readonly Dictionary<string, List<RawBuild>> _buildsOf;
    private readonly Dictionary<string, string> _inHandbook;
    private readonly Dictionary<string, string> _categories;
    private readonly Dictionary<string, RawClothing> _clothes;
    private readonly Dictionary<string, string> _names;
    private readonly Dictionary<string, double> _prices;
    private readonly Dictionary<string, string[]> _slotFilters;

    private Catalog(Dictionary<string, RawItem> items, Dictionary<string, RawBuild> builds, Dictionary<string, string> inHandbook, Dictionary<string, string> categories,
        Dictionary<string, RawClothing> clothes, Dictionary<string, string> names, Dictionary<string, double> prices)
    {
        _items = items;
        _builds = builds;
        _inHandbook = inHandbook;
        _categories = categories;
        _clothes = clothes;
        _names = names;
        _prices = prices;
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
                    return new Catalog(file.Items, file.Builds, file.Handbook, file.Categories, file.Clothes, NamesIn(file.Names, language), file.Prices);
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
        var customization = Path.Combine(database, "templates", "customization.json");
        var clothes = File.Exists(customization) ? Wearable(Read<Dictionary<string, RawClothing>>(customization)) : [];
        return new Catalog(items, globals.ItemPresets, handbook.CategoryOfItems(), handbook.Parents(), clothes, NamesIn(names, language), handbook.Prices());
    }

    /// <summary>
    /// Saves what the server has in memory, once every mod has added its own. Items, builds, handbook and clothes are the server's objects
    /// in the same JSON as SPT_Data; only the parts used here are kept.
    /// </summary>
    /// <param name="names">For each language, the game's texts.</param>
    public static void Save(string modFolder, string itemsJson, string buildsJson, string handbookJson, string clothesJson,
        IReadOnlyDictionary<string, Dictionary<string, string>> names)
    {
        var items = Parse<Dictionary<string, RawItem>>(itemsJson);
        var builds = Parse<Dictionary<string, RawBuild>>(buildsJson);
        var handbook = Parse<RawHandbook>(handbookJson);
        var clothes = Wearable(Parse<Dictionary<string, RawClothing>>(clothesJson));
        var file = new SavedCatalog
        {
            Version = SavedCatalog.Current,
            Items = items,
            Builds = builds,
            Handbook = handbook.CategoryOfItems(),
            Categories = handbook.Parents(),
            Prices = handbook.Prices(),
            Clothes = clothes,
            Names = names.ToDictionary(language => language.Key, language => items.Keys.Concat(clothes.Keys).SelectMany(id => new[] { id + " Name", id + " ShortName" })
                .Concat(builds.Keys).Concat(handbook.Categories.Select(category => category.Id))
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

    /// <summary>The cartridges that a magazine takes, whatever weapon it is for. A few of them may be for another weapon that shares it.</summary>
    public IReadOnlyList<ItemChoice> AmmoIn(string magazine) => RoundsFilter(magazine) is { Length: > 0 } filter ? Choices(id => Matches(id, filter)) : [];

    /// <summary>How many rounds a magazine holds; 0 for what is not a magazine.</summary>
    public int CapacityOf(string magazine) => Find(magazine)?.Props is not { } props ? 0
        : props.Slots?.Count(slot => HoldsRound(slot.Name)) is > 0 and var chambers ? chambers : props.Cartridges?.FirstOrDefault()?.MaxCount ?? 0;

    /// <summary>Null for what is not a cartridge.</summary>
    public RoundStats? StatsOfRound(string ammo) => Find(ammo)?.Props is { Damage: > 0 } props && Is(ammo, "5485a8684bdc2da71d8b4567")
        ? new RoundStats((int)props.Damage, (int)props.PenetrationPower, (int)props.ArmorDamage, Math.Max(1, props.ProjectileCount)) : null;

    internal bool TakesRound(string magazine, string ammo) => Find(ammo) is not null && Matches(ammo, RoundsFilter(magazine));

    private string[] RoundsFilter(string magazine) => Find(magazine)?.Props is not { } props ? []
        : props.Slots?.FirstOrDefault(slot => HoldsRound(slot.Name))?.Filter ?? props.Cartridges?.FirstOrDefault()?.Filter ?? [];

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

    /// <summary>The same for things with parts of their own: a visor gets in the way of glasses even when the helmet does not.</summary>
    internal bool Clash(GearSlot slotA, IEnumerable<string> a, GearSlot slotB, IEnumerable<string> b) => a.Any(one => b.Any(other => Clash(slotA, one, slotB, other)));

    public bool IsHelmet(string id) => Fits(id, GearSlot.Headwear);

    internal bool Blocks(string item, GearSlot slot) => Find(item)?.Props is { } props && slot switch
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
        if (_clothes.GetValueOrDefault(id) is { } garment)
        {
            return PiecesOf(garment);
        }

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

    /// <summary>A garment or a head has no shape of its own: it hangs on the skeleton, which comes first. The slot says how to frame it.</summary>
    private IReadOnlyList<ModelPiece> PiecesOf(RawClothing garment)
    {
        var (kind, part) = garment.Parent switch { Uppers => ("busto", garment.Props.Body), Lowers => ("gambe", garment.Props.Feet), Heads => ("testa", garment.Id), _ => ("", null) };
        return ClothingModel(part) is { } model ? [new(Skeleton, null, "scheletro", Skeleton), new(garment.Id, Skeleton, kind, model)] : [];
    }

    /// <summary>The same for a weapon put together in the armory. The id of each part is its place, the weapon's is empty.</summary>
    public IReadOnlyList<ModelPiece> ModelOf(WeaponBuild build)
    {
        if (PrefabOf(build.Weapon) is not { } weapon)
        {
            return [];
        }

        var pieces = new List<ModelPiece> { new("", null, null, weapon) };
        foreach (var part in build.Parts.OrderBy(part => part.Place.Count(letter => letter == '/')))
        {
            var cut = part.Place.LastIndexOf('/');
            var parent = cut < 0 ? "" : part.Place[..cut];
            if (pieces.Any(piece => piece.Id == parent) && PrefabOf(part.Item) is { } model)
            {
                pieces.Add(new ModelPiece(part.Place, parent, part.Place[(cut + 1)..], model));
            }
        }

        return pieces;
    }

    // ---- Containers, plates and categories ----

    /// <summary>The compartments of a rig, a backpack or the pockets. What fits where is a matter for <see cref="Packing"/>.</summary>
    public IReadOnlyList<GridSize> GridsOf(string id) => [.. (Find(id)?.Props.Grids ?? []).Select(grid => new GridSize(grid.Name, grid.Props.Columns, grid.Props.Rows))];

    /// <summary>The compartments of the pockets that teammates have. The player's own: <see cref="GridsOf"/> of <see cref="Belongings.PocketsItem"/>.</summary>
    public IReadOnlyList<GridSize> PocketGrids => GridsOf(KitBuilder.PocketsTemplate);

    /// <summary>Whether it has a stock that folds, or is one.</summary>
    public bool CanFold(string id) => Find(id)?.Props.Foldable == true;

    // ---- Special slots ----

    /// <summary>The names of the special slots of some pockets, such as "SpecialSlot1".</summary>
    /// <param name="pockets">See <see cref="Belongings.PocketsItem"/>.</param>
    public IReadOnlyList<string> SpecialSlotsOf(string pockets) => [.. (Find(pockets)?.Props.Slots ?? []).Where(slot => slot.Name.StartsWith("SpecialSlot", StringComparison.Ordinal)).Select(slot => slot.Name)];

    /// <summary>What can be put in a special slot. Not what only a quest gives, such as the story's key cards.</summary>
    public IReadOnlyList<ItemChoice> ForSpecial(string pockets, string slot) => Choices(id => FitsSpecial(id, pockets, slot));

    public bool FitsSpecial(string id, string pockets, string slot) => IsOffered(id) && Find(id)!.Props is { IsUnbuyable: false, IsUnremovable: false }
        && SpecialSlotsOf(pockets).Contains(slot) && Matches(id, Find(pockets)!.Props.Slots!.First(place => place.Name == slot).Filter);

    /// <summary>The game doesn't let the player take it out of a special slot.</summary>
    internal bool MustStay(string id) => Find(id)?.Props is not { QuestItem: false, IsUnremovable: false };

    /// <summary>Cells it takes with its parts mounted and nothing folded, in one of the ready-made builds, the standard one when none is named.</summary>
    public Cells SizeOf(string id, string? build = null) => SizeWith(id, (BuildOf(id, build)?.Items ?? []).Where(part => part.Template != id).Select(part => part.Template));

    /// <summary>With the parts that are really mounted on it.</summary>
    internal Cells SizeWith(string id, IEnumerable<string> parts)
    {
        if (Find(id)?.Props is not { } props)
        {
            return new Cells(1, 1);
        }

        // As the game counts it: on each side the part that sticks out most, plus the ones that always add their own
        int left = 0, right = 0, up = 0, down = 0, width = 0, height = 0;
        foreach (var part in parts.Select(Find).OfType<RawItem>().Select(part => part.Props))
        {
            if (part.ExtraSizeForceAdd)
            {
                width += part.ExtraSizeLeft + part.ExtraSizeRight;
                height += part.ExtraSizeUp + part.ExtraSizeDown;
                continue;
            }

            left = Math.Max(left, part.ExtraSizeLeft);
            right = Math.Max(right, part.ExtraSizeRight);
            up = Math.Max(up, part.ExtraSizeUp);
            down = Math.Max(down, part.ExtraSizeDown);
        }

        return new Cells(props.Width + left + right + width, props.Height + up + down + height);
    }

    /// <summary>The secure containers a player can have: not the bosses' or the developers' ones.</summary>
    public IReadOnlyList<ItemChoice> SecureContainers() => [.. Choices(IsSecureContainer).OrderBy(choice => GridsOf(choice.Id).Sum(grid => grid.Columns * grid.Rows))];

    public bool IsSecureContainer(string id) => IsOffered(id) && Is(id, "5448bf274bdc2dfc2f8b456a") && GridsOf(id).Sum(grid => grid.Columns * grid.Rows) is > 0 and < 50;

    /// <summary>Where the plates go in an armour or a plate carrier. The inserts that are sewn in are not here.</summary>
    public IReadOnlyList<PlateSlot> PlatesOf(string id) =>
        [.. (Find(id)?.Props.Slots ?? []).Where(slot => slot.IsPlate && !slot.IsLocked)
            .Select(slot => new PlateSlot(slot.Name, slot.Required, BuildOf(id, null)?.Items.FirstOrDefault(part => part.Slot == slot.Name && part.Parent == BuildOf(id, null)!.RootId)?.Template))];

    /// <summary>What is sewn in and can't be taken out, such as the shell of a helmet: without it nothing protects.</summary>
    public IReadOnlyList<(string Slot, string Item)> SewnIn(string id)
    {
        var ready = BuildOf(id, null);
        return [.. (Find(id)?.Props.Slots ?? []).Where(slot => slot.IsLocked)
            .Select(slot => (slot.Name, Item: ready?.Items.FirstOrDefault(part => part.Parent == ready.RootId && string.Equals(part.Slot, slot.Name, StringComparison.OrdinalIgnoreCase))?.Template
                // A few helmets have no build in the game's files
                ?? slot.Filter.FirstOrDefault(part => Find(part) is not null)))
            .Where(insert => insert.Item is not null).Select(insert => (insert.Name, insert.Item!))];
    }

    /// <summary>The magazines that can go in a weapon.</summary>
    public IReadOnlyList<ItemChoice> MagazinesFor(string weapon) => PartsFor(weapon, "mod_magazine");

    /// <summary>The handbook's categories of an item, from the widest: "Equipaggiamento", "Zaini". Empty when it is not in the handbook.</summary>
    public IReadOnlyList<Category> CategoryOf(string id)
    {
        var path = new List<Category>();
        for (var current = _inHandbook.GetValueOrDefault(id); current is { Length: > 0 } && path.All(category => category.Id != current); current = _categories.GetValueOrDefault(current))
        {
            path.Insert(0, new Category(current, _names.GetValueOrDefault(current) is { Length: > 0 } name ? name : current));
        }

        return path;
    }

    /// <summary>Everything that can be put in a container, with <see cref="CategoryOf"/> to sort it. It takes a moment: keep it.</summary>
    public IReadOnlyList<ItemChoice> Carriable() => Choices(CanCarry);

    /// <summary>How many of it make one pile, such as 60 rounds: 1 for what does not pile up.</summary>
    public int StackOf(string id) => Math.Max(1, Find(id)?.Props.StackMaxSize ?? 1);

    /// <summary>The rounds a weapon fires when none are chosen. Null when the game names none.</summary>
    public string? DefaultAmmoOf(string weapon) => Find(weapon)?.Props.DefaultAmmo;

    public bool CanCarry(string id) => IsOffered(id) && Find(id)!.Props is { Width: > 0, Height: > 0 };

    // ---- Clothes ----

    private const string Uppers = "5cd944ca1388ce03a44dc2a4";
    private const string Lowers = "5cd944d01388ce000a659df9";
    private const string Heads = "5cc085e214c02e000c6bea67";

    /// <summary>Only the parts used here: clothes, and the bodies, hands and feet they are made of.</summary>
    private static Dictionary<string, RawClothing> Wearable(Dictionary<string, RawClothing> all) =>
        all.Where(pair => pair.Value.Type == "Item" && pair.Value.Parent is Uppers or Lowers or Heads or "5cc0868e14c02e000c6bea68" or "5cc0869814c02e000a4cad94" or "5cc086a314c02e000c6bea69")
            .ToDictionary(pair => pair.Key, pair => pair.Value);

    /// <param name="side">"Usec", "Bear" or "Savage": see <see cref="SideOf"/>.</param>
    public IReadOnlyList<ClothingChoice> Clothes(ClothingKind kind, string side) =>
        [.. _clothes.Values.Where(piece => CanWear(piece, kind, side))
            .Select(piece => new ClothingChoice(piece.Id, _names.GetValueOrDefault(piece.Id + " Name") is { Length: > 0 } name ? name : piece.Name.Replace('_', ' '),
                ClothingModel(kind switch { ClothingKind.Upper => piece.Props.Body, ClothingKind.Lower => piece.Props.Feet, _ => piece.Id })))
            .OrderBy(choice => choice.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>The side whose clothes a teammate wears.</summary>
    public static string SideOf(Teammate mate, bool scav) => scav ? "Savage" : mate.Origin == MateOrigin.Russian ? "Bear" : "Usec";

    public BodyParts BodyOf(Outfit outfit, string side)
    {
        var upper = Worn(outfit.Upper, ClothingKind.Upper);
        return new BodyParts(Worn(outfit.Head, ClothingKind.Head)?.Id, upper?.Props.Body, upper?.Props.Hands, Worn(outfit.Lower, ClothingKind.Lower)?.Props.Feet);

        RawClothing? Worn(string? id, ClothingKind kind) => id is not null && _clothes.GetValueOrDefault(id) is { } piece && CanWear(piece, kind, side) ? piece : null;
    }

    private bool CanWear(RawClothing piece, ClothingKind kind, string side) =>
        piece.Parent == (kind switch { ClothingKind.Upper => Uppers, ClothingKind.Lower => Lowers, _ => Heads }) && piece.Props.Side?.Contains(side) == true
        && kind switch
        {
            // Hands are what the player would see in a first person view; without them the arms may be missing
            ClothingKind.Upper => Exists(piece.Props.Body) && Exists(piece.Props.Hands),
            ClothingKind.Lower => Exists(piece.Props.Feet),
            // A boss's face, a zombie's or a dummy's is not a teammate's
            _ => !new[] { "boss", "zombie", "mannequin", "nonmesh", "killa", "dealmaker" }.Any(word => piece.Name.Contains(word, StringComparison.OrdinalIgnoreCase)),
        };

    private bool Exists(string? part) => part is not null && _clothes.ContainsKey(part);

    private string? ClothingModel(string? part) =>
        part is not null && _clothes.GetValueOrDefault(part)?.Props.Prefab is { ValueKind: JsonValueKind.Object } prefab
        && prefab.TryGetProperty("path", out var path) && path.GetString() is { Length: > 0 } model ? model : null;

    /// <summary>In roubles, by the handbook. 0 when it is not there.</summary>
    public double PriceOf(string id) => _prices.GetValueOrDefault(id);

    /// <summary>With the parts it usually comes with: a weapon alone is only its receiver.</summary>
    public double PriceWithParts(string id) => BuildOf(id, null) is { } ready ? ready.Items.Sum(part => PriceOf(part.Template)) : PriceOf(id);

    public string ShortNameOf(string id) => _names.GetValueOrDefault(id + " ShortName") is { Length: > 0 } name ? name : NameOf(id);

    public string NameOf(string id) => _names.GetValueOrDefault(id + " Name") is { Length: > 0 } name ? name : Find(id)?.Name ?? id;

    public bool IsWeapon(GearSlot slot) => slot is GearSlot.FirstPrimaryWeapon or GearSlot.SecondPrimaryWeapon or GearSlot.Holster;

    internal bool IsGun(string id) => Is(id, "5422acb9af1c889c16000029");

    public bool Fits(string id, GearSlot slot) =>
        _slotFilters.TryGetValue(slot.ToString(), out var filter) && IsOffered(id) && Matches(id, filter)
        // Weapons without a ready-made build are unfinished or mounted guns; without cartridges, single-use launchers
        && (!IsWeapon(slot) || (_buildsOf.ContainsKey(id) && AmmoFilter(id).Any(IsOffered)));

    public bool IsSupply(string id) => IsOffered(id) && (Is(id, Medicine) || Is(id, Grenade));

    private IReadOnlyList<ItemChoice> Choices(Func<string, bool> wanted) =>
        [.. _items.Values.Where(item => item.Type == "Item" && IsOffered(item.Id) && wanted(item.Id))
            .Select(item => new ItemChoice(item.Id, NameOf(item.Id), _names.GetValueOrDefault(item.Id + " ShortName") ?? "", WeightWithParts(item.Id), ArmorOf(item.Id)))
            .OrderBy(choice => choice.Name, StringComparer.CurrentCultureIgnoreCase)];

    private bool IsOffered(string id) => _inHandbook.ContainsKey(id) && Find(id) is { Type: "Item", Props.QuestItem: false };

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
    public int ExtraSizeLeft { get; set; }
    public int ExtraSizeRight { get; set; }
    public int ExtraSizeUp { get; set; }
    public int ExtraSizeDown { get; set; }
    public bool ExtraSizeForceAdd { get; set; }
    public bool Foldable { get; set; }
    /// <summary>The place of the part that folds, empty when the item folds by itself.</summary>
    public string? FoldedSlot { get; set; }
    public int SizeReduceRight { get; set; }
    public double MaxDurability { get; set; }
    public bool QuestItem { get; set; }
    public bool IsUnbuyable { get; set; }
    public bool IsUnremovable { get; set; }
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
    // Only for cartridges
    public double Damage { get; set; }
    public double PenetrationPower { get; set; }
    public double ArmorDamage { get; set; }
    public int ProjectileCount { get; set; }
    [JsonPropertyName("defAmmo")] public string? DefaultAmmo { get; set; }
    public string? ReloadMode { get; set; }
    public RawPrefab? Prefab { get; set; }
    [JsonPropertyName("armorClass")] public int ArmorClass { get; set; }
    [JsonPropertyName("armorColliders")] public string[]? Protects { get; set; }
    [JsonPropertyName("weaponErgonomicPenalty")] public double ErgonomicsPenalty { get; set; }
    [JsonPropertyName("mousePenalty")] public double TurningPenalty { get; set; }
    [JsonPropertyName("speedPenaltyPercent")] public double SpeedPenalty { get; set; }
    public string? DeafStrength { get; set; }
}

internal sealed class RawSlot
{
    [JsonPropertyName("_name")] public string Name { get; set; } = "";
    [JsonPropertyName("_max_count")] public int MaxCount { get; set; }
    [JsonPropertyName("_required")] public bool Required { get; set; }
    [JsonPropertyName("_isPlateSlot")] public bool IsPlate { get; set; }
    [JsonPropertyName("_props")] public RawFilters Props { get; set; } = new();

    [JsonIgnore] public bool IsLocked => Props.Filters?.Any(filter => filter.Locked) == true;
    [JsonIgnore] public string[] Filter => Props.Filters?.SelectMany(filter => filter.Filter ?? []).ToArray() ?? [];
}

internal sealed class RawPrefab
{
    [JsonPropertyName("path")] public string? Path { get; set; }
}

internal sealed class SavedCatalog
{
    public const int Current = 7;
    public int Version { get; set; }
    public Dictionary<string, RawItem> Items { get; set; } = [];
    public Dictionary<string, RawBuild> Builds { get; set; } = [];
    /// <summary>The category of each item.</summary>
    public Dictionary<string, string> Handbook { get; set; } = [];
    /// <summary>What each item is worth in roubles.</summary>
    public Dictionary<string, double> Prices { get; set; } = [];
    /// <summary>The wider one of each category, "" for the widest.</summary>
    public Dictionary<string, string> Categories { get; set; } = [];
    public Dictionary<string, RawClothing> Clothes { get; set; } = [];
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
    [JsonPropertyName("locked")] public bool Locked { get; set; }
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
    /// <summary>A player's build with the stock folded. The game's own are never.</summary>
    [JsonIgnore] public bool Folded { get; set; }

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
    public RawHandbookItem[] Categories { get; set; } = [];

    // Another mod may have added the same item twice
    public Dictionary<string, string> CategoryOfItems() => Items.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First().ParentId ?? "");

    public Dictionary<string, double> Prices() => Items.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First().Price ?? 0);

    public Dictionary<string, string> Parents() => Categories.GroupBy(category => category.Id).ToDictionary(group => group.Key, group => group.First().ParentId ?? "");
}

internal sealed class RawHandbookItem
{
    public string Id { get; set; } = "";
    public string? ParentId { get; set; }
    /// <summary>Only for items.</summary>
    public double? Price { get; set; }
}
