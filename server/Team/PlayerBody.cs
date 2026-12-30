using Pobratym.Team;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils.Cloners;

namespace Pobratym;

/// <summary>
/// Clothes, face, secure container and special slots of the player's PMC, which no message of the game can bring: they are written in the profile.
/// Only for when the game is closed, and after a backup.
/// </summary>
[Injectable]
public sealed class PlayerBody(SaveServer saves, PlayerInventory inventories, InventoryHelper helper, KitItems items, TemplateTable templates, ICloner cloner)
{
    /// <summary>Changes everything that was asked, or nothing and gives the reason.</summary>
    /// <param name="onlyOwned">The container, what goes in it and what goes in the special slots must be in the stash.</param>
    /// <param name="ownFirst">What is in the stash is used, and only the rest is new.</param>
    public string? Apply(MongoId profile, PlayerGear gear, Catalog catalog, bool onlyOwned, bool ownFirst)
    {
        var full = saves.GetProfile(profile);
        var pmc = full.CharacterData!.PmcData!;
        var side = pmc.Info?.Side ?? "";
        var body = catalog.BodyOf(gear.Outfit, side);
        if ((gear.Outfit.Upper is not null && body.Body is null) || (gear.Outfit.Lower is not null && body.Feet is null) || (gear.Outfit.Head is not null && body.Head is null))
        {
            return "Un vestito o il volto che hai scelto non esiste o non è della tua fazione.";
        }

        // First what can fail
        var inventory = pmc.Inventory!;
        var before = inventory.Items;
        inventory.Items = cloner.Clone(before)!;
        var problem = "Errore imprevisto.";
        try
        {
            problem = Fill(profile, pmc, gear, catalog, onlyOwned, ownFirst) ?? FillSpecial(profile, pmc, gear, catalog, onlyOwned, ownFirst);
        }
        finally
        {
            if (problem is not null)
            {
                inventory.Items = before;
            }
        }

        if (problem is not null)
        {
            return problem;
        }

        // The same that SPT does when a suit is bought and put on
        var looks = pmc.Customization ??= new SPTarkov.Server.Core.Models.Eft.Common.Tables.Customization();
        looks.Head = body.Head is { } head ? new MongoId(head) : looks.Head;
        looks.Body = body.Body is { } torso ? new MongoId(torso) : looks.Body;
        looks.Hands = body.Hands is { } hands ? new MongoId(hands) : looks.Hands;
        looks.Feet = body.Feet is { } feet ? new MongoId(feet) : looks.Feet;
        var unlocks = full.CustomisationUnlocks ??= [];
        foreach (var suit in new[] { gear.Outfit.Upper, gear.Outfit.Lower }.OfType<string>())
        {
            if (unlocks.Concat(templates.CustomisationStorage).All(known => known.Id.ToString() != suit))
            {
                unlocks.Add(new CustomisationStorage { Id = new MongoId(suit), Source = "unlockedInGame", Type = "suite" });
            }
        }

        return null;
    }

    private string? Fill(MongoId profile, PmcData pmc, PlayerGear gear, Catalog catalog, bool onlyOwned, bool ownFirst)
    {
        if (gear.SecureContainer is null && gear.SecureContents.Count == 0)
        {
            return null;
        }

        var inventory = pmc.Inventory!;
        var equipment = inventory.Equipment.ToString()!;
        var stash = inventory.Stash.ToString()!;
        var owned = inventories.Of(profile);
        if (owned.Secure(catalog) is not { } now || inventory.Items!.FirstOrDefault(item => item.ParentId == equipment && item.SlotId == Packing.Secure) is not { } box)
        {
            return "Il tuo personaggio non ha una tasca segreta.";
        }

        var wanted = gear.SecureContainer ?? now.Item;
        if (gear.SecureContainer is not null && !catalog.IsSecureContainer(wanted))
        {
            return $"{catalog.NameOf(wanted)} non è una tasca segreta che puoi avere.";
        }

        var plan = SecureBox.Plan(wanted, gear.SecureContents, now.Things, catalog);
        if (plan.Problem is not null)
        {
            return plan.Problem;
        }

        var all = inventory.Items!;
        var taken = new HashSet<string>();
        Item? old = null;
        if (wanted != now.Item)
        {
            var own = ownFirst ? owned.FindEmptyInStash(wanted, taken, catalog) : null;
            if (!onlyOwned && own is null)
            {
                box.Template = new MongoId(wanted);
                box.Upd = null;
            }
            else
            {
                if ((own ?? owned.FindInStash(wanted, taken, catalog)) is not { } other)
                {
                    return $"{catalog.NameOf(wanted)}: nello stash non c'è.";
                }

                if (all.Any(item => item.ParentId == other))
                {
                    return $"{catalog.NameOf(wanted)}: prima svuotala nel gioco.";
                }

                old = box;
                box = all.First(item => item.Id.ToString() == other);
                (box.ParentId, box.SlotId, box.Location) = (equipment, Packing.Secure, null);
            }
        }

        // Out of the way first: the stash must not be counted before what leaves it has left
        var leaving = plan.ToStash.Select(id => all.First(item => item.Id.ToString() == id)).ToList();
        foreach (var (id, content) in plan.Placed)
        {
            Item? item;
            if (id is not null)
            {
                item = all.First(item => item.Id.ToString() == id);
            }
            else if ((onlyOwned || ownFirst ? owned.FindInStash(content.Item, taken, catalog) : null) is var found && (onlyOwned || found is not null))
            {
                if (found is null)
                {
                    return $"{catalog.NameOf(content.Item)}: nello stash non ce ne sono abbastanza.";
                }

                taken.Add(found);
                item = all.First(item => item.Id.ToString() == found);
            }
            else
            {
                var added = KitBuilder.Single(content, gear.Loadout, catalog).Select(items.ToItem).ToList();
                all.AddRange(added);
                item = added[0];
            }

            item.ParentId = box.Id.ToString();
            item.SlotId = content.Grid;
            item.Location = new ItemLocationOrIndex(new ItemLocation { X = content.X, Y = content.Y, R = content.Turned ? ItemRotation.Vertical : ItemRotation.Horizontal });
        }

        foreach (var item in old is null ? leaving : leaving.Append(old))
        {
            if (helper.PlaceItemInContainer(helper.GetStashSlotMap(pmc), all.GetItemWithChildren(item.Id), stash).Success != true)
            {
                return $"Nello stash non c'è posto per {catalog.NameOf(item.Template)}, che ora è nella tasca segreta.";
            }
        }

        return null;
    }

    private string? FillSpecial(MongoId profile, PmcData pmc, PlayerGear gear, Catalog catalog, bool onlyOwned, bool ownFirst)
    {
        if (gear.Special.Count == 0)
        {
            return null;
        }

        var plan = SpecialSlots.Plan(gear.Special, inventories.Of(profile), catalog, onlyOwned || ownFirst, new HashSet<string>());
        if (plan.Problem is not null)
        {
            return plan.Problem;
        }

        if (onlyOwned && plan.Changes.FirstOrDefault(change => change.Id is null) is { } missing)
        {
            return $"{catalog.NameOf(missing.Item)}: nello stash non c'è.";
        }

        var inventory = pmc.Inventory!;
        var all = inventory.Items!;
        var equipment = inventory.Equipment.ToString();
        if (plan.Changes.Count + plan.ToStash.Count == 0)
        {
            return null;
        }

        var pockets = all.First(item => item.ParentId == equipment && item.SlotId == Packing.Pockets);
        foreach (var change in plan.Changes)
        {
            Item item;
            if (change.Id is not null)
            {
                item = all.First(item => item.Id.ToString() == change.Id);
            }
            else
            {
                var added = KitBuilder.Single(new Pobratym.Team.Content(change.Item, "", "", 0, 0), gear.Loadout, catalog).Select(items.ToItem).ToList();
                all.AddRange(added);
                item = added[0];
            }

            (item.ParentId, item.SlotId, item.Location) = (pockets.Id.ToString(), change.Slot, null);
        }

        foreach (var id in plan.ToStash)
        {
            var old = all.GetItemWithChildren(new MongoId(id));
            if (helper.PlaceItemInContainer(helper.GetStashSlotMap(pmc), old, inventory.Stash.ToString()!).Success != true)
            {
                return $"Nello stash non c'è posto per {catalog.NameOf(old[0].Template)}, che ora è in uno slot speciale.";
            }
        }

        // Quick keys for what is no longer on the body
        foreach (var key in inventory.FastPanel?.Where(pair => plan.ToStash.Contains(pair.Value.ToString())).Select(pair => pair.Key).ToList() ?? [])
        {
            inventory.FastPanel!.Remove(key);
        }

        return null;
    }
}
