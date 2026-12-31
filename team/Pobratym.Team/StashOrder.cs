using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pobratym.Team;

/// <param name="Was">As the panel saw it: if it isn't so any more, nothing of the order is done.</param>
/// <param name="Now">Null when it is gone: thrown away, or joined to another pile.</param>
public sealed record StashChange(StashThing Was, StashThing? Now);

/// <param name="Id">The thing, with everything in it.</param>
/// <param name="Inside">How many things the player was told are in it.</param>
public sealed record StashThrow(string Id, int Inside);

/// <param name="Id">New for every order, as in <see cref="DeliveryOrder"/>.</param>
/// <param name="Changes">Moved, turned, joined and protected things.</param>
/// <param name="Thrown">Only what the player chose, not what was in it.</param>
/// <param name="Deals">Done after all the rest, by the server's own rules.</param>
public sealed record StashOrder(string Id, string Profile, IReadOnlyList<StashChange> Changes, IReadOnlyList<StashThrow> Thrown, IReadOnlyList<StashDeal>? Deals = null, IReadOnlyList<StashCraft>? Crafts = null, IReadOnlyList<MarketPurchase>? Purchases = null)
{
    [JsonIgnore] public bool IsEmpty => Changes.Count + Thrown.Count + (Deals?.Count ?? 0) + (Crafts?.Count ?? 0) + (Purchases?.Count ?? 0) == 0;

    /// <summary>What to do to go from one stash to the other, whatever steps the player took in between.</summary>
    public static StashOrder From(string profile, Stash before, Stash after)
    {
        var changes = new List<StashChange>();
        foreach (var was in before.Things.Values)
        {
            // What was thrown away need not go anywhere first, but it may have taken rounds from another pile, or have been protected
            var now = after.Thrown.TryGetValue(was.Id, out var last) ? was with { Count = last.Count, Pin = last.Pin } : after.Things.GetValueOrDefault(was.Id);
            if (now != was)
            {
                changes.Add(new StashChange(was, now));
            }
        }

        bool Gone(string id) => after.Thrown.ContainsKey(id);
        int Inside(string id) => before.In(id).Where(thing => Gone(thing.Id)).Sum(thing => 1 + Inside(thing.Id));
        return new StashOrder(GameId.New(), profile, changes,
            [.. before.Things.Values.Where(thing => Gone(thing.Id) && !Gone(thing.Container)).Select(thing => new StashThrow(thing.Id, Inside(thing.Id)))]);
    }

    /// <summary>
    /// The stash after the order, checked on the one the server has: all of it or nothing. The panel's own checks are not trusted,
    /// because the game may have changed something since.
    /// </summary>
    public (Stash? After, string? Problem) ApplyTo(Stash now, Catalog catalog)
    {
        const string changed = "Lo stash è cambiato dopo che hai aperto la pagina: ricaricala e riprova.";
        var after = now;
        foreach (var change in Changes)
        {
            if (!now.Things.TryGetValue(change.Was.Id, out var here) || here != change.Was || (change.Now is { } next && (next.Id != here.Id || next.Item != here.Item || next.Count < 1)))
            {
                return (null, changed);
            }

            after = change.Now is null ? after.Joined(here.Id) : after.Changed(change.Now);
        }

        // Nothing is made out of nothing, or lost: so far piles have only passed from one to the other
        Dictionary<string, long> Count(Stash stash) => stash.Things.Values.GroupBy(thing => stash.FactsOf(thing.Id).Kind).ToDictionary(group => group.Key, group => group.Sum(thing => (long)thing.Count));
        var (had, has) = (Count(now), Count(after));
        if (had.Count != has.Count || had.Any(pair => has.GetValueOrDefault(pair.Key) != pair.Value))
        {
            return (null, "I conti delle pile non tornano.");
        }

        // A box that ends up in itself, even through others, would never come to the stash
        if (after.Things.Values.Any(thing => !Reaches(after, thing)))
        {
            return (null, "Un contenitore finirebbe dentro sé stesso.");
        }

        foreach (var thrown in Thrown)
        {
            if (!after.Things.TryGetValue(thrown.Id, out var thing) || after.AllIn(thrown.Id).Count() != thrown.Inside)
            {
                return (null, changed);
            }

            if (after.KeptBecause(thrown.Id, alone: true) is { } why)
            {
                return (null, $"{catalog.NameOf(thing.Item)} {why}: non si può eliminare.");
            }

            after = after.Throw([thrown.Id], alone: true);
        }

        foreach (var deal in Deals ?? [])
        {
            // A plate in a vest, or the vest they have on. With a sale in the same order the vest could be gone by then
            if (deal.Repair && !after.Things.ContainsKey(deal.Id) && after.HolderOf(deal.Id) is { } holder)
            {
                if (deal.Count != 1 || (holder.Slot is null && !after.Things.ContainsKey(holder.Id)) || Deals!.Any(other => !other.Repair))
                {
                    return (null, changed);
                }

                continue;
            }

            if (!after.Things.TryGetValue(deal.Id, out var thing) || thing.Count != deal.Count)
            {
                return (null, changed);
            }

            if (!deal.Repair && StashSale.KeptBecause(after, deal.Id) is { } why)
            {
                return (null, $"{catalog.NameOf(thing.Item)} {why}: non si può vendere.");
            }
        }

        if (Deals is not null && Deals.DistinctBy(deal => deal.Id).Count() != Deals.Count)
        {
            return (null, "Lo stesso oggetto compare due volte.");
        }

        foreach (var next in Changes.Select(change => change.Now).OfType<StashThing>().Where(thing => after.Things.ContainsKey(thing.Id)))
        {
            var was = now.Things[next.Id];
            if (next.Count != was.Count && next.Count > catalog.StackOf(next.Item))
            {
                return (null, $"{catalog.NameOf(next.Item)}: la pila è troppo grande.");
            }

            var room = new StashRoom(next.Container, next.Grid, next.X, next.Y, next.Turned);
            if (room != new StashRoom(was.Container, was.Grid, was.X, was.Y, was.Turned) && !after.Fits(next.Id, room))
            {
                return (null, $"{catalog.NameOf(next.Item)}: nel nuovo posto non ci sta.");
            }
        }

        return (after, null);
    }

    private static bool Reaches(Stash stash, StashThing thing)
    {
        var box = thing.Container;
        for (var steps = 0; steps <= stash.Things.Count; steps++)
        {
            if (box == stash.Root)
            {
                return true;
            }

            if (!stash.Things.TryGetValue(box, out var next))
            {
                return false;
            }

            box = next.Container;
        }

        return false;
    }
}

/// <summary>stash.json in the mod's folder: the panel writes it, the server does it and takes it away.</summary>
public sealed class StashOrderFile(string modFolder)
{
    public const string Name = "stash.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string _path = Path.Combine(modFolder, Name);

    /// <summary>Null when nothing was asked, or it can't be read.</summary>
    public StashOrder? Asked()
    {
        try
        {
            return File.Exists(_path) && JsonSerializer.Deserialize<StashOrder>(File.ReadAllText(_path), Json) is { Changes: not null, Thrown: not null } order ? order : null;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    public void Ask(StashOrder order)
    {
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(order, Json));
        File.Move(_path + ".tmp", _path, true);
    }

    /// <summary>It is done, or the player has changed their mind.</summary>
    public void Forget() => File.Delete(_path);
}
