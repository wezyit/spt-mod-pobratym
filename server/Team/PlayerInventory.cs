using Pobratym.Team;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace Pobratym;

/// <summary>What the player owns, and getting dressed with it.</summary>
[Injectable]
public sealed class PlayerInventory(SaveServer saves, InventoryHelper helper, JsonUtil json, ICloner cloner, KitItems kits)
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

    /// <summary>
    /// Puts brand new equipment straight on the player's PMC. What was in its place goes to the stash with all that is in it.
    /// Gives the reason, and changes nothing, when it can't be done as a whole.
    /// </summary>
    /// <param name="ownFirst">Uses what they have before anything new: see <see cref="Reuse"/>.</param>
    /// <param name="notes">What came out different from what they chose.</param>
    public string? PutOnNew(MongoId profile, Loadout loadout, IReadOnlyList<WeaponBuild> builds, Catalog catalog, bool ownFirst, out IReadOnlyList<string> notes)
    {
        var owned = Of(profile);
        var plan = Dressing.Plan(loadout, builds, owned, catalog);
        plan = ownFirst ? Reuse.Of(plan, owned, catalog) : plan;
        notes = plan.Notes;
        if (plan.Problem is not null)
        {
            return plan.Problem;
        }

        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var inventory = pmc.Inventory!;
        var before = inventory.Items;
        inventory.Items = cloner.Clone(before)!;
        var done = false;
        try
        {
            var all = inventory.Items;
            var stash = inventory.Stash.ToString()!;
            var known = all.ToDictionary(item => item.Id.ToString());
            foreach (var (id, left) in plan.Piles)
            {
                if (left == 0)
                {
                    all.Remove(known[id]);
                }
                else
                {
                    (known[id].Upd ??= new Upd()).StackObjectsCount = left;
                }
            }

            foreach (var own in plan.Moved)
            {
                // Without a place on the body it goes to the stash below, with the new things in the same case
                (known[own.Id].ParentId, known[own.Id].SlotId, known[own.Id].Location) = (own.Parent, own.Slot, kits.PlaceOf(own));
            }

            // First what has to leave: the new things would be in the same place
            foreach (var id in plan.ToStash)
            {
                var old = all.GetItemWithChildren(new MongoId(id));
                if (helper.PlaceItemInContainer(helper.GetStashSlotMap(pmc), old, stash).Success != true)
                {
                    return $"Nello stash non c'è posto per {catalog.NameOf(old[0].Template)}, che hai addosso: libera un po' di spazio e riprova.";
                }
            }

            var loose = plan.Added.Where(item => item.Parent is null).SelectMany(root => WithParts(root, plan.Added)).Select(item => item.Id).ToHashSet();
            all.AddRange(plan.Added.Where(item => !loose.Contains(item.Id)).Select(kits.ToItem));
            foreach (var own in plan.Moved.Where(item => item.Parent is null))
            {
                if (helper.PlaceItemInContainer(helper.GetStashSlotMap(pmc), all.GetItemWithChildren(new MongoId(own.Id)), stash).Success != true)
                {
                    return $"{catalog.NameOf(own.Template)} non entra in quello che indossi, e nello stash non c'è posto.";
                }
            }

            foreach (var root in plan.Added.Where(item => item.Parent is null))
            {
                var things = WithParts(root, plan.Added).Select(kits.ToItem).ToList();
                if (helper.PlaceItemInContainer(helper.GetStashSlotMap(pmc), things, stash).Success != true)
                {
                    return $"{catalog.NameOf(root.Template)} non entra in quello che indossi, e nello stash non c'è posto.";
                }

                all.AddRange(things);
            }

            // A weapon that was already theirs stays, but the stock goes as in the build
            foreach (var (slot, gear) in loadout.Slots)
            {
                if (gear?.Build is { } id && builds.FirstOrDefault(build => build.Id == id) is { } chosen
                    && all.FirstOrDefault(item => item.ParentId == inventory.Equipment!.Value.ToString() && item.SlotId == slot.ToString()) is { } weapon)
                {
                    foreach (var part in all.GetItemWithChildren(weapon.Id).Where(part => catalog.CanFold(part.Template)))
                    {
                        (part.Upd ??= new Upd()).Foldable = new UpdFoldable { Folded = chosen.Folded };
                    }
                }
            }

            // Quick keys for what is no longer on the body
            var kept = all.GetItemWithChildren(inventory.Equipment!.Value).Select(item => item.Id.ToString()).ToHashSet();
            foreach (var key in inventory.FastPanel?.Where(pair => !kept.Contains(pair.Value.ToString())).Select(pair => pair.Key).ToList() ?? [])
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

    private static IEnumerable<KitItem> WithParts(KitItem root, IReadOnlyList<KitItem> all) =>
        all.Where(item => item.Parent == root.Id).SelectMany(part => WithParts(part, all)).Prepend(root);
}
