using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pobratym.Team;

/// <summary>The game's own pin and lock: its automatic sorting leaves alone what has one, and so do we.</summary>
public enum StashPin { Free, Pinned, Locked }

/// <summary>Something that lies in the stash or in a container kept there. What is mounted on it goes with it.</summary>
/// <param name="Container">Id of the item it lies in, or of the stash.</param>
/// <param name="Grid">The compartment.</param>
/// <param name="X">-1 when the profile gives it no place: the game finds one by itself.</param>
public sealed record StashThing(string Id, string Item, string Container, string Grid, int X, int Y, bool Turned, int Count, StashPin Pin)
{
    public bool IsPlaced => X >= 0;
    public bool IsProtected => Pin != StashPin.Free;
}

/// <summary>What never changes of a thing while the player tidies up.</summary>
/// <param name="Size">As it lies when it is not turned.</param>
/// <param name="Value">In roubles for one piece, with what is mounted on it.</param>
/// <param name="Condition">From 0 to 1, or null for what doesn't wear out.</param>
/// <param name="Tag">The name the player gave it in the game.</param>
/// <param name="Kind">Things with the same one can make one pile.</param>
/// <param name="Picture">For weapons, <see cref="WeaponBuild.ToPicture"/> with the parts that are really on it.</param>
public sealed record StashFacts(Cells Size, double Value, double? Condition, string? Tag, string Kind, bool FoundInRaid, string? Picture);

public sealed record StashRoom(string Container, string Grid, int X, int Y, bool Turned);

/// <summary>
/// The stash as the player is arranging it. It never changes: each move gives another one, so going back is keeping the old one.
/// Only a <see cref="StashOrder"/> given to the server changes the game.
/// </summary>
public sealed class Stash
{
    public const string MainGrid = "hideout";
    private readonly Fixed _fixed;
    private readonly Lazy<ILookup<string, StashThing>> _inside;

    private sealed record Fixed(string Root, string RootItem, int ExtraRows, Catalog Catalog, IReadOnlyDictionary<string, StashFacts> Facts, IReadOnlyList<ArmourPiece> Armour);

    private Stash(Fixed facts, ImmutableDictionary<string, StashThing> things, ImmutableDictionary<string, StashThing> thrown)
    {
        _fixed = facts;
        Things = things;
        Thrown = thrown;
        _inside = new(() => Things.Values.ToLookup(thing => thing.Container));
    }

    public string Root => _fixed.Root;
    public ImmutableDictionary<string, StashThing> Things { get; }
    /// <summary>What the player has thrown away and all that was in it, as it was then. Piles that were joined to others are not here.</summary>
    public ImmutableDictionary<string, StashThing> Thrown { get; }

    /// <summary>Vests and rigs that protect: first what the player has on, which is not among the <see cref="Things"/>. As they were when the stash was read.</summary>
    public IReadOnlyList<ArmourPiece> Armour => _fixed.Armour;

    /// <summary>
    /// Whether this is something to repair where it is, without being a thing of the stash: a vest the player has on, or a plate in one.
    /// </summary>
    internal ArmourPiece? HolderOf(string id) => Armour.FirstOrDefault(piece => (piece.Slot is not null && piece.Id == id) || piece.Plates.Any(plate => plate.Id == id));

    /// <summary>Reads a saved profile, which with the game open may be a little behind.</summary>
    /// <exception cref="JsonException">It is not a profile with a character.</exception>
    public static Stash Load(string sptRuntime, string profile, Catalog catalog)
    {
        using var file = File.OpenRead(Path.Combine(sptRuntime, "user", "profiles", profile + ".json"));
        using var json = JsonDocument.Parse(file);
        try
        {
            var pmc = json.RootElement.GetProperty("characters").GetProperty("pmc");
            var inventory = pmc.GetProperty("Inventory");
            var rows = 0;
            if (pmc.TryGetProperty("Bonuses", out var bonuses) && bonuses.ValueKind == JsonValueKind.Array)
            {
                // Only the first one counts, as in the server
                rows = bonuses.EnumerateArray().Where(bonus => bonus.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "StashRows")
                    .Select(bonus => bonus.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Number ? (int)value.GetDouble() : 0).FirstOrDefault();
            }

            return Parse(inventory.GetProperty("items").GetRawText(), inventory.GetProperty("stash").GetString()!, rows, catalog,
                inventory.TryGetProperty("equipment", out var equipment) ? equipment.GetString() : null);
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
        {
            throw new JsonException("Il profilo non ha un personaggio.", e);
        }
    }

    /// <param name="itemsJson">The items of an inventory, in the profile's own JSON.</param>
    /// <param name="extraRows">Rows the player has gained besides the stash's own.</param>
    /// <param name="equipment">Id of what the player's body is in the inventory, to know what they have on.</param>
    public static Stash Parse(string itemsJson, string stash, int extraRows, Catalog catalog, string? equipment = null)
    {
        var all = JsonSerializer.Deserialize<List<RawOwned>>(itemsJson, new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString }) ?? [];
        var inside = all.Where(item => item.Parent is not null).ToLookup(item => item.Parent!);
        var root = all.FirstOrDefault(item => item.Id == stash) ?? throw new JsonException("Il profilo non ha uno stash.");
        var things = ImmutableDictionary.CreateBuilder<string, StashThing>();
        var facts = new Dictionary<string, StashFacts>();
        var open = new Queue<(string Id, HashSet<string> Grids)>([(stash, [MainGrid, .. catalog.GridsOf(root.Template).Select(grid => grid.Name)])]);
        while (open.TryDequeue(out var container))
        {
            foreach (var item in inside[container.Id].Where(item => item.Slot is not null && container.Grids.Contains(item.Slot)))
            {
                var place = item.Place;
                if (!things.TryAdd(item.Id, new StashThing(item.Id, item.Template, container.Id, item.Slot!, place?.X ?? -1, place?.Y ?? -1, place?.Turned ?? false, item.Count, PinOf(item))))
                {
                    continue;
                }

                facts[item.Id] = FactsOf(item);
                if (catalog.GridsOf(item.Template) is { Count: > 0 } grids)
                {
                    open.Enqueue((item.Id, [.. grids.Select(grid => grid.Name)]));
                }
            }
        }

        return new Stash(new Fixed(stash, root.Template, extraRows, catalog, facts, ArmourOf()), things.ToImmutable(), ImmutableDictionary<string, StashThing>.Empty);

        IReadOnlyList<ArmourPiece> ArmourOf()
        {
            var worn = equipment is null ? [] : inside[equipment].Where(item => Enum.TryParse<GearSlot>(item.Slot, out var slot) && slot is GearSlot.ArmorVest or GearSlot.TacticalVest)
                .Select(item => (Item: item, Slot: (GearSlot?)Enum.Parse<GearSlot>(item.Slot!)));
            var kept = all.Where(item => things.ContainsKey(item.Id) && (catalog.Fits(item.Template, GearSlot.ArmorVest) || catalog.Fits(item.Template, GearSlot.TacticalVest)))
                .Select(item => (Item: item, Slot: (GearSlot?)null)).OrderBy(item => catalog.NameOf(item.Item.Template), StringComparer.CurrentCultureIgnoreCase);
            return [.. worn.Concat(kept).Select(item => PieceOf(item.Item, item.Slot)).OfType<ArmourPiece>()];
        }

        ArmourPiece? PieceOf(RawOwned item, GearSlot? slot)
        {
            // Mods write the names of the places in their own way
            var places = catalog.PlatesOf(item.Template).ToDictionary(plate => plate.Name, StringComparer.OrdinalIgnoreCase);
            var sewn = catalog.SewnIn(item.Template).Select(insert => insert.Slot).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var inserts = inside[item.Id].Where(part => part.Slot is not null && sewn.Contains(part.Slot)).Prepend(item).Select(WearOf).OfType<Wear>().ToList();
            if (places.Count == 0 && inserts.Count == 0)
            {
                return null;
            }

            var grids = catalog.GridsOf(item.Template).Select(grid => grid.Name).ToHashSet();
            return new ArmourPiece(item.Id, item.Template, slot, Text(item, "Tag", "Name"),
                inserts.Count == 0 ? null : new Wear(inserts.Sum(wear => wear.Now), inserts.Sum(wear => wear.Most), inserts.Sum(wear => wear.New)),
                [.. inside[item.Id].Where(part => part.Slot is not null && places.ContainsKey(part.Slot))
                    .Select(part => new ArmourPlate(part.Id, part.Template, places[part.Slot!].Name, WearOf(part) ?? new Wear(1, 1, 1)))],
                [.. inside[item.Id].Where(thing => thing.Slot is not null && grids.Contains(thing.Slot) && thing.Place is not null)
                    .Select(thing => new SecureThing(thing.Id, thing.Template, thing.Slot!, thing.Place!.X, thing.Place.Y, thing.Place.Turned, SizeOf(thing, inside, catalog)))]);
        }

        Wear? WearOf(RawOwned item)
        {
            if (catalog.Find(item.Template)?.Props is not { MaxDurability: > 0 and var whole, ArmorClass: > 0 })
            {
                return null;
            }

            // Nothing written means that it was never hit
            var most = Number(item, "Repairable", "MaxDurability") ?? whole;
            return new Wear(Math.Min(Number(item, "Repairable", "Durability") ?? most, most), most, whole);
        }

        StashFacts FactsOf(RawOwned item)
        {
            var parts = new List<RawOwned> { item };
            var gridsOf = catalog.GridsOf(item.Template).Select(grid => grid.Name).ToHashSet();
            for (var i = 0; i < parts.Count; i++)
            {
                parts.AddRange(inside[parts[i].Id].Where(part => i > 0 || part.Slot is null || !gridsOf.Contains(part.Slot)));
            }

            double now = 0, whole = 0;
            foreach (var part in parts)
            {
                if (Number(part, "Repairable", "Durability") is { } durability && catalog.Find(part.Template)?.Props.MaxDurability is > 0 and var most)
                {
                    now += durability;
                    whole += most;
                }
            }

            string? PictureOf(RawOwned weapon)
            {
                var build = new WeaponBuild { Weapon = weapon.Template };
                Add(weapon.Id, "");
                return build.Parts.Count == 0 ? null : build.ToPicture();

                void Add(string holder, string place)
                {
                    foreach (var part in inside[holder].Where(part => part.Slot?.StartsWith("mod_", StringComparison.OrdinalIgnoreCase) == true).OrderBy(part => part.Slot, StringComparer.Ordinal))
                    {
                        build.Parts.Add(new BuildPart(place + part.Slot, part.Template));
                        Add(part.Id, place + part.Slot + "/");
                    }
                }
            }

            return new StashFacts(SizeOf(item, inside, catalog), catalog.PriceOf(item.Template) + parts.Skip(1).Sum(part => catalog.PriceOf(part.Template) * part.Count),
                whole > 0 ? Math.Clamp(now / whole, 0, 1) : null, Text(item, "Tag", "Name"), KindOf(item),
                Field(item, "SpawnedInSession") is { ValueKind: JsonValueKind.True }, catalog.Is(item.Template, WeaponAncestor) ? PictureOf(item) : null);
        }
    }

    private const string WeaponAncestor = "5422acb9af1c889c16000029";

    /// <summary>As the game counts it: folded stocks don't stick out, and of the parts on a side only the longest matters.</summary>
    private static Cells SizeOf(RawOwned item, ILookup<string, RawOwned> inside, Catalog catalog)
    {
        if (catalog.Find(item.Template)?.Props is not { } props)
        {
            return new Cells(1, 1);
        }

        var folded = props.Foldable && IsFolded(item);
        var width = props.Width - (folded && string.IsNullOrEmpty(props.FoldedSlot) ? props.SizeReduceRight : 0);
        var height = props.Height;
        if (!catalog.Is(item.Template, WeaponAncestor) && !catalog.Is(item.Template, "5448fe124bdc2da5018b4567"))
        {
            return new Cells(Math.Max(1, width), Math.Max(1, height));
        }

        int left = 0, right = 0, up = 0, down = 0;
        var holders = new Queue<string>([item.Id]);
        while (holders.TryDequeue(out var holder))
        {
            foreach (var part in inside[holder].Where(part => part.Slot?.StartsWith("mod_", StringComparison.OrdinalIgnoreCase) == true))
            {
                holders.Enqueue(part.Id);
                if (catalog.Find(part.Template)?.Props is not { } extra || (props.Foldable && props.FoldedSlot == part.Slot && (folded || IsFolded(part)))
                    || (extra.Foldable && folded && IsFolded(part)))
                {
                    continue;
                }

                if (extra.ExtraSizeForceAdd)
                {
                    width += extra.ExtraSizeLeft + extra.ExtraSizeRight;
                    height += extra.ExtraSizeUp + extra.ExtraSizeDown;
                    continue;
                }

                left = Math.Max(left, extra.ExtraSizeLeft);
                right = Math.Max(right, extra.ExtraSizeRight);
                up = Math.Max(up, extra.ExtraSizeUp);
                down = Math.Max(down, extra.ExtraSizeDown);
            }
        }

        return new Cells(Math.Max(1, width + left + right), Math.Max(1, height + up + down));
    }

    private static JsonElement? Field(RawOwned item, string part, string? name = null) =>
        item.State is { ValueKind: JsonValueKind.Object } state && state.TryGetProperty(part, out var found)
            ? name is null ? found : found.ValueKind == JsonValueKind.Object && found.TryGetProperty(name, out var inner) ? inner : null
            : null;

    private static double? Number(RawOwned item, string part, string name) => Field(item, part, name) is { ValueKind: JsonValueKind.Number } number ? number.GetDouble() : null;

    private static string? Text(RawOwned item, string part, string name) => Field(item, part, name) is { ValueKind: JsonValueKind.String } text && text.GetString() is { Length: > 0 } found ? found : null;

    private static bool IsFolded(RawOwned item) => Field(item, "Foldable", "Folded") is { ValueKind: JsonValueKind.True };

    private static StashPin PinOf(RawOwned item) => Field(item, "PinLockState") switch
    {
        { ValueKind: JsonValueKind.Number } number => (StashPin)Math.Clamp(number.GetInt32(), 0, 2),
        { ValueKind: JsonValueKind.String } text when Enum.TryParse<StashPin>(text.GetString(), true, out var pin) => pin,
        _ => StashPin.Free,
    };

    /// <summary>The game keeps apart, for example, what was found in raid and what was not.</summary>
    private static string KindOf(RawOwned item)
    {
        if (item.State is not { ValueKind: JsonValueKind.Object } state)
        {
            return item.Template;
        }

        var rest = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in state.EnumerateObject())
        {
            // Not found in raid is the same as nothing said about it
            if (field.Name is not ("StackObjectsCount" or "OriginalStackObjectsCount" or "PinLockState") && field.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.False))
            {
                rest[field.Name] = JsonNode.Parse(field.Value.GetRawText())!.ToJsonString();
            }
        }

        return rest.Count == 0 ? item.Template : item.Template + string.Concat(rest.Select(field => $"|{field.Key}={field.Value}"));
    }

    // ---- Looking ----

    public StashFacts FactsOf(string id) => _fixed.Facts[id];

    public Cells SizeOf(StashThing thing) => FactsOf(thing.Id).Size is var size && thing.Turned ? new Cells(size.Height, size.Width) : size;

    public IEnumerable<StashThing> In(string container) => _inside.Value[container];

    /// <summary>With what is in the containers in it, at any depth.</summary>
    public IEnumerable<StashThing> AllIn(string container) => In(container).SelectMany(thing => AllIn(thing.Id).Prepend(thing));

    /// <summary>What it is worth, with what is in it.</summary>
    public double ValueOf(StashThing thing) => FactsOf(thing.Id).Value * thing.Count + AllIn(thing.Id).Sum(inner => FactsOf(inner.Id).Value * inner.Count);

    /// <summary>The compartments of the stash or of something in it, with the rows the player has gained.</summary>
    public IReadOnlyList<GridSize> GridsOf(string container) =>
        container == Root
            ? [.. _fixed.Catalog.GridsOf(_fixed.RootItem).Take(1).Select(grid => new GridSize(MainGrid, grid.Columns, grid.Rows + _fixed.ExtraRows))]
            : Things.TryGetValue(container, out var thing) ? _fixed.Catalog.GridsOf(thing.Item) : [];

    public bool IsContainer(StashThing thing) => _fixed.Catalog.GridsOf(thing.Item).Count > 0;

    public int CellsTaken(string container) => In(container).Where(thing => thing.IsPlaced).Sum(thing => FactsOf(thing.Id).Size is var size ? size.Width * size.Height : 0);

    // ---- Changing: each returns the new stash, or null when it can't be done ----

    private Stash With(IEnumerable<StashThing> changed) => new(_fixed, Things.SetItems(changed.Select(thing => KeyValuePair.Create(thing.Id, thing))), Thrown);

    private Stash Without(IEnumerable<string> gone) => new(_fixed, Things.RemoveRange(gone), Thrown);

    internal Stash Changed(StashThing thing) => With([thing]);

    internal Stash Joined(string gone) => Without([gone]);

    /// <summary>Whether things fit there. The ones that are moving don't stand in their own way.</summary>
    public bool Fits(string id, StashRoom room, IReadOnlySet<string>? moving = null) =>
        Things.TryGetValue(id, out var thing) && Accepts(room.Container, room.Grid, thing) && Space(room.Container, room.Grid, moving ?? new HashSet<string> { id }) is { } space
        && SizeOf(thing with { Turned = room.Turned }) is var size && space.IsFree(room.X, room.Y, size.Width, size.Height);

    /// <summary>What the compartment takes by its own rules, and never a box in itself.</summary>
    internal bool Accepts(string container, string grid, StashThing thing)
    {
        for (var around = container; around != Root; around = Things[around].Container)
        {
            if (around == thing.Id || !Things.ContainsKey(around))
            {
                return false;
            }
        }

        return container == Root ? grid == MainGrid
            : _fixed.Catalog.Find(Things[container].Item)?.Props.Grids?.FirstOrDefault(each => each.Name == grid) is { } raw && new Grid(container, raw).Accepts(thing.Item, _fixed.Catalog);
    }

    /// <summary>A compartment with what is in it, but for the things that are moving. Null when there is no such compartment.</summary>
    internal Grid? Space(string container, string grid, IReadOnlySet<string> moving)
    {
        if (GridsOf(container).FirstOrDefault(each => each.Name == grid) is not { } size)
        {
            return null;
        }

        var space = new Grid(container, new RawGrid { Name = grid, Props = new RawFilters { Columns = size.Columns, Rows = size.Rows } });
        foreach (var thing in In(container).Where(thing => thing.Grid == grid && thing.IsPlaced && !moving.Contains(thing.Id)))
        {
            var cells = SizeOf(thing);
            for (var i = 0; i < cells.Width * cells.Height; i++)
            {
                var (x, y) = (thing.X + i % cells.Width, thing.Y + i / cells.Width);
                if (x < size.Columns && y < size.Rows)
                {
                    space.Occupy(x, y, 1, 1);
                }
            }
        }

        return space;
    }

    public Stash? Move(string id, StashRoom room) => Fits(id, room) ? With([Put(Things[id], room)]) : null;

    private static StashThing Put(StashThing thing, StashRoom room) => thing with { Container = room.Container, Grid = room.Grid, X = room.X, Y = room.Y, Turned = room.Turned };

    /// <summary>Several things picked up together: they keep their arrangement when it fits there, otherwise each finds its place from that cell on.</summary>
    /// <param name="held">The one under the pointer, which goes in the cell.</param>
    public Stash? MoveAll(IReadOnlyCollection<string> ids, string held, StashRoom room)
    {
        // What is in a box that moves too goes with it
        var set = ids.ToHashSet();
        var roots = ids.Select(id => Things.GetValueOrDefault(id)).OfType<StashThing>().Where(thing => !Around(thing).Any(set.Contains)).ToList();
        if (roots.Count == 0 || !Things.TryGetValue(held, out var first))
        {
            return null;
        }

        if (roots.Count == 1)
        {
            return Move(roots[0].Id, room);
        }

        var moving = roots.Select(thing => thing.Id).ToHashSet();
        if (roots.All(thing => thing.Container == first.Container && thing.Grid == first.Grid && thing.IsPlaced) && room.Turned == first.Turned)
        {
            var places = roots.ToDictionary(thing => thing.Id, thing => room with { X = room.X + thing.X - first.X, Y = room.Y + thing.Y - first.Y, Turned = thing.Turned });
            if (places.All(place => Fits(place.Key, place.Value, moving)))
            {
                return With(roots.Select(thing => Put(thing, places[thing.Id])));
            }
        }

        return Pour([.. roots.OrderByDescending(thing => FactsOf(thing.Id).Size is var size ? size.Width * size.Height : 0)], room.Container, room.Grid, room.Y);
    }

    /// <summary>All of them in the first free places of a container, or null when one doesn't fit.</summary>
    public Stash? PutIn(IReadOnlyCollection<string> ids, string container)
    {
        var set = ids.ToHashSet();
        return Pour([.. ids.Select(id => Things.GetValueOrDefault(id)).OfType<StashThing>().Where(thing => !Around(thing).Any(set.Contains))
            .OrderByDescending(thing => FactsOf(thing.Id).Size is var size ? size.Width * size.Height : 0)], container, null, 0);
    }

    private Stash? Pour(IReadOnlyList<StashThing> things, string container, string? firstGrid, int fromRow)
    {
        if (things.Count == 0)
        {
            return null;
        }

        var moving = things.Select(thing => thing.Id).ToHashSet();
        var spaces = GridsOf(container).OrderByDescending(grid => grid.Name == firstGrid).Select(grid => (grid.Name, Space: Space(container, grid.Name, moving)!)).ToList();
        var placed = new List<StashThing>();
        foreach (var thing in things)
        {
            var size = FactsOf(thing.Id).Size;
            var found = spaces.Where(space => Accepts(container, space.Name, thing))
                .Select(space => (space.Name, space.Space, Place: space.Space.Find(size.Width, size.Height, space.Name == firstGrid ? fromRow : 0) ?? space.Space.Find(size.Width, size.Height)))
                .FirstOrDefault(space => space.Place is not null);
            if (found.Place is not { } place)
            {
                return null;
            }

            found.Space.Occupy(place.X, place.Y, place.Turned ? size.Height : size.Width, place.Turned ? size.Width : size.Height);
            placed.Add(Put(thing, new StashRoom(container, found.Name, place.X, place.Y, place.Turned)));
        }

        return With(placed);
    }

    internal IEnumerable<string> Around(StashThing thing)
    {
        for (var around = thing.Container; around != Root && Things.TryGetValue(around, out var box); around = box.Container)
        {
            yield return around;
        }
    }

    public bool CanJoin(string from, string into) => from != into && Things.TryGetValue(from, out var one) && Things.TryGetValue(into, out var other)
        && FactsOf(from).Kind == FactsOf(into).Kind && other.Count < _fixed.Catalog.StackOf(other.Item) && _fixed.Catalog.StackOf(one.Item) > 1;

    /// <summary>Fills one pile with another; what is too much stays where it was.</summary>
    public Stash? Join(string from, string into)
    {
        if (!CanJoin(from, into))
        {
            return null;
        }

        var (one, other) = (Things[from], Things[into]);
        var passed = Math.Min(one.Count, _fixed.Catalog.StackOf(other.Item) - other.Count);
        var filled = With([other with { Count = other.Count + passed }]);
        return passed == one.Count ? filled.Without([from]) : filled.With([one with { Count = one.Count - passed }]);
    }

    /// <summary>Turns it where it is, or null when it has no room.</summary>
    public Stash? Turn(string id) => Things.TryGetValue(id, out var thing) && thing.IsPlaced
        ? Move(id, new StashRoom(thing.Container, thing.Grid, thing.X, thing.Y, !thing.Turned)) : null;

    public Stash Protect(IEnumerable<string> ids, bool on) =>
        With(ids.Select(id => Things.GetValueOrDefault(id)).OfType<StashThing>().Select(thing => thing with { Pin = !on ? StashPin.Free : thing.IsProtected ? thing.Pin : StashPin.Pinned }));

    /// <summary>Why it can't be thrown away: it, or something in it, is protected. Null when it can.</summary>
    /// <param name="alone">Without looking at the box it is in.</param>
    public string? KeptBecause(string id, bool alone = false) =>
        !Things.TryGetValue(id, out var thing) ? "non c'è più"
        : _fixed.Catalog.Find(thing.Item)?.Props.QuestItem == true || AllIn(id).Any(inner => _fixed.Catalog.Find(inner.Item)?.Props.QuestItem == true) ? "è di una missione"
        : thing.IsProtected || (!alone && Around(thing).Any(box => Things[box].IsProtected)) ? "è protetto"
        : AllIn(id).Any(inner => inner.IsProtected) ? "contiene qualcosa di protetto" : null;

    /// <summary>Throws them away with all that is in them. What can't be thrown away stays: ask <see cref="KeptBecause"/> first.</summary>
    public Stash Throw(IEnumerable<string> ids, bool alone = false)
    {
        var chosen = ids.Where(id => KeptBecause(id, alone) is null).ToHashSet();
        var gone = chosen.Where(id => !Around(Things[id]).Any(chosen.Contains)).SelectMany(id => AllIn(id).Prepend(Things[id])).ToDictionary(thing => thing.Id);
        return new Stash(_fixed, Things.RemoveRange(gone.Keys), Thrown.SetItems(gone));
    }
}
