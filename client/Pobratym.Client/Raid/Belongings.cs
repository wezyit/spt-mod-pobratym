using EFT;
using EFT.InventoryLogic;

namespace Pobratym.Client.Raid;

internal sealed record Belonging(Item Item, string Name, int Value);

/// <summary>What someone carries and could give away: loose things in pockets, rig and backpack, not what they are fighting with.</summary>
internal static class Belongings
{
    private static readonly EquipmentSlot[] Slots = [EquipmentSlot.Pockets, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack];

    public static List<Belonging> Of(BotOwner bot)
    {
        var found = new List<Belonging>();
        try
        {
            var equipment = bot.GetPlayer.InventoryController.Inventory.Equipment;
            foreach (var slot in Slots)
            {
                if (equipment.GetSlot(slot)?.ContainedItem?.TryCast<CompoundItem>()?.Grids is not { } grids)
                {
                    continue;
                }

                foreach (var grid in grids)
                {
                    var items = grid.ContainedItems.ItemsList;
                    for (var i = 0; i < items.Count; i++)
                    {
                        // Without magazines they couldn't defend themselves on the way home
                        var item = items[i];
                        if (item == null || item.QuestItem || item.Template.Unlootable || item.TryCast<Magazine>() != null)
                        {
                            continue;
                        }

                        var count = Math.Max(1, item.StackObjectsCount);
                        var name = LocalizationExtensions.LocalizedName(item);
                        found.Add(new Belonging(item, count > 1 ? $"{name} x{count}" : name, item.Template.CreditsPrice * count));
                    }
                }
            }
        }
        catch (Exception e)
        {
            // They can still talk with empty hands
            Plugin.Logger.LogError(e);
        }

        return found;
    }
}
