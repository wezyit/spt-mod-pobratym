using System.Text.Json;

namespace Pobratym.Team;

/// <summary>One of the "slot speciali" next to the player's pockets.</summary>
/// <param name="Name">The game's name, such as "SpecialSlot1": the key in <see cref="PlayerGear.Special"/>.</param>
/// <param name="Id">Of what is in it, in the profile. Null when it is empty.</param>
/// <param name="Item">What is in it now.</param>
/// <param name="Fixed">What is in it must stay: a quest item, one that the game doesn't let out, or one that the player has locked.</param>
public sealed record SpecialSlot(string Name, string? Id, string? Item, bool Fixed);

/// <param name="Changes">What goes in each slot that changes.</param>
/// <param name="ToStash">Ids of the things that leave the slots and aren't used again.</param>
public sealed record SpecialPlan(IReadOnlyList<SpecialChange> Changes, IReadOnlyList<string> ToStash, string? Problem);

/// <param name="Id">One the player has, null for a new one.</param>
public sealed record SpecialChange(string Slot, string Item, string? Id);

/// <summary>Works out how the player's special slots end up, without touching the profile.</summary>
public static class SpecialSlots
{
    /// <param name="wanted">See <see cref="PlayerGear.Special"/>.</param>
    /// <param name="useStash">What is in the stash is used before anything new.</param>
    /// <param name="taken">Things that are already promised to something else.</param>
    public static SpecialPlan Plan(IReadOnlyDictionary<string, string> wanted, Belongings owned, Catalog catalog, bool useStash, IReadOnlySet<string> taken)
    {
        var there = owned.SpecialSlots(catalog).ToDictionary(slot => slot.Name);
        var different = wanted.Where(pair => (there.GetValueOrDefault(pair.Key)?.Item ?? "") != pair.Value).OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList();
        var free = new List<SpecialSlot>();
        foreach (var (name, item) in different)
        {
            if (!there.TryGetValue(name, out var slot))
            {
                return No($"{catalog.NameOf(item)}: le tue tasche non hanno quello slot speciale.");
            }

            if (slot is { Fixed: true, Item: { } stuck })
            {
                return No($"{catalog.NameOf(stuck)} è bloccato nel suo slot speciale e non si può togliere.");
            }

            if (item.Length > 0 && !catalog.FitsSpecial(item, owned.PocketsItem!, name))
            {
                return No($"{catalog.NameOf(item)} non va in quello slot speciale.");
            }

            if (slot.Id is not null)
            {
                free.Add(slot);
            }
        }

        // One that only changes slot is moved, not bought again
        var changes = new List<SpecialChange>();
        var used = taken.ToHashSet();
        foreach (var (name, item) in different.Where(pair => pair.Value.Length > 0))
        {
            var own = free.FirstOrDefault(slot => slot.Item == item && !used.Contains(slot.Id!))?.Id ?? (useStash ? owned.FindInStash(item, used, catalog) : null);
            if (own is not null)
            {
                used.Add(own);
            }

            changes.Add(new SpecialChange(name, item, own));
        }

        return new SpecialPlan(changes, [.. free.Select(slot => slot.Id!).Where(id => changes.All(change => change.Id != id))], null);

        static SpecialPlan No(string problem) => new([], [], problem);
    }

    internal static bool IsLocked(RawOwned item) => item.State is { ValueKind: JsonValueKind.Object } state && state.TryGetProperty("PinLockState", out var pin)
        && (pin.ValueKind == JsonValueKind.String ? pin.GetString() == "Locked" : pin.ValueKind == JsonValueKind.Number && pin.GetInt32() == 2);
}
