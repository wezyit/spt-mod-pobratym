using Pobratym.Team;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace Pobratym;

/// <summary>What the player owns, and getting dressed with it.</summary>
[Injectable]
public sealed class PlayerInventory(SaveServer saves, InventoryHelper helper, JsonUtil json, ICloner cloner)
{
    public Belongings Of(MongoId profile)
    {
        var inventory = saves.GetProfile(profile).CharacterData!.PmcData!.Inventory!;
        return Belongings.Parse(json.Serialize(inventory.Items)!, inventory.Equipment.ToString()!, inventory.Stash.ToString()!);
    }

    /// <summary>
    /// Moves the chosen items from the stash to the body, and what was there to the stash. Places that were not chosen stay as they are.
    /// Gives the reason, and changes nothing, when it can't be done as a whole.
    /// </summary>
    public string? PutOn(MongoId profile, Loadout loadout, Catalog catalog)
    {
        var owned = Of(profile);
        var (chosen, problem) = Wardrobe.Choose(loadout, owned, catalog);
        if (problem is not null)
        {
            return problem;
        }

        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var inventory = pmc.Inventory!;
        var before = inventory.Items;
        // The helper reads the stash from the profile, so the copy takes its place until it is known that everything fits
        inventory.Items = cloner.Clone(before)!;
        var done = false;
        try
        {
            var items = inventory.Items.ToDictionary(item => item.Id.ToString());
            var removed = chosen.Keys.Select(owned.InSlot).OfType<string>().Where(id => !chosen.Values.Contains(id)).ToList();
            foreach (var (slot, id) in chosen)
            {
                items[id].ParentId = inventory.Equipment.ToString();
                items[id].SlotId = slot.ToString();
                items[id].Location = null;
            }

            foreach (var id in removed)
            {
                var stash = helper.GetStashSlotMap(pmc);
                if (helper.PlaceItemInContainer(stash, inventory.Items.GetItemWithChildren(id), inventory.Stash.ToString()!).Success != true)
                {
                    return $"Nello stash non c'è posto per {catalog.NameOf(items[id].Template)}, che hai addosso.";
                }
            }

            // Quick keys for what has just been taken off
            foreach (var key in inventory.FastPanel?.Where(pair => removed.Contains(pair.Value.ToString())).Select(pair => pair.Key).ToList() ?? [])
            {
                inventory.FastPanel!.Remove(key);
            }

            done = true;
            return null;
        }
        finally
        {
            if (!done)
            {
                inventory.Items = before;
            }
        }
    }
}
