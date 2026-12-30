using Pobratym.Team;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace Pobratym;

/// <summary>Does in the player's stash what they arranged in the panel.</summary>
[Injectable]
public sealed class PlayerStash(SaveServer saves, InventoryHelper helper, JsonUtil json, ICloner cloner)
{
    public Stash Read(PmcData pmc, Catalog catalog)
    {
        var rows = (int)(pmc.Bonuses?.FirstOrDefault(bonus => bonus.Type == BonusType.StashRows)?.Value ?? 0);
        return Stash.Parse(json.Serialize(pmc.Inventory!.Items)!, pmc.Inventory.Stash.ToString()!, rows, catalog, pmc.Inventory.Equipment.ToString());
    }

    /// <summary>All of the order, or nothing and the reason.</summary>
    /// <param name="undo">Puts the profile in memory back as it was, for when it can't be saved.</param>
    public string? Apply(StashOrder order, Catalog catalog, out Action undo)
    {
        var pmc = saves.GetProfile(order.Profile).CharacterData!.PmcData!;
        var inventory = pmc.Inventory!;
        var now = Read(pmc, catalog);
        var (items, keys, favorites, insured) = (inventory.Items, inventory.FastPanel?.ToDictionary(pair => pair.Key, pair => pair.Value), inventory.FavoriteItems, pmc.InsuredItems?.ToList());
        undo = () => (inventory.Items, inventory.FastPanel, inventory.FavoriteItems, pmc.InsuredItems) = (items, keys, favorites, insured);
        var (after, problem) = order.ApplyTo(now, catalog);
        if (after is null)
        {
            return problem;
        }

        inventory.Items = cloner.Clone(items)!;
        var known = inventory.Items.ToDictionary(item => item.Id.ToString());
        foreach (var next in after.Things.Values.Where(thing => thing != now.Things[thing.Id]))
        {
            var was = now.Things[next.Id];
            var item = known[next.Id];
            item.ParentId = next.Container;
            item.SlotId = next.Grid;
            // One that never had a place and wasn't moved is left for the game to place
            if (next.IsPlaced)
            {
                item.Location = new ItemLocationOrIndex(new ItemLocation { X = next.X, Y = next.Y, R = next.Turned ? ItemRotation.Vertical : ItemRotation.Horizontal, IsSearched = true });
            }

            if (next.Count != was.Count)
            {
                (item.Upd ??= new Upd()).StackObjectsCount = next.Count;
            }

            if (next.Pin != was.Pin)
            {
                (item.Upd ??= new Upd()).PinLockState = (PinLockState)(int)next.Pin;
            }
        }

        // With all that is mounted on them, and their insurance
        var gone = now.Things.Keys.Where(id => !after.Things.ContainsKey(id)).ToList();
        foreach (var id in gone.Where(id => inventory.Items.Any(item => item.Id.ToString() == id)).ToList())
        {
            helper.RemoveItem(pmc, new MongoId(id), order.Profile);
        }

        var left = inventory.Items.Select(item => item.Id).ToHashSet();
        foreach (var key in inventory.FastPanel?.Where(pair => !left.Contains(pair.Value)).Select(pair => pair.Key).ToList() ?? [])
        {
            inventory.FastPanel!.Remove(key);
        }

        inventory.FavoriteItems = inventory.FavoriteItems?.Where(left.Contains).ToList();
        return null;
    }
}
