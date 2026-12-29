namespace Pobratym.Team;

/// <summary>Checks whether the player can put on what they chose among their own things.</summary>
public static class Wardrobe
{
    /// <summary>
    /// For each place, which item of the player goes there; the panel can use it to show the problem before ordering.
    /// Medicines, grenades and rounds are not moved: the player packs those in the game.
    /// </summary>
    public static (IReadOnlyDictionary<GearSlot, string> Chosen, string? Problem) Choose(Loadout loadout, Belongings owned, Catalog catalog)
    {
        var chosen = new Dictionary<GearSlot, string>();
        var taken = new HashSet<string>();
        foreach (var (slot, gear) in loadout.Slots.Where(pair => pair.Value is not null).OrderBy(pair => pair.Key))
        {
            if (!catalog.Fits(gear.Item, slot))
            {
                return (chosen, $"{catalog.NameOf(gear.Item)} non esiste o non va in questo slot ({slot}).");
            }

            // Without a precise choice, the one already in place is fine
            var wanted = gear.Owned is null && owned.InSlot(slot) is { } worn && owned.TemplateOf(worn) == gear.Item ? gear with { Owned = worn } : gear;
            if (owned.Find(wanted, taken, catalog, worn: true) is not { } item)
            {
                return (chosen, $"{catalog.NameOf(gear.Item)}: non ce l'hai, o l'hai scelto due volte.");
            }

            taken.Add(item.Id);
            chosen[slot] = item.Id;
        }

        if (chosen.Count == 0)
        {
            return (chosen, "Non hai scelto nessun equipaggiamento.");
        }

        // Also against what stays on from before
        var final = Enum.GetValues<GearSlot>()
            .Select(slot => (Slot: slot, Item: chosen.GetValueOrDefault(slot) ?? (owned.InSlot(slot) is { } worn && !taken.Contains(worn) ? worn : null)))
            .Where(place => place.Item is not null)
            .Select(place => (place.Slot, Item: owned.TemplateOf(place.Item!)!))
            .ToList();
        foreach (var (slot, item) in final)
        {
            foreach (var (otherSlot, other) in final.Where(place => place.Slot > slot))
            {
                if (catalog.Clash(slot, item, otherSlot, other))
                {
                    return (chosen, $"{catalog.NameOf(other)} non si può portare insieme a {catalog.NameOf(item)}.");
                }
            }
        }

        return (chosen, null);
    }
}
