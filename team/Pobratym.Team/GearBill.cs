using System.Text.Json;

namespace Pobratym.Team;

/// <summary>What equipment costs where it is paid, worked out the same way by the panel and by the server.</summary>
/// <param name="Bought">What isn't there yet, by item.</param>
/// <param name="Cost">Roubles.</param>
public sealed record GearBill(IReadOnlyDictionary<string, int> Bought, double Cost)
{
    public static GearBill None { get; } = new(new Dictionary<string, int>(), 0);

    /// <param name="percent">Of the handbook's prices.</param>
    public static GearBill Of(IReadOnlyDictionary<string, int> bought, int percent, Catalog catalog) =>
        new(bought, Math.Ceiling(bought.Sum(item => catalog.PriceOf(item.Key) * item.Value) * percent / 100));

    /// <summary>All that <see cref="PlayerGear.WearOrder"/> would put on the player.</summary>
    /// <param name="bodyOnly">For <see cref="PlayerGear.BodyOrder"/>, which leaves the loadout alone.</param>
    public static GearBill ForPlayer(PlayerGear gear, IReadOnlyList<WeaponBuild> builds, Belongings owned, Catalog catalog, int percent, bool bodyOnly = false)
    {
        var bought = new Dictionary<string, int>();
        var used = new HashSet<string>();
        if (!bodyOnly)
        {
            var plan = Reuse.Of(Dressing.Plan(gear.Loadout, builds, owned, catalog), owned, catalog);
            bought = new(plan.Bought);
            used = [.. plan.Moved.Select(item => item.Id), .. plan.Piles.Keys];
        }

        if ((gear.SecureContainer is not null || gear.SecureContents.Count > 0) && owned.Secure(catalog) is { } now)
        {
            var box = gear.SecureContainer ?? now.Item;
            if (box != now.Item && owned.FindEmptyInStash(box, used, catalog) is null)
            {
                Add(box, 1);
            }

            foreach (var (id, content) in SecureBox.Plan(box, gear.SecureContents, now.Things, catalog).Placed)
            {
                if (id is not null)
                {
                    continue;
                }

                if (owned.FindInStash(content.Item, used, catalog) is { } own)
                {
                    used.Add(own);
                    continue;
                }

                foreach (var piece in KitBuilder.Single(content, gear.Loadout, catalog))
                {
                    Add(piece.Template, piece.Count);
                }
            }
        }

        foreach (var change in SpecialSlots.Plan(gear.Special, owned, catalog, true, used).Changes.Where(change => change.Id is null))
        {
            foreach (var piece in KitBuilder.Single(new Content(change.Item, "", "", 0, 0), gear.Loadout, catalog))
            {
                Add(piece.Template, piece.Count);
            }
        }

        return Of(bought, percent, catalog);

        void Add(string item, int count) => bought[item] = bought.GetValueOrDefault(item) + count;
    }
}

/// <summary>What a teammate has for good. It is a copy: nothing leaves the player's stash.</summary>
public sealed class Locker
{
    /// <summary>Bought, or theirs from the beginning.</summary>
    public Dictionary<string, int> Items { get; set; } = [];
    /// <summary>Copies of what the player had in the stash: one thing there makes one copy, not one for each teammate.</summary>
    public Dictionary<string, int> Copied { get; set; } = [];
    /// <summary>The last equipment that was wholly theirs: they enter the raid with it until a new one is paid.</summary>
    public Loadout? Worn { get; set; }
    /// <summary>The builds of its weapons, as they were.</summary>
    public List<WeaponBuild> Builds { get; set; } = [];

    public int Count(string item) => Items.GetValueOrDefault(item) + Copied.GetValueOrDefault(item);
}

/// <summary>What the PMC teammates own, by id, for the levels where their equipment is paid. A thing is paid once, whatever happens to them in raid.</summary>
public sealed class Lockers
{
    public Dictionary<string, Locker> Mates { get; set; } = [];

    /// <summary>What the player would have to pay for all that these wear. Whoever comes first uses the stash first.</summary>
    /// <param name="owned">Null when the stash can't be read: then nothing in it counts.</param>
    public GearBill BillFor(IEnumerable<Teammate> mates, IReadOnlyList<WeaponBuild> builds, Belongings? owned, Catalog catalog, int percent)
    {
        var bought = new Dictionary<string, int>();
        var copied = new Dictionary<string, int>();
        foreach (var mate in mates)
        {
            var (toBuy, toCopy) = Missing(mate, builds, owned, catalog, copied);
            AddAll(bought, toBuy);
            AddAll(copied, toCopy);
        }

        return GearBill.Of(bought, percent, catalog);
    }

    /// <summary>From now on it is theirs.</summary>
    public void Settle(IEnumerable<Teammate> mates, IReadOnlyList<WeaponBuild> builds, Belongings? owned, Catalog catalog)
    {
        foreach (var mate in mates)
        {
            var (toBuy, toCopy) = Missing(mate, builds, owned, catalog, new Dictionary<string, int>());
            var locker = Mates.GetValueOrDefault(mate.Id) ?? (Mates[mate.Id] = new Locker());
            AddAll(locker.Items, toBuy);
            AddAll(locker.Copied, toCopy);
            locker.Worn = mate.Loadout.Copy();
            locker.Builds = [.. builds.Where(build => mate.Loadout.Slots.Values.Any(gear => gear?.Build == build.Id))];
        }
    }

    private (Dictionary<string, int> Buy, Dictionary<string, int> Copy) Missing(Teammate mate, IReadOnlyList<WeaponBuild> builds, Belongings? owned, Catalog catalog, IReadOnlyDictionary<string, int> promised)
    {
        var (buy, copy) = (new Dictionary<string, int>(), new Dictionary<string, int>());
        var locker = Mates.GetValueOrDefault(mate.Id);
        foreach (var (item, count) in KitBuilder.Contents(KitBuilder.Build(mate.Loadout, catalog, builds: builds)))
        {
            var missing = count - (locker?.Count(item) ?? 0);
            if (missing <= 0)
            {
                continue;
            }

            var free = (owned?.CountInStash(item) ?? 0) - Mates.Values.Sum(other => other.Copied.GetValueOrDefault(item)) - promised.GetValueOrDefault(item);
            var fromStash = Math.Clamp(free, 0, missing);
            if (fromStash > 0)
            {
                copy[item] = fromStash;
            }

            if (missing > fromStash)
            {
                buy[item] = missing - fromStash;
            }
        }

        return (buy, copy);
    }

    private static void AddAll(Dictionary<string, int> to, Dictionary<string, int> from)
    {
        foreach (var (item, count) in from)
        {
            to[item] = to.GetValueOrDefault(item) + count;
        }
    }
}

/// <summary>lockers.json in the mod's folder. The server writes it; the panel only creates it.</summary>
public sealed class LockersFile(string modFolder)
{
    public const string Name = "lockers.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path = Path.Combine(modFolder, Name);

    /// <summary>The first time, what everyone wears is theirs already: nobody pays for what they had before there were prices.</summary>
    /// <exception cref="JsonException">It is broken: it is not written over, because it says what was paid.</exception>
    public Lockers Load(Squad squad, Catalog catalog)
    {
        if (File.Exists(_path))
        {
            return JsonSerializer.Deserialize<Lockers>(File.ReadAllText(_path), Json) ?? throw new JsonException($"{Name} è vuoto.");
        }

        var first = new Lockers();
        first.Settle(squad.Teammates, squad.Builds, null, catalog);
        Save(first);
        return first;
    }

    public void Save(Lockers lockers)
    {
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(lockers, Json));
        File.Move(_path + ".tmp", _path, true);
    }
}
