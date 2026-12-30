using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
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
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Models.Eft.Trade;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Enums.Hideout;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Services.Ragfair;
using SPTarkov.Server.Core.Utils;

namespace Pobratym;

/// <summary>
/// What this player can buy now, and buying it: the offers, the levels, the limits and the payment are the server's own.
/// Every page that needs the cost of something at the game's prices asks <see cref="OffersOf"/>, so that they all say the same.
/// </summary>
[Injectable]
public sealed class Storefront(SaveServer saves, StashMarket market, TraderAssortHelper assorts, TraderHelper traderHelper, HandbookHelper handbook, ItemHelper items, GlobalTable globals, TemplateTable templates,
    HideoutTable hideout, LocaleService locales, RagfairController flea, RagfairOfferService fleaOffers, RagfairLevelService fleaLevels, TradeController trading, EventOutputHolder outputs, TimeUtil time,
    ISptLogger<Storefront> logger)
{
    /// <summary>How many offers of each thing are told to the panel.</summary>
    private const int Shown = 12;

    // ---- What there is ----

    /// <summary>All that this player can buy now with money, by item, the cheapest first.</summary>
    /// <param name="only">Null for everything on sale.</param>
    public Dictionary<string, List<MarketOffer>> OffersOf(string profile, IReadOnlySet<MongoId>? only = null)
    {
        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var found = new Dictionary<string, List<MarketOffer>>();
        void Add(MongoId item, MarketOffer offer)
        {
            if (offer is { Price: > 0, Count: > 0 })
            {
                var key = item.ToString();
                (found.GetValueOrDefault(key) ?? (found[key] = [])).Add(offer);
            }
        }

        // Fence sells by chance, and used things
        foreach (var trader in market.OpenTraders(pmc).Where(trader => trader.Id != Traders.FENCE))
        {
            var assort = assorts.GetAssort(profile, trader.Id);
            foreach (var item in assort.Items.Where(item => item.ParentId == "hideout" && only?.Contains(item.Template) != false))
            {
                if (assort.BarterScheme.GetValueOrDefault(item.Id)?.FirstOrDefault() is not [{ Count: > 0 and var price } cost] || !Money.GetMoneyTpls().Contains(cost.Template))
                {
                    continue;
                }

                // The stock is a number even when the trader never runs out
                double left = item.Upd?.StackObjectsCount ?? 1;
                if (item.Upd?.BuyRestrictionMax is > 0 and var most)
                {
                    left = Math.Min(left, traderHelper.GetAccountTypeAdjustedTraderPurchaseLimit((double)most, pmc.Info?.GameVersion ?? "") - (item.Upd.BuyRestrictionCurrent ?? 0));
                }

                Add(item.Template, new MarketOffer(item.Id, trader.Id, (int)Math.Clamp(left, 0, 1_000_000), price, cost.Template, handbook.InRoubles(price, cost.Template), Limited: item.Upd?.BuyRestrictionMax is > 0));
            }
        }

        if (WhyClosed(pmc) is null)
        {
            var now = time.GetTimeStamp();
            var offers = only is null ? fleaOffers.GetOffers() : only.SelectMany(item => fleaOffers.GetOffersOfType(item) ?? []);
            foreach (var offer in offers.ToList())
            {
                // Packs sold only whole are left to the game
                if (offer.IsTraderOffer() || offer.SellInOnePiece == true || offer.Locked == true || offer.EndTime <= now || offer.User.Id == profile || offer.Items is not { Count: > 0 } things
                    || offer.Requirements?.ToList() is not [{ Count: > 0 and var price } cost] || !Money.GetMoneyTpls().Contains(cost.TemplateId)
                    || fleaLevels.IsLocked(things, pmc.Info?.Level ?? 0, out _))
                {
                    continue;
                }

                Add(things[0].Template, new MarketOffer(offer.Id, null, offer.Quantity, price, cost.TemplateId, handbook.InRoubles(price, cost.TemplateId), Math.Round(items.GetItemQualityModifier(things[0]), 2)));
            }
        }

        foreach (var list in found.Values)
        {
            list.Sort((one, other) => one.Roubles.CompareTo(other.Roubles));
        }

        return found;
    }

    /// <summary>Why the flea market is closed to this player, or null.</summary>
    private string? WhyClosed(PmcData pmc) =>
        !globals.Configuration.RagFair.Enabled ? "Il mercatino è chiuso."
        : pmc.PlayerIsFleaBanned(time.GetTimeStamp()) ? "Il mercatino ti ha sospeso."
        : (pmc.Info?.Level ?? 0) < globals.Configuration.RagFair.MinUserLevel ? $"Il mercatino si apre al livello {globals.Configuration.RagFair.MinUserLevel}. Intanto puoi comprare dai trader."
        : null;

    public Market Look(string profile, RealPrices real)
    {
        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var level = pmc.Info?.Level ?? 0;
        var closed = WhyClosed(pmc);
        var offers = OffersOf(profile);
        var things = new Dictionary<string, MarketItem>();
        foreach (var (item, properties) in templates.Items.Where(item => item.Value.Type == "Item").Select(item => (item.Key, item.Value.Properties)))
        {
            if (Money.GetMoneyTpls().Contains(item))
            {
                continue;
            }

            var all = offers.GetValueOrDefault(item.ToString()) ?? [];
            var onFlea = properties?.CanSellOnRagfair == true;
            if (all.Count == 0 && !onFlea)
            {
                continue;
            }

            var locked = !onFlea ? "Sul mercatino non si vende." : closed is null && fleaLevels.IsTemplateLocked(item, level, out var needs) ? needs < 0 ? "Sul mercatino non si vende." : $"Sul mercatino dal livello {needs}." : null;
            var average = onFlea && fleaOffers.GetOffersOfType(item)?.Any() == true ? flea.GetItemMinAvgMaxFleaPriceValues(new GetMarketPriceRequestData { TemplateId = item }).Avg ?? 0 : 0;
            things[item.ToString()] = new MarketItem(average, all.Count, Best(all), locked);
        }

        var names = locales.GetLocaleDb("it");
        return new Market(profile, DateTimeOffset.Now, level, closed, market.FreeOffers(pmc),
            market.OpenTraders(pmc).ToDictionary(trader => trader.Id.ToString(), trader => names.GetValueOrDefault($"{trader.Id} Nickname") ?? trader.Nickname ?? trader.Id),
            things, NeedsOf(pmc, names), OwnedBy(pmc), real.Since, real.Problem);
    }

    /// <summary>The first ones, with enough new things among them: used ones are cheap, and could fill all the places.</summary>
    private static List<MarketOffer> Best(List<MarketOffer> all) =>
        [.. all.Where(offer => offer.Condition >= MarketShop.AsNew).Take(Shown).Concat(all.Where(offer => offer.Condition < MarketShop.AsNew).Take(4)).OrderBy(offer => offer.Roubles)];

    private static Dictionary<string, int> OwnedBy(PmcData pmc) =>
        pmc.Inventory!.Items!.Where(item => item.SlotId is { } slot && !slot.StartsWith("mod_", StringComparison.Ordinal))
            .GroupBy(item => item.Template.ToString()).ToDictionary(group => group.Key, group => (int)group.Sum(item => item.Upd?.StackObjectsCount ?? 1));

    // ---- What the player needs ----

    private List<MarketNeed> NeedsOf(PmcData pmc, IReadOnlyDictionary<string, string> names)
    {
        var needs = new List<MarketNeed>();
        string Name(string key, string otherwise) => names.GetValueOrDefault(key) is { Length: > 0 } name ? name : otherwise;
        foreach (var accepted in (pmc.Quests ?? []).Where(quest => quest.Status == QuestStatusEnum.Started))
        {
            if (templates.Quests.GetValueOrDefault(accepted.QId) is not { } quest)
            {
                continue;
            }

            foreach (var condition in quest.Conditions.AvailableForFinish.Where(condition => condition.ConditionType is "HandoverItem" or "LeaveItemAtLocation" && accepted.CompletedConditions?.Contains(condition.Id) != true))
            {
                // Any one of many things would do: which one is for the player to choose
                var wanted = condition.Target is { IsList: true, List: { } list } ? list : condition.Target?.Item is { } single ? [single] : [];
                var left = (int)(condition.Value ?? 0) - (pmc.TaskConditionCounters?.GetValueOrDefault(condition.Id)?.Value ?? 0);
                if (wanted is not [var item] || left <= 0 || Money.GetMoneyTpls().Contains(new MongoId(item)) || items.GetItem(item).Value?.Properties?.QuestItem == true)
                {
                    continue;
                }

                needs.Add(new MarketNeed(item, left, $"Missione: {Name($"{accepted.QId} name", "da consegnare")}", true, condition.OnlyFoundInRaid == true));
            }
        }

        foreach (var area in hideout.Areas.Where(area => area is { IsEnabled: true, Stages: not null }))
        {
            if (pmc.Hideout?.Areas?.FirstOrDefault(mine => mine.Type == area.Type) is not { Constructing: not true } mine || area.Stages!.GetValueOrDefault(((mine.Level ?? 0) + 1).ToString()) is not { } next)
            {
                continue;
            }

            var where = $"Nascondiglio: {Name($"hideout_area_{(int)area.Type}_name", area.Type.ToString())}, livello {(mine.Level ?? 0) + 1}";
            foreach (var need in next.Requirements.Where(need => need is { Type: "Item", Count: > 0 } && !Money.GetMoneyTpls().Contains(need.TemplateId)))
            {
                needs.Add(new MarketNeed(need.TemplateId, need.Count!.Value, where, false, need.IsSpawnedInSession == true));
            }
        }

        return needs;
    }

    // ---- Buying ----

    /// <summary>All of it, or the reason, and it is for the caller to put the profile back: see <see cref="StashMarket.Remember"/>.</summary>
    /// <param name="bought">What was paid for each thing, in roubles.</param>
    public string? Buy(string profile, IReadOnlyList<MarketPurchase> purchases, Catalog catalog, List<(string Item, int Count, double Roubles)> bought)
    {
        var session = new MongoId(profile);
        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var offers = OffersOf(profile, purchases.Select(wanted => new MongoId(wanted.Item)).ToHashSet());
        var money = Money.GetMoneyTpls().ToDictionary(currency => currency.ToString(), currency => (double)Purse.Of(pmc, currency));
        var baskets = new List<(MarketPurchase Wanted, MarketBasket Basket)>();
        foreach (var wanted in purchases)
        {
            var purse = new Dictionary<string, double>(money);
            var basket = MarketShop.Take(offers.GetValueOrDefault(wanted.Item) ?? [], wanted, money);
            if (wanted.Count < 1 || basket.Missing > 0)
            {
                var rich = MarketShop.Take(offers.GetValueOrDefault(wanted.Item) ?? [], wanted, purse.Keys.ToDictionary(currency => currency, _ => double.MaxValue / 2));
                return rich.Missing > 0 ? $"{catalog.NameOf(wanted.Item)}: a quel prezzo non ce ne sono più abbastanza. Guarda le nuove offerte e riprova." : $"{catalog.NameOf(wanted.Item)}: non hai abbastanza soldi nello stash.";
            }

            baskets.Add((wanted, basket));
        }

        outputs.ResetOutput(session);
        var output = outputs.GetOutput(session);
        try
        {
            foreach (var (wanted, basket) in baskets)
            {
                foreach (var (offer, count) in basket.Taken)
                {
                    var payment = new List<IdWithCount> { new() { Id = new MongoId(offer.Currency), Count = Math.Ceiling(offer.Price * count) } };
                    try
                    {
                        if (offer.Trader is { } trader)
                        {
                            trading.ConfirmTrading(pmc, new ProcessBuyTradeRequestData
                            {
                                Action = "TradingConfirm", Type = "buy_from_trader", TransactionId = trader, ItemId = new MongoId(offer.Id), Count = count, SchemeId = 0, SchemeItems = payment,
                            }, session);
                        }
                        else
                        {
                            trading.ConfirmRagfairTrading(pmc, new ProcessRagfairTradeRequestData { Action = "RagFairBuyOffer", Offers = [new OfferRequest { Id = offer.Id, Count = count, Items = payment }] }, session);
                        }
                    }
                    catch (Exception e)
                    {
                        // The server answers so when a limit has been reached
                        logger.Warning($"[Pobratym] Acquisto di {wanted.Item}: {e.Message}");
                        return $"{catalog.NameOf(wanted.Item)}: il venditore ha rifiutato.";
                    }

                    if (output.Warnings is { Count: > 0 } warnings)
                    {
                        logger.Warning($"[Pobratym] Acquisto di {wanted.Item}: {warnings[0].ErrorMessage}");
                        return warnings[0].Code == BackendErrorCodes.NotEnoughSpace ? $"{catalog.NameOf(wanted.Item)}: nello stash non c'è posto." : $"{catalog.NameOf(wanted.Item)}: il server ha rifiutato l'acquisto. Forse nello stash non c'è posto.";
                    }
                }

                bought.Add((wanted.Item, basket.Count, basket.Roubles));
            }

            return null;
        }
        finally
        {
            // As in StashMarket.Do: the game loads the whole profile again
            outputs.ResetOutput(session);
        }
    }
}
