using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pobratym.Team;

/// <summary>Something the player owns, as it is: a weapon with its attachments, a vest with its plates.</summary>
/// <param name="Id">To put in <see cref="Gear.Owned"/>.</param>
/// <param name="Worn">On the player's body, or inside something they carry.</param>
/// <param name="Weight">With what is mounted on it.</param>
public sealed record OwnedChoice(string Id, ItemChoice Item, bool Worn, double Weight);

public sealed record OwnedSupply(ItemChoice Item, int Count);

/// <param name="Loadout">With the real items in <see cref="Gear.Owned"/>, and the contents where they are.</param>
/// <param name="NewBuilds">To add to <see cref="Squad.Builds"/>: the loadout's weapons point to them.</param>
/// <param name="Differences">Sentences for the player: what a loadout can't say, so it would come out different.</param>
public sealed record Wearing(Loadout Loadout, IReadOnlyList<WeaponBuild> NewBuilds, IReadOnlyList<string> Differences);

/// <summary>What a character has in the stash and on them. It is a picture of the moment: read it again after a while.</summary>
public sealed class Belongings
{
    private static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.AllowReadingFromString };
    private readonly Dictionary<string, RawOwned> _items;
    private readonly ILookup<string, RawOwned> _inside;
    private readonly string _equipment;
    private readonly HashSet<string> _roots;

    private Belongings(IEnumerable<RawOwned> items, string equipment, string stash)
    {
        _items = items.ToDictionary(item => item.Id);
        _inside = _items.Values.Where(item => item.Parent is not null).ToLookup(item => item.Parent!);
        _equipment = equipment;
        _roots = [equipment, stash];
    }

    /// <summary>Reads a saved profile. Its game changes are written every few minutes, so with the game open it may be a little behind.</summary>
    /// <param name="scav">What their scav has on, instead of the PMC: it has no stash.</param>
    /// <exception cref="JsonException">It is not a profile with a character.</exception>
    public static Belongings Load(string sptRuntime, string profile, bool scav = false)
    {
        using var file = File.OpenRead(Path.Combine(sptRuntime, "user", "profiles", profile + ".json"));
        using var json = JsonDocument.Parse(file);
        try
        {
            var inventory = json.RootElement.GetProperty("characters").GetProperty(scav ? "scav" : "pmc").GetProperty("Inventory");
            return new Belongings(inventory.GetProperty("items").Deserialize<List<RawOwned>>(Json)!,
                inventory.GetProperty("equipment").GetString()!, scav ? "" : inventory.GetProperty("stash").GetString()!);
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
        {
            throw new JsonException("Il profilo non ha un personaggio.", e);
        }
    }

    /// <param name="itemsJson">The items of an inventory, in the profile's own JSON.</param>
    public static Belongings Parse(string itemsJson, string equipment, string stash) =>
        new(JsonSerializer.Deserialize<List<RawOwned>>(itemsJson, Json) ?? [], equipment, stash);

    /// <param name="worn">False leaves out what the player has on: teammates can't have it, the player goes into the raid with it.</param>
    public IReadOnlyList<OwnedChoice> For(GearSlot slot, Catalog catalog, bool worn)
    {
        var known = catalog.For(slot).ToDictionary(choice => choice.Id);
        return [.. _items.Values.Where(item => known.ContainsKey(item.Template) && IsLoose(item, catalog) && (worn || !IsWorn(item)))
            .Select(item => new OwnedChoice(item.Id, known[item.Template], IsWorn(item), WeightOf(item, catalog)))
            .OrderBy(choice => choice.Item.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Only what is in the stash: what the player carries is for the player.</summary>
    public IReadOnlyList<OwnedSupply> Supplies(SupplyKind kind, Catalog catalog) =>
        [.. catalog.Supplies(kind).Select(item => new OwnedSupply(item, CountInStash(item.Id))).Where(supply => supply.Count > 0)];

    /// <summary>The player's secure container and what is in it, to show it as it is. Null when they have none.</summary>
    public (string Item, IReadOnlyList<SecureThing> Things)? Secure(Catalog catalog)
    {
        if (_inside[_equipment].FirstOrDefault(item => item.Slot == Packing.Secure) is not { } box)
        {
            return null;
        }

        return (box.Template, ThingsIn(box.Id, catalog));
    }

    /// <summary>What lies in the compartments of a container.</summary>
    internal IReadOnlyList<SecureThing> ThingsIn(string container, Catalog catalog) =>
        [.. _inside[container].Where(item => item.Slot is not null && item.Place is not null).Select(item =>
            new SecureThing(item.Id, item.Template, item.Slot!, item.Place!.X, item.Place.Y, item.Place.Turned, catalog.SizeWith(item.Template, PartsOf(item, catalog))))];

    internal string Equipment => _equipment;

    internal (string Id, string Item)? Pockets =>
        _inside[_equipment].FirstOrDefault(item => item.Slot == Packing.Pockets) is { } pockets ? (pockets.Id, pockets.Template) : null;

    /// <summary>The pockets the player really has: some editions of the game have bigger ones. Null when they have none.</summary>
    public string? PocketsItem => Pockets?.Item;

    /// <summary>The special slots of those pockets, and what is in each.</summary>
    public IReadOnlyList<SpecialSlot> SpecialSlots(Catalog catalog) => Pockets is not { } pockets ? [] :
        [.. catalog.SpecialSlotsOf(pockets.Item).Select(name => _inside[pockets.Id].FirstOrDefault(item => item.Slot == name) is { } item
            ? new SpecialSlot(name, item.Id, item.Template, catalog.MustStay(item.Template) || Team.SpecialSlots.IsLocked(item)) : new SpecialSlot(name, null, null, false))];

    /// <summary>Whether it is what the kit would put there: same parts, rounds and contents, each in its place. Wear doesn't count.</summary>
    /// <param name="inside">The kit's items by parent.</param>
    internal bool LooksLike(string id, KitItem wanted, ILookup<string, KitItem> inside) =>
        _items.TryGetValue(id, out var item) && item.Count == wanted.Count && Same(item, wanted, inside);

    private bool Same(RawOwned item, KitItem wanted, ILookup<string, KitItem> inside)
    {
        if (item.Template != wanted.Template)
        {
            return false;
        }

        // The game joins the rounds of one kind that lie one on the other
        if (!Rounds(_inside[item.Id].Where(part => part.Slot == "cartridges").OrderBy(part => part.Location is { ValueKind: JsonValueKind.Number } index ? index.GetInt32() : 0).Select(part => (part.Template, part.Count)))
            .SequenceEqual(Rounds(inside[wanted.Id].Where(part => part.Slot == "cartridges").OrderBy(part => part.Index ?? 0).Select(part => (part.Template, part.Count)))))
        {
            return false;
        }

        var own = _inside[item.Id].Where(part => part.Slot != "cartridges").ToList();
        var others = inside[wanted.Id].Where(part => part.Slot != "cartridges").ToList();
        return own.Count == others.Count && others.All(other => own.Any(part =>
            string.Equals(part.Slot, other.Slot, StringComparison.OrdinalIgnoreCase) && part.Place == other.Place && part.Count == other.Count && Same(part, other, inside)));
    }

    /// <summary>For <see cref="Reuse"/>: what is in the stash, not mounted on anything.</summary>
    internal IEnumerable<RawOwned> LooseInStash(Catalog catalog) => _items.Values.Where(item => !IsWorn(item) && IsLoose(item, catalog));

    internal RawOwned? ItemOf(string id) => _items.GetValueOrDefault(id);

    internal IEnumerable<RawOwned> Inside(string id) => _inside[id];

    private static List<(string Item, int Count)> Rounds(IEnumerable<(string Item, int Count)> stacks)
    {
        var rounds = new List<(string Item, int Count)>();
        foreach (var stack in stacks)
        {
            if (rounds.Count > 0 && rounds[^1].Item == stack.Item)
            {
                rounds[^1] = (stack.Item, rounds[^1].Count + stack.Count);
            }
            else
            {
                rounds.Add(stack);
            }
        }

        return rounds;
    }

    /// <summary>What the player has on now, with what is in rig, pockets and backpack, as a loadout to start from.</summary>
    /// <param name="builds">The saved ones: a weapon that is already there is not saved twice.</param>
    public Wearing Wearing(Catalog catalog, IReadOnlyList<WeaponBuild> builds)
    {
        var loadout = new Loadout();
        var made = new List<WeaponBuild>();
        var differences = new List<string>();
        foreach (var slot in Enum.GetValues<GearSlot>())
        {
            if (_inside[_equipment].FirstOrDefault(item => item.Slot == slot.ToString()) is not { } worn)
            {
                continue;
            }

            if (!catalog.Fits(worn.Template, slot))
            {
                differences.Add($"{catalog.NameOf(worn.Template)}: non si può scegliere nel pannello.");
                continue;
            }

            // The spare magazines are among the contents, each in its place
            var gear = new Gear(worn.Template, SpareMagazines: 0, Owned: worn.Id);
            if (catalog.IsWeapon(slot))
            {
                gear = gear with { Build = BuildOf(worn).Id, Ammo = LoadedIn(worn, catalog) };
            }
            else
            {
                var plates = catalog.PlatesOf(worn.Template);
                var mounted = Mounted(worn, catalog).ToList();
                RawOwned? At(string place) => mounted.FirstOrDefault(part => string.Equals(part.Slot, place, StringComparison.OrdinalIgnoreCase));
                if (plates.Count > 0)
                {
                    gear = gear with { Plates = plates.ToDictionary(plate => plate.Name, plate => At(plate.Name)?.Template ?? "") };
                }

                if (slot == GearSlot.Headwear)
                {
                    // One with the parts of a new one needs no build
                    if (!new Armory(catalog).New(worn.Template).Parts.ToHashSet().SetEquals(PartsOn(worn)))
                    {
                        gear = gear with { Build = BuildOf(worn).Id };
                    }
                }
                else if (!SameParts(worn, plates.Select(plate => plate.Name)))
                {
                    differences.Add($"{catalog.NameOf(worn.Template)}: avrebbe gli accessori di serie, non i tuoi.");
                }
            }

            loadout.Slots[slot] = gear;
        }

        foreach (var container in new[] { nameof(GearSlot.TacticalVest), Packing.Pockets, nameof(GearSlot.Backpack) })
        {
            if (_inside[_equipment].FirstOrDefault(item => item.Slot == container) is not { } worn)
            {
                continue;
            }

            foreach (var item in _inside[worn.Id].Where(item => item.Slot is not null && item.Place is not null))
            {
                if (!catalog.CanCarry(item.Template))
                {
                    differences.Add($"{catalog.NameOf(item.Template)}: non si può copiare.");
                    continue;
                }

                var isMagazine = catalog.Find(item.Template)!.Props.Cartridges is { Length: > 0 };
                loadout.Contents.Add(new Content(item.Template, container, item.Slot!, item.Place!.X, item.Place.Y, item.Place.Turned, item.Count,
                    isMagazine ? LoadedIn(item, catalog) ?? "" : null) { Loads = isMagazine ? LoadsIn(item, catalog) : null });
                if (!SameParts(item, []))
                {
                    differences.Add($"{catalog.NameOf(item.Template)}: avrebbe gli accessori di serie, non i tuoi.");
                }

                var mounted = Mounted(item, catalog).Select(part => part.Id).ToHashSet();
                if (_inside[item.Id].Any(inner => !mounted.Contains(inner.Id) && inner.Place is not null))
                {
                    differences.Add($"{catalog.NameOf(item.Template)}: sarebbe vuoto, senza quello che c'è dentro.");
                }
            }
        }

        return new Wearing(loadout, made, differences);

        WeaponBuild BuildOf(RawOwned weapon)
        {
            var build = new WeaponBuild { Weapon = weapon.Template, Name = $"{catalog.NameOf(weapon.Template)} (addosso)" };
            build.Parts = PartsOn(weapon);
            var parts = build.Parts.ToHashSet();
            if (builds.Concat(made).FirstOrDefault(other => other.Weapon == build.Weapon && parts.SetEquals(other.Parts)) is { } saved)
            {
                return saved;
            }

            made.Add(build);
            return build;
        }

        // What is sewn in a helmet is not a part that was chosen
        List<BuildPart> PartsOn(RawOwned holder)
        {
            var parts = new List<BuildPart>();
            Add(holder, "");
            return parts;

            void Add(RawOwned item, string place)
            {
                foreach (var part in Mounted(item, catalog).Where(part => part.Slot!.StartsWith("mod_", StringComparison.Ordinal)))
                {
                    parts.Add(new BuildPart(place + part.Slot, part.Template));
                    Add(part, place + part.Slot + "/");
                }
            }
        }

        // Whether it has just what a new one comes with, plates aside
        bool SameParts(RawOwned item, IEnumerable<string> except)
        {
            var skip = except.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ready = catalog.BuildOf(item.Template, null);
            var standard = ready?.Items.Where(part => part.Id != ready.RootId && IsPart(part.Slot, part.Parent == ready.RootId)).Select(part => part.Template) ?? [];
            var own = Mounted(item, catalog).Where(part => IsPart(part.Slot, true)).SelectMany(part => PartsOf(part, catalog).Prepend(part.Template));
            return own.Order(StringComparer.Ordinal).SequenceEqual(standard.Order(StringComparer.Ordinal));

            bool IsPart(string? slot, bool first) => slot is not null && slot != "cartridges" && !slot.StartsWith("patron_in", StringComparison.Ordinal)
                && !Catalog.HoldsRound(slot) && !(first && skip.Contains(slot));
        }
    }

    private IEnumerable<string> PartsOf(RawOwned item, Catalog catalog) => Mounted(item, catalog).SelectMany(part => PartsOf(part, catalog).Prepend(part.Template));

    /// <summary>One of this kind in the stash, not mounted on anything and not promised to someone else.</summary>
    public string? FindInStash(string template, IReadOnlySet<string> taken, Catalog catalog) =>
        _items.Values.FirstOrDefault(item => item.Template == template && !taken.Contains(item.Id) && !IsWorn(item) && IsLoose(item, catalog))?.Id;

    /// <summary>The same, for something that has to be empty.</summary>
    public string? FindEmptyInStash(string template, IReadOnlySet<string> taken, Catalog catalog) =>
        _items.Values.FirstOrDefault(item => item.Template == template && !taken.Contains(item.Id) && !IsWorn(item) && IsLoose(item, catalog) && !_inside[item.Id].Any())?.Id;

    public int CountInStash(string template) => _items.Values.Where(item => item.Template == template && !IsWorn(item) && IsReachable(item)).Sum(item => item.Count);

    /// <summary>The slot of the body it is in right now, if any.</summary>
    public bool IsInSlot(string id, GearSlot slot) => _items.TryGetValue(id, out var item) && item.Parent == _equipment && item.Slot == slot.ToString();

    public string? InSlot(GearSlot slot) => _inside[_equipment].FirstOrDefault(item => item.Slot == slot.ToString())?.Id;

    public string? TemplateOf(string id) => _items.GetValueOrDefault(id)?.Template;

    /// <summary>
    /// The very item that was chosen, or one of the same kind if it is not there any more.
    /// </summary>
    internal RawOwned? Find(Gear gear, IReadOnlySet<string> taken, Catalog catalog, bool worn)
    {
        bool Free(RawOwned item) => item.Template == gear.Item && !taken.Contains(item.Id) && IsLoose(item, catalog) && (worn || !IsWorn(item));
        return gear.Owned is not null && _items.TryGetValue(gear.Owned, out var chosen) && Free(chosen) ? chosen : _items.Values.FirstOrDefault(Free);
    }

    /// <summary>What is mounted on an item, but not what is kept in its pockets.</summary>
    internal IEnumerable<RawOwned> Mounted(RawOwned item, Catalog catalog)
    {
        var places = (catalog.Find(item.Template)?.Props.Slots ?? []).Select(slot => slot.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return _inside[item.Id].Where(part => part.Slot is not null && places.Contains(part.Slot));
    }

    /// <summary>The cartridge that is in the magazine or in the chamber.</summary>
    internal string? LoadedIn(RawOwned weapon, Catalog catalog)
    {
        var parts = new List<RawOwned> { weapon };
        for (var i = 0; i < parts.Count; i++)
        {
            parts.AddRange(Mounted(parts[i], catalog));
        }

        return parts.SelectMany(part => _inside[part.Id])
            .FirstOrDefault(round => round.Slot == "cartridges" || round.Slot?.StartsWith("patron_in", StringComparison.Ordinal) == true || round.Slot?.StartsWith("camora", StringComparison.Ordinal) == true)?.Template;
    }

    /// <summary>What is in a magazine from the bottom, or null when one kind of round fills it, or when it is empty.</summary>
    private IReadOnlyList<Load>? LoadsIn(RawOwned magazine, Catalog catalog)
    {
        var loads = new List<Load>();
        foreach (var rounds in _inside[magazine.Id].Where(round => round.Slot == "cartridges")
            .OrderBy(round => round.Location is { ValueKind: JsonValueKind.Number } index ? index.GetInt32() : 0))
        {
            if (loads.Count > 0 && loads[^1].Ammo == rounds.Template)
            {
                loads[^1] = loads[^1] with { Count = loads[^1].Count + rounds.Count };
            }
            else
            {
                loads.Add(new Load(rounds.Template, rounds.Count));
            }
        }

        return loads.Count == 0 || (loads.Count == 1 && loads[0].Count >= catalog.CapacityOf(magazine.Template)) ? null : loads;
    }

    private double WeightOf(RawOwned item, Catalog catalog) =>
        Math.Round((catalog.Find(item.Template)?.Props.Weight ?? 0) + Mounted(item, catalog).Sum(part => WeightOf(part, catalog)), 2);

    private bool IsWorn(RawOwned item)
    {
        for (var current = item; current is not null; current = Above(current))
        {
            if (current.Parent == _equipment)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>In the stash or on the body, not for example in the box of the quest items.</summary>
    private bool IsReachable(RawOwned item)
    {
        for (var current = item; current is not null; current = Above(current))
        {
            if (current.Parent is not null && _roots.Contains(current.Parent))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Not mounted on something else.</summary>
    private bool IsLoose(RawOwned item, Catalog catalog) =>
        IsReachable(item) && (Above(item) is not { } above || Mounted(above, catalog).All(part => part.Id != item.Id));

    private RawOwned? Above(RawOwned item) => item.Parent is null || _roots.Contains(item.Parent) ? null : _items.GetValueOrDefault(item.Parent);
}

/// <summary>Remembers what has already been given in this raid: two teammates can't have the same rifle.</summary>
public sealed class Lending(Belongings owner)
{
    private readonly HashSet<string> _taken = [];
    private readonly Dictionary<string, int> _given = [];

    internal Belongings Owner => owner;

    internal RawOwned? Take(Gear gear, Catalog catalog)
    {
        var item = owner.Find(gear, _taken, catalog, worn: false);
        if (item is not null)
        {
            _taken.Add(item.Id);
        }

        return item;
    }

    internal bool TakeSupply(string template)
    {
        var given = _given.GetValueOrDefault(template);
        if (given >= owner.CountInStash(template))
        {
            return false;
        }

        _given[template] = given + 1;
        return true;
    }
}

internal sealed class RawOwned
{
    [JsonPropertyName("_id")] public string Id { get; set; } = "";
    [JsonPropertyName("_tpl")] public string Template { get; set; } = "";
    [JsonPropertyName("parentId")] public string? Parent { get; set; }
    [JsonPropertyName("slotId")] public string? Slot { get; set; }
    // A number for rounds in a magazine, an object for what lies in a grid
    [JsonPropertyName("location")] public JsonElement? Location { get; set; }
    /// <summary>Wear, stack size and all the rest, as the profile has it.</summary>
    [JsonPropertyName("upd")] public JsonElement? State { get; set; }

    [JsonIgnore]
    public KitPlace? Place => Location is { ValueKind: JsonValueKind.Object } place && place.TryGetProperty("x", out var x) && place.TryGetProperty("y", out var y)
        ? new KitPlace(x.GetInt32(), y.GetInt32(), place.TryGetProperty("r", out var r) && (r.ValueKind == JsonValueKind.Number ? r.GetInt32() == 1 : r.ValueKind == JsonValueKind.String && r.GetString() is "Vertical" or "1"))
        : null;

    /// <summary>In a magazine.</summary>
    [JsonIgnore]
    public int? Index => Location is { ValueKind: JsonValueKind.Number } index ? index.GetInt32() : null;

    [JsonIgnore]
    public int Count => State is { ValueKind: JsonValueKind.Object } state && state.TryGetProperty("StackObjectsCount", out var count)
        && count.ValueKind == JsonValueKind.Number ? (int)count.GetDouble() : 1;
}
