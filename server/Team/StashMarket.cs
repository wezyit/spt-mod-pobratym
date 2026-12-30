using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Ragfair;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Models.Eft.Repair;
using SPTarkov.Server.Core.Models.Eft.Trade;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Services.Ragfair;
using SPTarkov.Server.Core.Utils.Cloners;

namespace Pobratym;

/// <summary>
/// Sells and repairs what is in the stash, for the panel. Nothing here is cheaper or better than in the game: the traders, the flea market and
/// the repairs are the server's own, and the prices the game works out by itself are worked out here in the same way.
/// </summary>
[Injectable]
public sealed class StashMarket(SaveServer saves, PlayerStash stashes, TradersTable traders, TraderHelper traderHelper, TradeHelper trade, FenceService fence, ItemHelper items, HandbookHelper handbook,
    GlobalTable globals, LocaleService locales, RagfairController flea, RagfairLevelService fleaLevels, RagfairTaxService fleaTax, RagfairPriceService fleaPrices, RagfairSellHelper fleaSales,
    RagfairOfferService fleaOffers, RepairController repairs, EventOutputHolder outputs, RagfairConfig fleaConfig, RepairConfig repairConfig, ICloner cloner, ISptLogger<StashMarket> logger)
{
    /// <summary>A price may move by this much between the panel and the server without asking again.</summary>
    private const double Slack = 0.01;

    // ---- Asking ----

    public StashQuotes Quote(string profile, Catalog catalog)
    {
        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var inventory = pmc.Inventory!;
        var stash = stashes.Read(pmc, catalog);
        var byId = inventory.Items!.ToDictionary(item => item.Id.ToString());
        var children = inventory.Items!.Where(item => item.ParentId is not null).ToLookup(item => item.ParentId!);
        var open = OpenTraders(pmc);
        var averages = new Dictionary<MongoId, double>();
        var things = new Dictionary<string, StashQuote>();
        foreach (var thing in stash.Things.Values)
        {
            try
            {
                var whole = WithParts(byId[thing.Id], children);
                things[thing.Id] = QuoteOf(whole, pmc, open, stash.In(thing.Id).Any(), averages);
            }
            catch (Exception e)
            {
                // One broken item of some mod must not hide the prices of all the others
                logger.Warning($"[Pobratym] Prezzo di {thing.Item}: {e.Message}");
            }
        }

        // What can be repaired where it is: the vest they have on, and the plates in the others
        foreach (var id in stash.Armour.SelectMany(piece => piece.Plates.Select(plate => plate.Id).Prepend(piece.Id)).Where(id => !things.ContainsKey(id)))
        {
            try
            {
                var whole = WithParts(byId[id], children);
                things[id] = new StashQuote(1, new Dictionary<string, double>(), null, "è in uso", [.. open.Select(trader => RepairPrice(whole, trader, pmc)).OfType<RepairQuote>()]);
            }
            catch (Exception e)
            {
                logger.Warning($"[Pobratym] Riparazione di {byId[id].Template}: {e.Message}");
            }
        }

        var names = locales.GetLocaleDb("it");
        return new StashQuotes(profile, DateTimeOffset.Now,
            [.. open.Select(trader => new StashTrader(trader.Id, names.GetValueOrDefault($"{trader.Id} Nickname") ?? trader.Nickname ?? trader.Id, CurrencyOf(trader), handbook.InRoubles(1, CurrencyOf(trader))))],
            FreeOffers(pmc), things);
    }

    private StashQuote QuoteOf(List<Item> whole, PmcData pmc, IReadOnlyList<TraderBase> open, bool isFull, Dictionary<MongoId, double> averages)
    {
        var root = whole[0];
        var count = Math.Max(1, (int)(root.Upd?.StackObjectsCount ?? 1));
        var prices = new Dictionary<string, double>();
        FleaQuote? listed = null;
        string? noFlea = "non è vuoto";
        if (!isFull)
        {
            foreach (var trader in open)
            {
                if (TraderPrice(whole, trader, pmc) is > 0 and var price)
                {
                    prices[trader.Id] = price;
                }
            }

            noFlea = WhyNoFlea(whole, pmc);
            listed = noFlea is null ? FleaPrice(whole, pmc, count, averages) : null;
        }

        return new StashQuote(count, prices, listed, noFlea, [.. open.Select(trader => RepairPrice(whole, trader, pmc)).OfType<RepairQuote>()]);
    }

    private static List<Item> WithParts(Item root, ILookup<string, Item> children)
    {
        var whole = new List<Item> { root };
        for (var i = 0; i < whole.Count; i++)
        {
            whole.AddRange(children[whole[i].Id.ToString()]);
        }

        return whole;
    }

    internal List<TraderBase> OpenTraders(PmcData pmc) =>
        [.. traders.Select(pair => pair.Value.Base).Where(trader => pmc.TradersInfo?.GetValueOrDefault(trader.Id) is { Unlocked: true } info && info.Disabled != true && trader.Currency is not null)];

    private static string CurrencyOf(TraderBase trader) => trader.Currency!.Value.GetCurrencyTpl().ToString();

    // ---- Traders ----

    /// <summary>What the trader gives, in their currency, or null when they don't buy it. As the server does for what a scav sells to Fence, which is the game's own way.</summary>
    private double? TraderPrice(List<Item> whole, TraderBase trader, PmcData pmc)
    {
        if (Money.GetMoneyTpls().Contains(whole[0].Template) || !traderHelper.TraderBuysItem(trader, whole[0].Template))
        {
            return null;
        }

        var price = whole.Sum(item => WorthOf(item) * (traderHelper.TraderBuysItem(trader, item.Template) ? 1 : (trader.ProhibitedItemsSellModifier ?? 0) / 100d));
        price = Math.Floor(price * Math.Round(1 - traderHelper.GetLoyaltyLevel(trader.Id, pmc).BuyPriceCoefficient / 100, 3));
        if (trader.Id == Traders.FENCE)
        {
            price = Math.Floor(price / Math.Round(fence.GetFenceInfo(pmc)?.PriceModifier ?? 1, 3));
        }

        return Math.Floor(price / handbook.InRoubles(1, CurrencyOf(trader)));
    }

    /// <summary>The handbook's price of the pile in the condition it is in.</summary>
    private double WorthOf(Item item)
    {
        var price = handbook.GetTemplatePrice(item.Template);
        if (items.GetItem(item.Template).Value?.Properties is not { } properties || item.Upd is not { } state || price < 1e-6)
        {
            return price;
        }

        if (state.Repairable is { } wear && properties.Durability > 0)
        {
            var most = Math.Ceiling(wear.MaxDurability ?? 0);
            price = price * (most / properties.Durability.Value + (most == 0 ? 0.01 : 0)) - properties.RepairCost * (most - Math.Ceiling(wear.Durability ?? 0));
        }

        if (state.Buff?.Value is { } strength)
        {
            var bonus = globals.Configuration.RepairSettings.ItemEnhancementSettings;
            price *= 1 + Math.Abs(strength - 1) * state.Buff.BuffType switch
            {
                RepairBuffType.DamageReduction => bonus.DamageReduction.PriceModifierValue,
                RepairBuffType.MalfunctionProtections => bonus.MalfunctionProtections.PriceModifierValue,
                RepairBuffType.WeaponSpread => bonus.WeaponSpread.PriceModifierValue,
                _ => 0,
            };
        }

        if (state.Dogtag is { } tag)
        {
            price *= tag.Level ?? 0;
        }

        if (state.Key is { } key && properties.MaximumNumberOfUsage is > 0 and var uses)
        {
            price = price / uses * (uses - (key.NumberOfUsages ?? 0));
        }

        if (properties.MaxResource is > 0 and var full)
        {
            price = state.Resource?.Value is { } left ? price * 0.1 + price * 0.9 / full * left : price;
            price = state.SideEffect?.Value is { } effect ? price * 0.1 + price * 0.9 / full * effect : price;
            price = state.FoodDrink?.HpPercent is { } food ? price / full * food : price;
        }

        if (state.MedKit?.HpResource is { } health && properties.MaxHpResource is > 0 and var healthy)
        {
            price = price / healthy * health;
        }

        if (state.RepairKit?.Resource is { } kit && properties.MaxRepairResource is > 0 and var fresh)
        {
            price = price / fresh * Math.Max(kit, 1);
        }

        return Math.Max(0, price) * (state.StackObjectsCount ?? 1);
    }

    // ---- Flea market ----

    internal int FreeOffers(PmcData pmc)
    {
        if (globals.Configuration.RagFair.MaxActiveOfferCount is not { } steps || pmc.RagfairInfo is not { } info)
        {
            return 0;
        }

        // Some editions of the game have one more: leaving it free is better than being refused
        var rating = info.Rating ?? 0;
        var most = steps.FirstOrDefault(step => rating >= step.From && rating < step.To)?.Count ?? steps.Min(step => step.Count);
        return Math.Max(0, (int)most - (info.Offers?.Count ?? 0));
    }

    private string? WhyNoFlea(List<Item> whole, PmcData pmc)
    {
        if (!globals.Configuration.RagFair.Enabled || pmc.RagfairInfo?.Offers is null)
        {
            return "il mercatino è chiuso";
        }

        if (Money.GetMoneyTpls().Contains(whole[0].Template) || whole.Any(item => items.GetItem(item.Template).Value?.Properties?.CanSellOnRagfair != true))
        {
            return "non si può mettere in vendita";
        }

        if (fleaLevels.IsLocked(whole, pmc.Info?.Level ?? 0, out var level))
        {
            return level < 0 ? "non si può mettere in vendita" : $"serve il livello {level}";
        }

        return globals.Configuration.RagFair.IsOnlyFoundInRaidAllowed && whole[0].Upd?.SpawnedInSession != true ? "non è stato trovato in raid" : null;
    }

    /// <summary>The highest price at which the server is sure to find a buyer, or nearly so.</summary>
    private FleaQuote? FleaPrice(List<Item> whole, PmcData pmc, int count, Dictionary<MongoId, double> averages)
    {
        var root = whole[0];
        if (!averages.TryGetValue(root.Template, out var average))
        {
            averages[root.Template] = average = flea.GetItemMinAvgMaxFleaPriceValues(new GetMarketPriceRequestData { TemplateId = root.Template }).Avg ?? 0;
        }

        if (items.IsOfBaseclass(root.Template, BaseClasses.WEAPON))
        {
            average = fleaPrices.GetWeaponPriceWithMods(whole);
        }

        var quality = items.GetItemQualityModifierForItems(whole, true);
        var going = average * quality;
        if (going < 1)
        {
            return null;
        }

        var unit = Math.Floor(going * fleaConfig.Sell.Chance.SellMultiplier);
        double Chance() => fleaSales.CalculateSellChance(going, unit, quality);
        var sure = Math.Min(100, fleaConfig.Sell.Chance.MaxSellChancePercent);
        for (var i = 0; i < 150 && unit > 1 && Chance() < sure; i++)
        {
            unit = Math.Max(1, Math.Floor(unit * 0.98));
        }

        return new FleaQuote(unit, FeeOf(root, pmc, unit, count), (int)Math.Clamp(Chance(), 0, 100));
    }

    private double FeeOf(Item root, PmcData pmc, double unit, int count)
    {
        // The server writes on what it is given
        var copy = cloner.Clone(root)!;
        return fleaConfig.Sell.Fees ? fleaTax.CalculateTax(copy, pmc, unit, count, false) : 0;
    }

    // ---- Repairs ----

    /// <summary>What can be repaired of it: a weapon, or a piece of armour with what is sewn in it. Mounted plates are things of their own.</summary>
    private IEnumerable<(Item Item, TemplateItemProperties Kind, double Missing)> Worn(List<Item> whole)
    {
        foreach (var item in whole.Where((item, index) => index == 0 || (item.ParentId == whole[0].Id.ToString() && items.IsOfBaseclass(item.Template, BaseClasses.BUILT_IN_INSERTS))))
        {
            if (item.Upd?.Repairable is { Durability: { } now, MaxDurability: { } most } && most - now >= 0.5 && items.GetItem(item.Template).Value?.Properties is { RepairCost: > 0 } kind
                && (kind.ArmorMaterial is not null || items.IsOfBaseclass(item.Template, BaseClasses.WEAPON)))
            {
                yield return (item, kind, most - now);
            }
        }
    }

    private RepairQuote? RepairPrice(List<Item> whole, TraderBase trader, PmcData pmc)
    {
        if (trader.Repair is not { Availability: true } shop)
        {
            return null;
        }

        var worn = Worn(whole).ToList();
        if (worn.Count == 0 || worn.Any(part => shop.ExcludedIdList?.Contains(part.Item.Template.ToString()) == true || (shop.ExcludedCategory is { Count: > 0 } not && items.IsOfBaseclasses(part.Item.Template, not))))
        {
            return null;
        }

        // The same sums as RepairService, which does them only while it repairs
        var extra = traderHelper.GetLoyaltyLevel(trader.Id, pmc).RepairPriceCoefficient;
        var rate = extra <= 0 ? 1 : extra / 100 + 1;
        double cost = 0, least = 0, most = 0, whenNew = 0;
        foreach (var (item, kind, missing) in worn)
        {
            cost += Math.Round(kind.RepairCost * missing * rate * repairConfig.PriceMultiplier);
            var (light, heavy) = (0d, 0d);
            if (shop.Quality != 0 && repairConfig.ApplyRandomizeDurabilityLoss)
            {
                (light, heavy) = kind.ArmorMaterial is { } material && globals.Configuration.ArmorMaterials.TryGetValue(material, out var armor)
                    ? (armor.MinRepairDegradation, armor.MaxRepairDegradation) : (kind.MinRepairDegradation ?? 0, kind.MaxRepairDegradation ?? 0);
            }

            var top = item.Upd!.Repairable!.MaxDurability!.Value;
            least += top * (1 - heavy * shop.Quality);
            most += top * (1 - light * shop.Quality);
            whenNew += kind.MaxDurability ?? top;
        }

        return new RepairQuote(trader.Id, cost, Math.Clamp(least / whenNew, 0, 1), Math.Clamp(most / whenNew, 0, 1));
    }

    // ---- Doing ----

    /// <summary>All the deals, or the reason and it is for the caller to put the profile back.</summary>
    /// <param name="listed">Offers put on the flea market, to take away if something goes wrong afterwards.</param>
    public string? Do(StashOrder order, Catalog catalog, List<MongoId> listed)
    {
        var deals = order.Deals ?? [];
        var profile = new MongoId(order.Profile);
        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var children = pmc.Inventory!.Items!.Where(item => item.ParentId is not null).ToLookup(item => item.ParentId!);
        var byId = pmc.Inventory.Items!.ToDictionary(item => item.Id.ToString());
        var open = OpenTraders(pmc).ToDictionary(trader => trader.Id.ToString());
        string NameOf(StashDeal deal) => catalog.NameOf(byId[deal.Id].Template);
        const string moved = "il prezzo è cambiato mentre aspettavi. Guarda le nuove offerte e riprova.";

        // First everything is looked at again: nothing is started that would stop halfway
        if (deals.Count(deal => deal is { Trader: StashDeal.Flea, Repair: false }) > FreeOffers(pmc))
        {
            return "Non hai abbastanza posti liberi sul mercatino.";
        }

        var averages = new Dictionary<MongoId, double>();
        foreach (var deal in deals)
        {
            if (!byId.TryGetValue(deal.Id, out var root))
            {
                return "Un oggetto non è più nello stash.";
            }

            var whole = WithParts(root, children);
            if (deal is { Trader: StashDeal.Flea, Repair: false })
            {
                if (WhyNoFlea(whole, pmc) is { } why)
                {
                    return $"{NameOf(deal)}: {why}.";
                }

                var now = FleaPrice(whole, pmc, deal.Count, averages);
                if (now is null || deal.Price < 1 || deal.Price != Math.Floor(deal.Price) || deal.Price > now.Unit * (1 + 5 * Slack) || FeeOf(root, pmc, deal.Price, deal.Count) > deal.Fee * (1 + Slack) + 1)
                {
                    return $"{NameOf(deal)}: {moved}";
                }
            }
            else if (!open.TryGetValue(deal.Trader, out var trader))
            {
                return $"{NameOf(deal)}: il trader non è disponibile.";
            }
            else if (deal.Repair ? !(RepairPrice(whole, trader, pmc)?.Cost <= deal.Price * (1 + Slack)) : !(TraderPrice(whole, trader, pmc) >= Math.Floor(deal.Price * (1 - Slack))))
            {
                return $"{NameOf(deal)}: {moved}";
            }
        }

        outputs.ResetOutput(profile);
        var output = outputs.GetOutput(profile);
        try
        {
            // Who pays at once comes first: that money can pay for the rest. Prices are all from before, because a sale can raise a trader's level
            var sales = deals.Where(deal => !deal.Repair && deal.Trader != StashDeal.Flea).GroupBy(deal => deal.Trader)
                .Select(sale => (Trader: open[sale.Key], Deals: sale.ToList(), Total: sale.Sum(deal => TraderPrice(WithParts(byId[deal.Id], children), open[sale.Key], pmc) ?? 0))).ToList();
            foreach (var (trader, sold, total) in sales)
            {
                trade.SellItem(pmc, pmc, new ProcessSellTradeRequestData
                {
                    Action = "TradingConfirm",
                    Type = "sell_to_trader",
                    TransactionId = trader.Id,
                    Price = total,
                    Items = [.. sold.Select(deal => new SoldItem { Id = new MongoId(deal.Id), Count = deal.Count, SchemeId = 0 })],
                }, profile, output);
                if (Refusal(output) is { } no)
                {
                    return no;
                }
            }

            foreach (var job in deals.Where(deal => deal.Repair))
            {
                var parts = Worn(WithParts(byId[job.Id], children)).Select(part => new RepairItem { Id = part.Item.Id, Count = part.Missing }).ToList();
                repairs.TraderRepair(profile, new TraderRepairActionDataRequest { TraderId = new MongoId(job.Trader), RepairItems = parts }, pmc);
                if (Refusal(output) is { } no)
                {
                    return $"{NameOf(job)}, riparazione: {no}";
                }
            }

            foreach (var deal in deals.Where(deal => deal is { Trader: StashDeal.Flea, Repair: false }))
            {
                var had = pmc.RagfairInfo!.Offers!.Select(offer => offer.Id).ToHashSet();
                fleaTax.ClearStoredOfferTaxById(new MongoId(deal.Id));
                flea.AddPlayerOffer(pmc, new AddOfferRequestData
                {
                    Action = "RagFairAddOffer",
                    SellInOnePiece = false,
                    Items = [new MongoId(deal.Id)],
                    Requirements = [new Requirement { Template = Money.ROUBLES, Count = deal.Price, OnlyFunctional = false }],
                }, profile);
                var added = pmc.RagfairInfo.Offers!.Where(offer => !had.Contains(offer.Id)).Select(offer => offer.Id).ToList();
                listed.AddRange(added);
                if (Refusal(output) is { } no || added.Count == 0)
                {
                    return $"{NameOf(deal)}, mercatino: {Refusal(output) ?? "l'offerta non è stata accettata."}";
                }
            }

            return null;
        }
        finally
        {
            // It is what the game would be told at its next move, but it loads the whole profile again
            outputs.ResetOutput(profile);
        }
    }

    public void Unlist(IEnumerable<MongoId> listed)
    {
        foreach (var offer in listed)
        {
            fleaOffers.RemoveOfferById(offer);
        }
    }

    private static string? Refusal(ItemEventRouterResponse output) =>
output.Warnings is { Count: > 0 } ? "il server ha rifiutato. Forse non hai abbastanza rubli nello stash." : null;

    /// <summary>The whole character as it is now, to put back if something goes wrong.</summary>
    public Action Remember(string profile)
    {
        var whole = saves.GetProfile(profile);
        var character = whole.CharacterData!;
        var (before, bought) = (cloner.Clone(character.PmcData), cloner.Clone(whole.TraderPurchases));
        return () => (character.PmcData, whole.TraderPurchases) = (before, bought);
    }
}
