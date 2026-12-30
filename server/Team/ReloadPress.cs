using Pobratym.Team;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Eft.Inventory;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using Requirement = SPTarkov.Server.Core.Models.Eft.Hideout.Requirement;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Enums.Hideout;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Ragfair;
using SPTarkov.Server.Core.Utils;

namespace Pobratym;

/// <summary>The panel's reloading press: the ammunition crafts of the hideout's workbench, with materials from the stash or bought at the game's prices.</summary>
[Injectable]
public sealed class ReloadPress(SaveServer saves, PlayerStash stashes, StashMarket market, Purse purse, HideoutTable hideout, GlobalTable globals, ItemHelper items, InventoryHelper inventories, HandbookHelper handbook,
    TraderAssortHelper assorts, TraderHelper traderHelper, RagfairController flea, RagfairOfferService fleaOffers, RagfairLevelService fleaLevels, EventOutputHolder outputs, TimeUtil time)
{
    /// <summary>The flea market's prices move a little by themselves between the panel and the server.</summary>
    private const double Slack = 0.01;

    /// <param name="Trader">Only when they sell a limited number: what is bought here counts too.</param>
    private sealed record Source(double Price, int? Limit = null, MongoId? Trader = null, MongoId? Offer = null);

    // ---- Asking ----

    public ReloadRecipes Recipes(string profile) => Recipes(profile, out _);

    private ReloadRecipes Recipes(string profile, out Dictionary<string, Source> sources)
    {
        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var bench = pmc.Hideout?.Areas?.FirstOrDefault(area => area.Type == HideoutAreas.Workbench)?.Level ?? 0;
        var needsBench = SquadProfiles.Difficulty.Current.Rules.ReloadNeedsBench;
        var crafts = (hideout.Production.Recipes ?? []).Where(craft => craft.AreaType == HideoutAreas.Workbench && craft.Count > 0 && items.IsOfBaseclass(craft.EndProduct, BaseClasses.AMMO)).ToList();
        var needed = crafts.SelectMany(craft => craft.Requirements).Where(IsNeed).GroupBy(need => need.TemplateId!.Value).ToDictionary(group => group.Key, group => group.Max(CountOf));
        var found = sources = SourcesOf(profile, pmc, needed);

        ReloadRecipe Of(HideoutProduction craft)
        {
            var level = craft.Requirements.Where(need => need.AreaType == (int)HideoutAreas.Workbench).Max(need => need.RequiredLevel) ?? 1;
            var locked = !needsBench ? null
                : bench < level ? $"Serve il banco da lavoro del rifugio al livello {level}: il tuo è al livello {bench}."
                : craft.Locked && pmc.UnlockedInfo?.UnlockedProductionRecipe?.Contains(craft.Id) != true ? "Nel gioco non hai ancora sbloccato questa ricetta."
                : null;
            // Some crafts ask for the same thing twice
            var needs = craft.Requirements.Where(IsNeed).GroupBy(need => (Item: need.TemplateId!.Value.ToString(), Tool: need.Type == "Tool")).Select(group =>
                new ReloadNeed(group.Key.Item, group.Key.Tool ? group.Max(CountOf) : group.Sum(CountOf), group.Key.Tool, found.GetValueOrDefault(group.Key.Item)?.Price, found.GetValueOrDefault(group.Key.Item)?.Limit));
            return new ReloadRecipe(craft.Id.ToString(), craft.EndProduct.ToString(), craft.Count, level, locked, [.. needs]);
        }

        return new ReloadRecipes(profile, DateTimeOffset.Now, bench, [.. crafts.Select(Of)]);
    }

    private static bool IsNeed(Requirement need) => need is { Type: "Item" or "Tool", TemplateId: not null };

    private static int CountOf(Requirement need) => Math.Max(1, need.Count ?? 1);

    /// <summary>Where each thing costs least, among what this player can buy now with money. What can't be bought is not there.</summary>
    /// <param name="needed">With how many a batch needs: a trader who has fewer left doesn't count.</param>
    private Dictionary<string, Source> SourcesOf(string profile, PmcData pmc, IReadOnlyDictionary<MongoId, int> needed)
    {
        var best = new Dictionary<string, Source>();
        void Offer(MongoId item, Source source)
        {
            if (source.Price > 0 && !(best.GetValueOrDefault(item.ToString())?.Price <= source.Price))
            {
                best[item.ToString()] = source;
            }
        }

        // Fence sells by chance, and used things
        foreach (var trader in market.OpenTraders(pmc).Where(trader => trader.Id != Traders.FENCE))
        {
            var assort = assorts.GetAssort(profile, trader.Id);
            foreach (var item in assort.Items.Where(item => item.ParentId == "hideout" && needed.ContainsKey(item.Template)))
            {
                if (assort.BarterScheme.GetValueOrDefault(item.Id)?.FirstOrDefault() is not [{ Count: > 0 and var count } price] || !Money.GetMoneyTpls().Contains(price.Template))
                {
                    continue;
                }

                var left = item.Upd?.UnlimitedCount == true ? double.MaxValue : item.Upd?.StackObjectsCount ?? 1;
                var restricted = item.Upd?.BuyRestrictionMax is > 0;
                if (restricted)
                {
                    left = Math.Min(left, traderHelper.GetAccountTypeAdjustedTraderPurchaseLimit((double)item.Upd!.BuyRestrictionMax!, pmc.Info?.GameVersion ?? "") - (item.Upd.BuyRestrictionCurrent ?? 0));
                }

                if (left >= needed[item.Template])
                {
                    Offer(item.Template, new Source(handbook.InRoubles(count, price.Template), (int)Math.Min(left, int.MaxValue), restricted ? trader.Id : (MongoId?)null, restricted ? item.Id : (MongoId?)null));
                }
            }
        }

        foreach (var item in needed.Keys)
        {
            if (globals.Configuration.RagFair.Enabled && items.GetItem(item).Value?.Properties?.CanSellOnRagfair == true
                && !fleaLevels.IsLocked([new Item { Id = new MongoId(), Template = item }], pmc.Info?.Level ?? 0, out _)
                && fleaOffers.GetOffersOfType(item)?.Any(offer => !offer.IsTraderOffer()) == true)
            {
                Offer(item, new Source(Math.Ceiling(flea.GetItemMinAvgMaxFleaPriceValues(new GetMarketPriceRequestData { TemplateId = item }).Avg ?? 0)));
            }
        }

        return best;
    }

    // ---- Doing ----

    /// <summary>All the batches, or the reason and it is for the caller to put the profile back.</summary>
    /// <param name="made">What was made, for the player.</param>
    public string? Make(StashOrder order, Catalog catalog, List<string> made)
    {
        var profile = new MongoId(order.Profile);
        foreach (var craft in order.Crafts ?? [])
        {
            // Again each time: the one before has used things up
            if (Recipes(order.Profile, out var sources).Recipes.FirstOrDefault(each => each.Id == craft.Recipe) is not { } recipe)
            {
                return "Questa ricetta non c'è più.";
            }

            var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
            var stash = stashes.Read(pmc, catalog);
            var plan = ReloadPlan.For(recipe, craft.Batches, craft.Buy, SquadProfiles.Difficulty.Current.Rules.Prices, ReloadPlan.Owned(stash), catalog.NameOf);
            if (plan.Problem is { } problem)
            {
                return $"{catalog.NameOf(recipe.Round)}: {problem}";
            }

            if (!(plan.Cost <= craft.Cost * (1 + Slack) + 1))
            {
                return $"{catalog.NameOf(recipe.Round)}: i materiali da comprare ora costano di più. Guarda il nuovo prezzo e riprova.";
            }

            var usable = ReloadPlan.Usable(stash).ToLookup(thing => thing.Item);
            foreach (var (item, count) in plan.Taken)
            {
                Take(pmc, profile, usable[item], count);
            }

            if (purse.Pay(pmc, plan.Cost) is { } unpaid)
            {
                return unpaid;
            }

            foreach (var (item, count) in plan.Bought)
            {
                Note(profile, sources[item], count);
            }

            var tools = recipe.Needs.Where(need => need.Tool && plan.Bought.ContainsKey(need.Item)).Select(need => (need.Item, plan.Bought[need.Item]));
            var rounds = recipe.Count * craft.Batches;
            if (!Add(pmc, profile, stash, [.. tools, (recipe.Round, rounds)]))
            {
                return $"{catalog.NameOf(recipe.Round)}: nello stash non c'è posto.";
            }

            made.Add($"{rounds} {catalog.NameOf(recipe.Round)}");
        }

        return null;
    }

    private void Take(PmcData pmc, MongoId profile, IEnumerable<StashThing> piles, int count)
    {
        foreach (var pile in piles)
        {
            if (count <= 0)
            {
                return;
            }

            if (pile.Count <= count)
            {
                inventories.RemoveItem(pmc, new MongoId(pile.Id), profile);
            }
            else
            {
                pmc.Inventory!.Items!.First(item => item.Id.ToString() == pile.Id).Upd!.StackObjectsCount = pile.Count - count;
            }

            count -= pile.Count;
        }

        if (count > 0)
        {
            throw new InvalidOperationException("i conti dei materiali non tornano.");
        }
    }

    /// <summary>The trader's limit is the same one as in the game: what is bought here is counted there.</summary>
    private void Note(MongoId profile, Source source, int count)
    {
        if (source is not { Trader: { } trader, Offer: { } offer })
        {
            return;
        }

        var all = saves.GetProfile(profile).TraderPurchases ??= [];
        var from = all.GetValueOrDefault(trader) ?? (all[trader] = []);
        var before = from!.GetValueOrDefault(offer)?.PurchaseCount ?? 0;
        from[offer] = new TraderPurchaseData { PurchaseCount = before + count, PurchaseTimestamp = time.GetTimeStamp() };
    }

    /// <summary>First on the piles that are not full, then in new ones. They don't count as found in raid, or they could be sold on the flea market for more than they cost.</summary>
    private bool Add(PmcData pmc, MongoId profile, Stash before, IReadOnlyList<(string Item, int Count)> things)
    {
        var fresh = new List<List<Item>>();
        foreach (var (item, wanted) in things)
        {
            var most = Math.Max(1, items.GetItem(item).Value?.Properties?.StackMaxSize ?? 1);
            var left = wanted;
            foreach (var pile in most == 1 ? [] : pmc.Inventory!.Items!.Where(pile => pile.Template == item && pile.Upd is { SpawnedInSession: not true, StackObjectsCount: > 0 }
                && before.Things.TryGetValue(pile.Id.ToString(), out var thing) && before.KeptBecause(thing.Id) is null).ToList())
            {
                var more = (int)Math.Clamp(most - pile.Upd!.StackObjectsCount!.Value, 0, left);
                pile.Upd.StackObjectsCount += more;
                left -= more;
            }

            for (; left > 0; left -= most)
            {
                fresh.Add([new Item { Id = new MongoId(), Template = item, Upd = new Upd { StackObjectsCount = Math.Min(left, most) } }]);
            }
        }

        if (fresh.Count == 0)
        {
            return true;
        }

        outputs.ResetOutput(profile);
        try
        {
            var output = outputs.GetOutput(profile);
            inventories.AddItemsToStash(profile, new AddItemsDirectRequest { ItemsWithModsToAdd = fresh, FoundInRaid = false, UseSortingTable = false }, pmc, output);
            return output.Warnings is not { Count: > 0 };
        }
        finally
        {
            outputs.ResetOutput(profile);
        }
    }
}
