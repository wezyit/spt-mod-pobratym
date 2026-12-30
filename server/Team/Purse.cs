using System.Globalization;
using Pobratym.Team;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;

namespace Pobratym;

/// <summary>
/// The player's roubles, for what they buy in the panel: the ones in the stash and in the cases in it, but not in piles locked by the player.
/// Only for when the game is closed or on its main menu, and after a backup.
/// </summary>
[Injectable]
public sealed class Purse
{
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    public long Roubles(PmcData pmc) => Of(pmc, Money.ROUBLES);

    /// <summary>The same for another currency.</summary>
    public static long Of(PmcData pmc, MongoId currency) => Piles(pmc, currency).Sum(CountOf);

    /// <summary>All of the amount, or nothing and the reason.</summary>
    public string? Pay(PmcData pmc, double roubles)
    {
        var amount = (long)Math.Ceiling(roubles);
        if (amount <= 0)
        {
            return null;
        }

        var piles = Piles(pmc, Money.ROUBLES).ToDictionary(pile => pile.Id.ToString());
        if (Payment.Pay(piles.Select(pile => (pile.Key, CountOf(pile.Value))), amount) is not { } left)
        {
            return $"Servono {amount.ToString("N0", Italian)} rubli e nello stash ne hai {piles.Values.Sum(CountOf).ToString("N0", Italian)}.";
        }

        // New piles instead of changed ones: whoever undoes puts back the list, and the old ones must still be as they were
        var gone = left.Where(pile => pile.Value == 0).Select(pile => pile.Key).ToHashSet();
        pmc.Inventory!.Items = [.. pmc.Inventory.Items!.Where(item => !gone.Contains(item.Id.ToString()))
            .Select(item => left.TryGetValue(item.Id.ToString(), out var count) ? item with { Upd = (item.Upd ?? new Upd()) with { StackObjectsCount = count } } : item)];
        return null;
    }

    private static long CountOf(Item pile) => (long)(pile.Upd?.StackObjectsCount ?? 1);

    private static IEnumerable<Item> Piles(PmcData pmc, MongoId currency)
    {
        var stash = pmc.Inventory!.Stash.ToString();
        var parents = pmc.Inventory.Items!.ToDictionary(item => item.Id.ToString(), item => item.ParentId);
        return pmc.Inventory.Items!.Where(item => item.Template == currency && item.Upd?.PinLockState != PinLockState.Locked && InStash(item.ParentId));

        bool InStash(string? parent)
        {
            for (var steps = 0; parent is not null && steps < 50; steps++)
            {
                if (parent == stash)
                {
                    return true;
                }

                parent = parents.GetValueOrDefault(parent);
            }

            return false;
        }
    }
}
