using System.Text.Json;

namespace Pobratym.Team;

public sealed record KitPlace(int X, int Y, bool Turned);

/// <summary>One item as the game wants it: every part is an item of its own, tied to its parent.</summary>
/// <param name="Place">Position in the parent's grid, for what lies in a container.</param>
/// <param name="Index">Position in a magazine, for cartridges.</param>
public sealed record KitItem(string Id, string Template, string? Parent, string? Slot, KitPlace? Place = null, int? Index = null, int Count = 1, JsonElement? State = null)
{
    /// <summary>Put together by the player: it has just these parts, also when one of their own is used instead of a new one.</summary>
    public bool Exact { get; init; }
    /// <summary>For what folds: folded, as the player chose for the build.</summary>
    public bool Folded { get; init; }
}

/// <param name="Problems">Sentences for the player: what is wrong or did not fit. The items that can be worn are there anyway.</param>
public sealed record Kit(string EquipmentId, IReadOnlyList<KitItem> Items, double Weight, IReadOnlyList<string> Problems);

/// <summary>Turns a loadout into the full list of items, and says what is wrong with it.</summary>
public static class KitBuilder
{
    /// <summary>
    /// The kit as loose items, for the player: without the body, pockets and secure container, which every character has.
    /// The first item of each group has no parent.
    /// </summary>
    public static IReadOnlyList<KitItem> Unpack(Kit kit)
    {
        var body = kit.Items.Where(item => item.Id == kit.EquipmentId || IsBody(item, kit)).Select(item => item.Id).ToHashSet();
        return [.. kit.Items.Where(item => !body.Contains(item.Id))
            .Select(item => body.Contains(item.Parent!) ? item with { Parent = null, Slot = null, Place = null, Index = null } : item)];
    }

    /// <summary>What there is in a kit, by item, without what every body has and what is in their secure container.</summary>
    public static IReadOnlyDictionary<string, int> Contents(Kit kit)
    {
        var secure = kit.Items.Where(item => item.Template == SecureTemplate).Select(item => item.Id).ToHashSet();
        return kit.Items.Where(item => item.Id != kit.EquipmentId && !IsBody(item, kit) && !secure.Contains(item.Parent ?? ""))
            .GroupBy(item => item.Template).ToDictionary(group => group.Key, group => group.Sum(item => item.Count));
    }

    private static bool IsBody(KitItem item, Kit kit) => item.Parent == kit.EquipmentId && item.Slot is Packing.Pockets or Packing.Secure;

    /// <summary>One thing with its parts, and its rounds when it is a magazine. The first has no parent.</summary>
    public static IReadOnlyList<KitItem> Single(Content content, Loadout loadout, Catalog catalog) => new Builder(loadout, catalog, null, [], true).Single(content);

    private const string EquipmentTemplate = "55d7217a4bdc2d86028b456d";
    internal const string PocketsTemplate = "627a4e6b255f7527fb05a0f6";
    // The big invisible container that the game's own bots keep their spare cartridges in
    private const string SecureTemplate = "5c0a794586f77461c458f892";
    // Never worn: the delivery takes it off the body anyway
    private const string Loose = "main";
    private const int SpareRounds = 120;
    private const int MostSpareMagazines = 8;
    private const int MostOfOneSupply = 20;

    /// <param name="lending">
    /// To use only what the player owns. Pass the same one for all the teammates of a raid. Spare magazines and rounds are not
    /// counted, since the whole kit is a copy and nothing is used up.
    /// </param>
    /// <param name="builds">The player's own, from <see cref="Squad.Builds"/>.</param>
    /// <param name="loose">For a delivery to the player: what has no place comes along anyway, on its own.</param>
    /// <param name="pockets">The player's own, from <see cref="Belongings.PocketsItem"/>. Null is the ones that teammates have.</param>
    public static Kit Build(Loadout loadout, Catalog catalog, Lending? lending = null, IReadOnlyList<WeaponBuild>? builds = null, bool loose = false, string? pockets = null) =>
        new Builder(loadout, catalog, lending, builds ?? [], loose) { Pockets = pockets is not null && catalog.Find(pockets) is not null ? pockets : PocketsTemplate }.Run();

    private sealed class Builder(Loadout loadout, Catalog catalog, Lending? lending, IReadOnlyList<WeaponBuild> builds, bool loose)
    {
        private readonly Dictionary<GearSlot, RawOwned> _lent = [];
        private readonly List<KitItem> _items = [];
        private readonly List<string> _problems = [];
        private readonly List<Grid> _wornGrids = [];
        private readonly List<Grid> _secureGrids = [];
        // Which container of the loadout each of the worn ones is
        private readonly Dictionary<string, string> _containers = [];
        private readonly string _root = GameId.New();

        public string Pockets { get; init; } = PocketsTemplate;

        public Kit Run()
        {
            _items.Add(new KitItem(_root, EquipmentTemplate, null, null));
            var slots = Accepted();
            // Magazines and grenades go where the hands reach first: rig, pockets, and only then the backpack
            if (slots.TryGetValue(GearSlot.TacticalVest, out var rig))
            {
                AddContainer(GearSlot.TacticalVest.ToString(), AddWorn(rig, GearSlot.TacticalVest), rig.Item);
            }

            AddContainer(Packing.Pockets, AddItem(Pockets, _root, Packing.Pockets), Pockets);
            if (slots.TryGetValue(GearSlot.Backpack, out var backpack))
            {
                AddContainer(GearSlot.Backpack.ToString(), AddWorn(backpack, GearSlot.Backpack), backpack.Item);
            }

            AddGrids(AddItem(SecureTemplate, _root, "SecuredContainer"), SecureTemplate, _secureGrids);
            // Before the spare magazines, which go wherever there is room
            AddContents();

            foreach (var (slot, gear) in slots.OrderBy(pair => pair.Key))
            {
                if (catalog.IsWeapon(slot))
                {
                    AddWeapon(slot, gear);
                }
                else if (slot is not (GearSlot.TacticalVest or GearSlot.Backpack))
                {
                    AddWorn(gear, slot);
                }
            }

            foreach (var supply in loadout.Supplies)
            {
                AddSupply(supply);
            }

            // What is in the secure container is not something they carry around
            var secure = _items.First(item => item.Slot == "SecuredContainer").Id;
            var weight = _items.Where(item => item.Parent != secure && item.Id != secure)
                .Sum(item => catalog.Find(item.Template)!.Props.Weight * item.Count);
            return new Kit(_root, _items, Math.Round(weight, 1), _problems);
        }

        /// <summary>The slots without what doesn't exist, doesn't fit or clashes with something else.</summary>
        private Dictionary<GearSlot, Gear> Accepted()
        {
            var accepted = new Dictionary<GearSlot, Gear>();
            var parts = new Dictionary<GearSlot, IReadOnlyList<string>>();
            // What protects most is kept: the slots are in this order in the enum
            foreach (var (slot, gear) in loadout.Slots.OrderBy(pair => pair.Key))
            {
                if (gear is null)
                {
                    continue;
                }

                if (!catalog.Fits(gear.Item, slot))
                {
                    _problems.Add($"{catalog.NameOf(gear.Item)}: non esiste o non va in questo slot ({slot}).");
                    continue;
                }

                IReadOnlyList<string> own = lending is null && HelmetFor(gear, slot, false) is { } helmet ? [.. helmet.Items.Select(part => part.Template)] : [gear.Item];
                var clash = accepted.Where(other => catalog.Clash(slot, own, other.Key, parts[other.Key])).Select(other => other.Value.Item).FirstOrDefault();
                if (clash is not null)
                {
                    _problems.Add($"{catalog.NameOf(gear.Item)} non si può portare insieme a {catalog.NameOf(clash)}.");
                    continue;
                }

                if (lending is not null)
                {
                    if (lending.Take(gear, catalog) is not { } lent)
                    {
                        _problems.Add($"{catalog.NameOf(gear.Item)}: nello stash non c'è, o lo usa già un altro compagno.");
                        continue;
                    }

                    _lent[slot] = lent;
                }

                accepted[slot] = gear;
                parts[slot] = own;
            }

            return accepted;
        }

        private string AddItem(string template, string parent, string slot, KitPlace? place = null, int? index = null, int count = 1)
        {
            var id = GameId.New();
            _items.Add(new KitItem(id, template, parent, slot, place, index, count));
            return id;
        }

        /// <summary>Adds an item with its standard parts: plates, inserts, visor. Gives its new id.</summary>
        private string AddWorn(Gear gear, GearSlot slot)
        {
            var helmet = HelmetFor(gear, slot, true);
            var root = AddWithParts(gear.Item, helmet ?? catalog.BuildOf(gear.Item, null), slot).Root;
            if (!_lent.ContainsKey(slot))
            {
                if (helmet is not null)
                {
                    var at = _items.FindIndex(item => item.Id == root);
                    _items[at] = _items[at] with { Exact = true };
                }

                foreach (var insert in catalog.SewnIn(gear.Item).Where(insert => !_items.Any(item => item.Parent == root && string.Equals(item.Slot, insert.Slot, StringComparison.OrdinalIgnoreCase))))
                {
                    AddItem(insert.Item, root, insert.Slot);
                }
            }

            // Something of the player's own stays as it is
            if (!_lent.ContainsKey(slot))
            {
                ChangePlates(gear, root);
            }

            return root;
        }

        /// <summary>The helmet the player put together, or null for the standard one.</summary>
        /// <param name="tell">Says what is wrong with it: once is enough.</param>
        private RawBuild? HelmetFor(Gear gear, GearSlot slot, bool tell)
        {
            if (slot != GearSlot.Headwear || gear.Build is null || _lent.ContainsKey(slot))
            {
                return null;
            }

            if (catalog.BuildOf(gear.Item, gear.Build) is { } ready)
            {
                return ready;
            }

            var own = builds.FirstOrDefault(build => build.Id == gear.Build && build.Weapon == gear.Item);
            var (whole, problems, missing) = own is null ? (null, [$"{catalog.NameOf(gear.Item)}: la configurazione scelta non esiste più, uso quella standard."], []) : new Armory(catalog).Whole(own);
            if (tell)
            {
                _problems.AddRange([.. problems, .. missing]);
            }

            return missing.Count == 0 ? whole : null;
        }

        private void ChangePlates(Gear gear, string root)
        {
            foreach (var (place, plate) in gear.Plates ?? [])
            {
                if (plate.Length > 0 && (catalog.PlatesOf(gear.Item).All(slot => slot.Name != place) || catalog.PartsFor(gear.Item, place).All(choice => choice.Id != plate)))
                {
                    _problems.Add($"{catalog.NameOf(plate)} non va in {catalog.NameOf(gear.Item)}: lascio la piastra di serie.");
                    continue;
                }

                _items.RemoveAll(item => item.Parent == root && item.Slot == place);
                if (plate.Length > 0)
                {
                    AddItem(plate, root, place);
                }
            }
        }

        private void AddContainer(string name, string id, string template)
        {
            _containers[name] = id;
            AddGrids(id, template, _wornGrids);
        }

        /// <summary>First what has its place, so that what has lost it doesn't take the place of something else.</summary>
        private void AddContents()
        {
            var homeless = new List<Content>();
            foreach (var content in loadout.Contents)
            {
                if (!catalog.CanCarry(content.Item))
                {
                    _problems.Add($"{catalog.NameOf(content.Item)}: non esiste o non si può portare.");
                    continue;
                }

                if (lending?.TakeSupply(content.Item) == false)
                {
                    _problems.Add($"{catalog.NameOf(content.Item)}: nello stash non ce ne sono abbastanza.");
                    continue;
                }

                var size = catalog.SizeOf(content.Item);
                var (width, height) = content.Turned ? (size.Height, size.Width) : (size.Width, size.Height);
                var grid = _wornGrids.FirstOrDefault(grid => grid.Container == _containers.GetValueOrDefault(content.Container) && grid.Name == content.Grid);
                if (grid?.Accepts(content.Item, catalog) != true || !grid.IsFree(content.X, content.Y, width, height))
                {
                    homeless.Add(content);
                    continue;
                }

                grid.Occupy(content.X, content.Y, width, height);
                AddWhole(content, grid.Container, grid.Name, new KitPlace(content.X, content.Y, content.Turned));
            }

            foreach (var content in homeless)
            {
                var room = Room(content.Item, _wornGrids);
                if (room is null && !loose)
                {
                    _problems.Add($"Non c'è posto per {catalog.NameOf(content.Item)}.");
                    continue;
                }

                AddWhole(content, room?.Grid.Container ?? _root, room?.Grid.Name ?? Loose, room?.Place);
            }
        }

        public IReadOnlyList<KitItem> Single(Content content)
        {
            AddWhole(content, _root, Loose, null);
            return [.. _items.Select(item => item.Parent == _root ? item with { Parent = null, Slot = null } : item)];
        }

        /// <summary>With its parts, and full of rounds when it is a magazine.</summary>
        private void AddWhole(Content content, string parent, string slot, KitPlace? place)
        {
            var count = Math.Clamp(content.Count, 1, Math.Max(1, catalog.Find(content.Item)!.Props.StackMaxSize));
            var root = AddItem(content.Item, parent, slot, place, count: count);
            if (catalog.BuildOf(content.Item, null) is { } ready)
            {
                var ids = ready.Items.ToDictionary(part => part.Id, part => part.Id == ready.RootId ? root : GameId.New());
                _items.AddRange(ready.Items.Where(part => part.Id != ready.RootId && part.Slot != "cartridges" && part.Slot?.StartsWith("patron_in", StringComparison.Ordinal) != true)
                    .Select(part => new KitItem(ids[part.Id], part.Template, ids[part.Parent!], part.Slot)));
                return;
            }

            if (content.Loads is not null)
            {
                Fill(root, content.Item, content.Loads);
                return;
            }

            if ((content.Ammo ?? AmmoFor(content.Item)) is { } ammo && catalog.Find(ammo) is not null)
            {
                Fill(root, content.Item, ammo);
            }
        }

        /// <summary>The rounds of the weapon this magazine is for.</summary>
        private string? AmmoFor(string magazine) => loadout.Slots
            .Where(pair => pair.Value is not null && catalog.IsWeapon(pair.Key) && catalog.MagazinesFor(pair.Value.Item).Any(choice => choice.Id == magazine))
            .Select(pair => pair.Value.Ammo ?? catalog.Find(pair.Value.Item)!.Props.DefaultAmmo).FirstOrDefault();

        private (string Root, List<KitItem> Parts) AddWithParts(string item, RawBuild? ready, GearSlot slot)
        {
            if (_lent.TryGetValue(slot, out var lent))
            {
                var copy = new List<KitItem>();
                Copy(lent, _root, slot.ToString(), copy);
                _items.AddRange(copy);
                return (copy[0].Id, copy);
            }

            if (ready is null)
            {
                return (AddItem(item, _root, slot.ToString()), []);
            }

            var ids = ready.Items.ToDictionary(part => part.Id, _ => GameId.New());
            // A few of the game's builds hold a round: the chosen ones are put in later
            var parts = ready.Items.Where(part => part.Slot != "cartridges" && part.Slot?.StartsWith("patron_in", StringComparison.Ordinal) != true).Select(part => part.Id == ready.RootId
                ? new KitItem(ids[part.Id], part.Template, _root, slot.ToString()) { Folded = ready.Folded }
                : new KitItem(ids[part.Id], part.Template, ids[part.Parent!], part.Slot) { Folded = ready.Folded }).ToList();
            _items.AddRange(parts);
            return (ids[ready.RootId], parts);
        }

        /// <summary>The item as it is, with what is mounted on it. Rounds are put in later.</summary>
        private void Copy(RawOwned item, string parent, string slot, List<KitItem> copy)
        {
            var id = GameId.New();
            copy.Add(new KitItem(id, item.Template, parent, slot, State: item.State));
            foreach (var part in lending!.Owner.Mounted(item, catalog).Where(part => !part.Slot!.StartsWith("camora", StringComparison.Ordinal)))
            {
                Copy(part, id, part.Slot!, copy);
            }
        }

        private void AddWeapon(GearSlot slot, Gear gear)
        {
            if (_lent.TryGetValue(slot, out var lent))
            {
                // Without a choice, what it is loaded with
                gear = gear with { Build = null, Ammo = gear.Ammo ?? lending!.Owner.LoadedIn(lent, catalog) };
                if (gear.Ammo is not null && gear.Ammo != lending!.Owner.LoadedIn(lent, catalog) && lending.Owner.CountInStash(gear.Ammo) == 0)
                {
                    _problems.Add($"{catalog.NameOf(gear.Ammo)}: nello stash non ce n'è, uso le munizioni standard.");
                    gear = gear with { Ammo = null };
                }
            }

            var (root, parts) = AddWithParts(gear.Item, BuildFor(gear), slot);
            var props = catalog.Find(gear.Item)!.Props;
            var fits = catalog.Ammo(gear.Item);
            var ammo = gear.Ammo ?? props.DefaultAmmo;
            if (fits.All(choice => choice.Id != ammo))
            {
                if (gear.Ammo is not null)
                {
                    _problems.Add($"{catalog.NameOf(gear.Item)} non spara {catalog.NameOf(gear.Ammo)}: uso le munizioni standard.");
                }

                ammo = fits.FirstOrDefault(choice => choice.Id == props.DefaultAmmo)?.Id ?? fits.FirstOrDefault()?.Id;
            }

            if (ammo is null)
            {
                _problems.Add($"{catalog.NameOf(gear.Item)}: non trovo munizioni adatte.");
                return;
            }

            foreach (var chamber in props.Chambers ?? [])
            {
                AddItem(ammo, root, chamber.Name);
            }

            var magazine = parts.FirstOrDefault(part => part.Slot == "mod_magazine");
            if (magazine is not null)
            {
                Fill(magazine.Id, magazine.Template, ammo);
            }

            if (magazine is not null && props.ReloadMode == "ExternalMagazine")
            {
                var apart = 0;
                for (var i = 0; i < Math.Clamp(gear.SpareMagazines, 0, MostSpareMagazines); i++)
                {
                    var id = Pack(magazine.Template, _wornGrids);
                    if (id is null)
                    {
                        if (!loose)
                        {
                            _problems.Add($"Non c'è posto per tutti i caricatori di {catalog.NameOf(gear.Item)}: ne entrano {i}.");
                            break;
                        }

                        id = AddItem(magazine.Template, _root, Loose);
                        apart++;
                    }

                    Fill(id, magazine.Template, ammo);
                }

                if (apart > 0)
                {
                    _problems.Add($"{apart} caricatori di {catalog.NameOf(gear.Item)} arrivano a parte: non entrano in quello che indossi.");
                }
            }
            else
            {
                // Loaded by hand, one round at a time: the rounds must be at hand
                PackRounds(ammo, 40, _wornGrids);
            }

            // The body's own container is not part of a delivery: the player would get rounds they never chose
            if (!loose)
            {
                PackRounds(ammo, SpareRounds, _secureGrids);
            }
        }

        /// <summary>The build that was chosen, or the standard one when it can't shoot.</summary>
        private RawBuild? BuildFor(Gear gear)
        {
            var armory = new Armory(catalog);
            var standard = Loaded(catalog.BuildOf(gear.Item, null));
            if (gear.Build is null)
            {
                return standard;
            }

            if (catalog.BuildOf(gear.Item, gear.Build) is { } ready)
            {
                return Loaded(ready);
            }

            if (builds.FirstOrDefault(build => build.Id == gear.Build && build.Weapon == gear.Item) is not { } own)
            {
                _problems.Add($"{catalog.NameOf(gear.Item)}: la configurazione scelta non esiste più, uso quella standard.");
                return standard;
            }

            var (whole, problems, missing) = armory.Assemble(own);
            _problems.AddRange(problems);
            if (missing.Count == 0)
            {
                return whole;
            }

            _problems.AddRange(missing);
            _problems.Add($"{own.Name}: così non spara, uso la configurazione standard.");
            return standard;

            // A few of the game's builds come without a magazine
            RawBuild? Loaded(RawBuild? game) => game is not null && game.Items.All(part => part.Slot != "mod_magazine") && catalog.PartsOf(gear.Item).Any(slot => slot.Name == "mod_magazine")
                ? armory.Assemble(armory.New(gear.Item, game.Id)).Build
                : game;
        }

        private void Fill(string magazine, string template, string ammo)
        {
            var props = catalog.Find(template)!.Props;
            // A revolver's cylinder has one slot for each round
            foreach (var chamber in (props.Slots ?? []).Where(slot => slot.Name.StartsWith("camora", StringComparison.Ordinal)))
            {
                AddItem(ammo, magazine, chamber.Name);
            }

            if (props.Slots?.Any(slot => slot.Name.StartsWith("camora", StringComparison.Ordinal)) == true
                || props.Cartridges is not { Length: > 0 } || !catalog.Matches(ammo, props.Cartridges[0].Filter))
            {
                return;
            }

            var stack = Math.Max(1, catalog.Find(ammo)!.Props.StackMaxSize);
            var left = props.Cartridges[0].MaxCount;
            for (var index = 0; left > 0; index++)
            {
                AddItem(ammo, magazine, "cartridges", index: index, count: Math.Min(left, stack));
                left -= stack;
            }
        }

        private void Fill(string magazine, string template, IReadOnlyList<Load> loads)
        {
            var left = catalog.CapacityOf(template);
            var chambers = (catalog.Find(template)!.Props.Slots ?? []).Where(slot => Catalog.HoldsRound(slot.Name)).Select(slot => slot.Name).ToArray();
            var index = 0;
            foreach (var load in loads)
            {
                if (!catalog.TakesRound(template, load.Ammo))
                {
                    _problems.Add($"{catalog.NameOf(load.Ammo)} non va in {catalog.NameOf(template)}.");
                    continue;
                }

                var count = Math.Clamp(load.Count, 0, left);
                if (count < load.Count)
                {
                    _problems.Add($"{catalog.NameOf(template)} tiene {catalog.CapacityOf(template)} colpi: gli altri restano fuori.");
                }

                left -= count;
                var stack = chambers.Length > 0 ? 1 : Math.Max(1, catalog.Find(load.Ammo)!.Props.StackMaxSize);
                for (; count > 0; count -= stack, index++)
                {
                    AddItem(load.Ammo, magazine, chambers.Length > 0 ? chambers[index] : "cartridges", index: chambers.Length > 0 ? null : index, count: Math.Min(count, stack));
                }
            }
        }

        private void PackRounds(string ammo, int rounds, List<Grid> grids)
        {
            var stack = Math.Max(1, catalog.Find(ammo)!.Props.StackMaxSize);
            for (; rounds > 0; rounds -= stack)
            {
                if (Pack(ammo, grids, Math.Min(rounds, stack)) is null)
                {
                    return;
                }
            }
        }

        private void AddSupply(Supply supply)
        {
            if (!catalog.IsSupply(supply.Item))
            {
                _problems.Add($"{catalog.NameOf(supply.Item)}: non è una medicina né una granata.");
                return;
            }

            for (var i = 0; i < Math.Clamp(supply.Count, 0, MostOfOneSupply); i++)
            {
                if (lending?.TakeSupply(supply.Item) == false)
                {
                    _problems.Add($"{catalog.NameOf(supply.Item)}: nello stash non ce ne sono {supply.Count}, ne porta {i}.");
                    return;
                }

                if (Pack(supply.Item, _wornGrids) is null)
                {
                    if (loose)
                    {
                        AddItem(supply.Item, _root, Loose);
                        continue;
                    }

                    _problems.Add($"Non c'è posto per {supply.Count} × {catalog.NameOf(supply.Item)}: ne entrano {i}.");
                    return;
                }
            }
        }

        private void AddGrids(string container, string template, List<Grid> grids) =>
            grids.AddRange((catalog.Find(template)!.Props.Grids ?? []).Select(grid => new Grid(container, grid)));

        private string? Pack(string template, List<Grid> grids, int count = 1) =>
            Room(template, grids) is { } room ? AddItem(template, room.Grid.Container, room.Grid.Name, room.Place, count: count) : null;

        /// <summary>The first free place, which from now on is taken.</summary>
        private (Grid Grid, KitPlace Place)? Room(string template, List<Grid> grids)
        {
            var size = catalog.SizeOf(template);
            foreach (var grid in grids)
            {
                if (grid.Accepts(template, catalog) && grid.Find(size.Width, size.Height) is { } place)
                {
                    grid.Occupy(place.X, place.Y, place.Turned ? size.Height : size.Width, place.Turned ? size.Width : size.Height);
                    return (grid, place);
                }
            }

            return null;
        }
    }
}
