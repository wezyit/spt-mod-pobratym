using System.Text.Json;

namespace Pobratym.Team;

public sealed record KitPlace(int X, int Y, bool Turned);

/// <summary>One item as the game wants it: every part is an item of its own, tied to its parent.</summary>
/// <param name="Place">Position in the parent's grid, for what lies in a container.</param>
/// <param name="Index">Position in a magazine, for cartridges.</param>
public sealed record KitItem(string Id, string Template, string? Parent, string? Slot, KitPlace? Place = null, int? Index = null, int Count = 1, JsonElement? State = null);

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
        var body = kit.Items.Where(item => item.Id == kit.EquipmentId || item.Template is PocketsTemplate or SecureTemplate).Select(item => item.Id).ToHashSet();
        return [.. kit.Items.Where(item => !body.Contains(item.Id))
            .Select(item => body.Contains(item.Parent!) ? item with { Parent = null, Slot = null, Place = null, Index = null } : item)];
    }

    private const string EquipmentTemplate = "55d7217a4bdc2d86028b456d";
    private const string PocketsTemplate = "627a4e6b255f7527fb05a0f6";
    // The big invisible container that the game's own bots keep their spare cartridges in
    private const string SecureTemplate = "5c0a794586f77461c458f892";
    private const int SpareRounds = 120;
    private const int MostSpareMagazines = 8;
    private const int MostOfOneSupply = 20;

    /// <param name="lending">
    /// To use only what the player owns. Pass the same one for all the teammates of a raid. Spare magazines and rounds are not
    /// counted, since the whole kit is a copy and nothing is used up.
    /// </param>
    /// <param name="builds">The player's own, from <see cref="Squad.Builds"/>.</param>
    public static Kit Build(Loadout loadout, Catalog catalog, Lending? lending = null, IReadOnlyList<WeaponBuild>? builds = null) =>
        new Builder(loadout, catalog, lending, builds ?? []).Run();

    private sealed class Builder(Loadout loadout, Catalog catalog, Lending? lending, IReadOnlyList<WeaponBuild> builds)
    {
        private readonly Dictionary<GearSlot, RawOwned> _lent = [];
        private readonly List<KitItem> _items = [];
        private readonly List<string> _problems = [];
        private readonly List<Grid> _wornGrids = [];
        private readonly List<Grid> _secureGrids = [];
        private readonly string _root = GameId.New();

        public Kit Run()
        {
            _items.Add(new KitItem(_root, EquipmentTemplate, null, null));
            var slots = Accepted();
            // Magazines and grenades go where the hands reach first: rig, pockets, and only then the backpack
            if (slots.TryGetValue(GearSlot.TacticalVest, out var rig))
            {
                AddGrids(AddWorn(rig, GearSlot.TacticalVest), rig.Item, _wornGrids);
            }

            AddGrids(AddItem(PocketsTemplate, _root, "Pockets"), PocketsTemplate, _wornGrids);
            if (slots.TryGetValue(GearSlot.Backpack, out var backpack))
            {
                AddGrids(AddWorn(backpack, GearSlot.Backpack), backpack.Item, _wornGrids);
            }

            AddGrids(AddItem(SecureTemplate, _root, "SecuredContainer"), SecureTemplate, _secureGrids);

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

                var clash = accepted.Where(other => catalog.Clash(slot, gear.Item, other.Key, other.Value.Item)).Select(other => other.Value.Item).FirstOrDefault();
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
        private string AddWorn(Gear gear, GearSlot slot) => AddWithParts(gear.Item, catalog.BuildOf(gear.Item, null), slot).Root;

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
                ? new KitItem(ids[part.Id], part.Template, _root, slot.ToString())
                : new KitItem(ids[part.Id], part.Template, ids[part.Parent!], part.Slot)).ToList();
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
                for (var i = 0; i < Math.Clamp(gear.SpareMagazines, 0, MostSpareMagazines); i++)
                {
                    if (Pack(magazine.Template, _wornGrids) is not { } id)
                    {
                        _problems.Add($"Non c'è posto per tutti i caricatori di {catalog.NameOf(gear.Item)}: ne entrano {i}.");
                        break;
                    }

                    Fill(id, magazine.Template, ammo);
                }
            }
            else
            {
                // Loaded by hand, one round at a time: the rounds must be at hand
                PackRounds(ammo, 40, _wornGrids);
            }

            PackRounds(ammo, SpareRounds, _secureGrids);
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
                    _problems.Add($"Non c'è posto per {supply.Count} × {catalog.NameOf(supply.Item)}: ne entrano {i}.");
                    return;
                }
            }
        }

        private void AddGrids(string container, string template, List<Grid> grids) =>
            grids.AddRange((catalog.Find(template)!.Props.Grids ?? []).Select(grid => new Grid(container, grid)));

        private string? Pack(string template, List<Grid> grids, int count = 1)
        {
            var props = catalog.Find(template)!.Props;
            foreach (var grid in grids)
            {
                if (grid.Accepts(template, catalog) && grid.Take(props.Width, props.Height) is { } place)
                {
                    return AddItem(template, grid.Container, grid.Name, place, count: count);
                }
            }

            return null;
        }
    }

    private sealed class Grid(string container, RawGrid raw)
    {
        private readonly bool[,] _taken = new bool[raw.Props.Columns, raw.Props.Rows];

        public string Container => container;
        public string Name => raw.Name;

        public bool Accepts(string item, Catalog catalog) =>
            raw.Props.Filters is not { Length: > 0 } filters || filters.All(filter =>
                (filter.Filter is not { Length: > 0 } || catalog.Matches(item, filter.Filter))
                && (filter.ExcludedFilter is not { Length: > 0 } || !catalog.Matches(item, filter.ExcludedFilter)));

        public KitPlace? Take(int width, int height)
        {
            for (var y = 0; y < raw.Props.Rows; y++)
            {
                for (var x = 0; x < raw.Props.Columns; x++)
                {
                    if (TakeAt(x, y, width, height))
                    {
                        return new KitPlace(x, y, false);
                    }

                    if (width != height && TakeAt(x, y, height, width))
                    {
                        return new KitPlace(x, y, true);
                    }
                }
            }

            return null;
        }

        private bool TakeAt(int x, int y, int width, int height)
        {
            if (x + width > raw.Props.Columns || y + height > raw.Props.Rows)
            {
                return false;
            }

            for (var i = 0; i < width * height; i++)
            {
                if (_taken[x + i % width, y + i / width])
                {
                    return false;
                }
            }

            for (var i = 0; i < width * height; i++)
            {
                _taken[x + i % width, y + i / width] = true;
            }

            return true;
        }
    }
}
