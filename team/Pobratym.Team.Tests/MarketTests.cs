using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class MarketTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Salewa = "544fb45d4bdc2dee738b4568", Bandage = "544fb25a4bdc2dfb738b4567", Trader = "54cb57776803fa99248b456e", Dollars = "5696686a4bdc2da3298b456a";
    private static readonly DateTimeOffset Noon = new(new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Local));

    private static MarketOffer Offer(double price, int count, double condition = 1, string currency = MarketShop.Roubles, double rate = 1) => new($"{price}-{count}", null, count, price, currency, price * rate, condition);

    private static MarketItem Sale(double average, params MarketOffer[] offers) => new(average, offers.Length, offers);

    private static Dictionary<string, double> Purse(double roubles, double dollars = 0) => new() { [MarketShop.Roubles] = roubles, [Dollars] = dollars };

    [Fact]
    public void Takes_the_cheapest_offers_within_the_price_and_the_money()
    {
        MarketOffer[] offers = [Offer(100, 2), Offer(50, 5, 0.6), Offer(120, 10), Offer(1, 3, 1, Dollars, 110)];
        var money = Purse(1000, 2);
        var basket = MarketShop.Take(offers, new MarketPurchase("x", 5, 120), money);
        // Two at 100, two for the only two dollars, and one at 120
        Assert.Equal([(100, 2), (110, 2), (120, 1)], basket.Taken.Select(taken => ((int)taken.Offer.Roubles, taken.Count)));
        Assert.Equal((0, 540, 120), (basket.Missing, basket.Roubles, basket.Dearest));
        Assert.Equal((680, 0), (money[MarketShop.Roubles], money[Dollars]));

        Assert.Equal(3, MarketShop.Take(offers, new MarketPurchase("x", 5, 100), Purse(1000)).Missing);
        Assert.Equal(2, MarketShop.Take(offers, new MarketPurchase("x", 3, 1000), Purse(150)).Missing);
        Assert.Equal(50, MarketShop.Take(offers, new MarketPurchase("x", 1, 1000, true), Purse(150)).Roubles);
    }

    // ---- What the rules want ----

    private Stash Stash(int salewas, int bandages = 0, string? pinned = null, bool raid = false)
    {
        object Thing(string id, string item, int x, int y) => new { _id = id, _tpl = item, parentId = "stash", slotId = "hideout", location = new { x, y, r = 0 }, upd = new { PinLockState = id == pinned ? "Locked" : "Free", SpawnedInSession = raid && id == "b0" } };
        return Team.Stash.Parse(JsonSerializer.Serialize(new object[] { new { _id = "stash", _tpl = "566abbc34bdc2d92178b4576" } }
            .Concat(Enumerable.Range(0, salewas).Select(n => Thing($"s{n}", Salewa, n, 0))).Concat(Enumerable.Range(0, bandages).Select(n => Thing($"b{n}", Bandage, n, 5)))), "stash", 0, real.Catalog!);
    }

    private static Market Market(params MarketNeed[] needs) => new("p", Noon, 20, null, 3, new Dictionary<string, string>(),
        new Dictionary<string, MarketItem> { [Salewa] = Sale(20_000, Offer(18_000, 1), Offer(21_000, 5), Offer(30_000, 9)), [Bandage] = Sale(2_000, Offer(1_500, 20)) }, needs, new Dictionary<string, int>());

    private static MarketRule Stock(int count, string item = Salewa) => MarketRule.New(RuleKind.Stock, new Dictionary<string, int> { [item] = count });

    private MarketState State(Stash stash, MarketRule[] rules, double roubles = 1_000_000, Market? market = null, MarketEvent[]? events = null, int most = 99, double daily = 250_000, double leave = 400_000,
        Dictionary<string, IReadOnlyDictionary<string, int>>? kits = null, int slots = 0)
    {
        var quotes = new StashQuotes("p", Noon, [new StashTrader(Trader, "Therapist", MarketShop.Roubles, 1)], slots,
            stash.Things.Keys.ToDictionary(id => id, _ => new StashQuote(1, new Dictionary<string, double> { [Trader] = 1000 }, new FleaQuote(1500, 100, 100), null, [])));
        return new MarketState(new MarketSettings { On = true, Rules = rules, DailyMost = daily, Leave = leave }, market ?? Market(), stash, quotes, kits ?? [], events ?? [], roubles, Noon, most);
    }

    private IReadOnlyList<MarketStep> Plan(MarketState state) => MarketPlanner.Plan(state, real.Catalog!);

    [NeedsItemsFact]
    public void Keeps_the_stock_without_paying_too_much()
    {
        // Ten percent above the average is 22.000: the offers at 30.000 are left
        var step = Assert.Single(Plan(State(Stash(1), [Stock(3)])));
        Assert.Equal((2, 39_000, 21_000), (step.Count, step.Roubles, step.Purchase!.Most));
        Assert.Equal(6, Assert.Single(Plan(State(Stash(1), [Stock(50)]))).Count);
        Assert.Empty(Plan(State(Stash(3), [Stock(3)])));
        Assert.Equal(1, Assert.Single(Plan(State(Stash(1), [Stock(3) with { Most = 18_000 }]))).Count);
        // Two rules about the same thing don't buy it twice
        Assert.Equal(2, Plan(State(Stash(1), [Stock(3), Stock(3)])).Sum(each => each.Count));
    }

    [NeedsItemsFact]
    public void Never_spends_more_than_the_limits()
    {
        Assert.Equal(1, Assert.Single(Plan(State(Stash(0), [Stock(5)], roubles: 420_000))).Count);
        Assert.Empty(Plan(State(Stash(0), [Stock(5)], roubles: 400_000)));
        Assert.Equal(2, Assert.Single(Plan(State(Stash(0), [Stock(5)], daily: 40_000))).Count);
        MarketEvent Spent(DateTimeOffset at, bool trial) => new(at, "other", RuleKind.Stock, MarketAct.Bought, trial, Bandage, 1, 40_000, "");
        Assert.Empty(Plan(State(Stash(0), [Stock(5)], daily: 40_000, events: [Spent(Noon.AddHours(-1), false)])));
        // Yesterday's, and what was only a trial, don't count
        Assert.Single(Plan(State(Stash(0), [Stock(5)], daily: 40_000, events: [Spent(Noon.AddDays(-1), false), Spent(Noon, true)])));
    }

    [NeedsItemsFact]
    public void Bargains_wait_for_the_price_and_stop_for_the_day()
    {
        var rule = MarketRule.New(RuleKind.Bargain, new Dictionary<string, int> { [Salewa] = 1 }) with { Most = 19_000 };
        Assert.Equal(1, Assert.Single(Plan(State(Stash(5), [rule]))).Count);
        Assert.Empty(Plan(State(Stash(5), [rule with { Most = 17_000 }])));
        Assert.Empty(Plan(State(Stash(5), [rule], events: [new(Noon.AddHours(-2), rule.Id, rule.Kind, MarketAct.Bought, false, Salewa, 1, 18_000, "")])));
    }

    [NeedsItemsFact]
    public void Buys_what_is_needed_but_not_what_must_be_found()
    {
        var market = Market(new MarketNeed(Salewa, 2, "Missione: A", true, false), new MarketNeed(Salewa, 1, "Nascondiglio: B", false, false), new MarketNeed(Bandage, 5, "Missione: C", true, true));
        var rule = MarketRule.New(RuleKind.Needs);
        Assert.Equal((Salewa, 2), Plan(State(Stash(1), [rule], market: market)).Select(step => (step.Item, step.Count)).Single());
        Assert.Empty(Plan(State(Stash(1), [rule with { Quests = false }], market: market)));
    }

    [NeedsItemsFact]
    public void Sells_only_what_is_beyond_and_free()
    {
        var rule = MarketRule.New(RuleKind.Duplicates) with { Category = StashKind.Medicine, Keep = 2 };
        var step = Assert.Single(Plan(State(Stash(1, 5, "b1", raid: true), [rule])));
        Assert.Equal((Bandage, 3), (step.Item, step.Count));
        // Not the protected one, and the one found in raid is kept
        Assert.Equal(["b2", "b3", "b4"], step.Sales!.Select(pick => pick.Thing.Id).Order());
        // What a quest wants is kept too
        Assert.Equal(1, Assert.Single(Plan(State(Stash(1, 5), [rule], market: Market(new MarketNeed(Bandage, 4, "", true, true))))).Count);
        // The one place on the flea market, told apart from what the trader pays now
        Assert.Equal([(2, 2000), (1, 1400)], Plan(State(Stash(1, 5), [rule], slots: 1)).Select(each => (each.Count, (int)each.Roubles)));
        Assert.Equal(3, Assert.Single(Plan(State(Stash(1, 5), [rule with { UseFlea = false }], slots: 1))).Count);
    }

    [NeedsItemsFact]
    public void What_a_rule_buys_no_rule_sells()
    {
        var sell = MarketRule.New(RuleKind.Duplicates) with { Category = StashKind.Medicine, Keep = 0 };
        Assert.Empty(Plan(State(Stash(0, 5), [Stock(3, Bandage), sell])));
        Assert.Empty(Plan(State(Stash(0, 5), [sell], events: [new(Noon.AddDays(-3), "gone", RuleKind.Stock, MarketAct.Bought, false, Bandage, 1, 1, "")])));
        Assert.NotEmpty(Plan(State(Stash(0, 5), [sell])));
    }

    [NeedsItemsFact]
    public void Buys_again_the_missing_equipment_within_its_own_limit()
    {
        var rule = MarketRule.New(RuleKind.Refit) with { Gear = "g", Total = 20_000 };
        var kits = new Dictionary<string, IReadOnlyDictionary<string, int>> { ["g"] = new Dictionary<string, int> { [Salewa] = 2 } };
        Assert.Equal(1, Assert.Single(Plan(State(Stash(0), [rule], kits: kits))).Count);
        Assert.Empty(Plan(State(Stash(0), [rule], kits: kits, market: Market() with { Owned = new Dictionary<string, int> { [Salewa] = 2 } })));
        Assert.Empty(Plan(State(Stash(0), [rule])));
    }

    [NeedsItemsFact]
    public void Waits_an_hour_after_a_failure()
    {
        var rule = Stock(3);
        MarketEvent Failed(double minutes) => new(Noon.AddMinutes(-minutes), rule.Id, rule.Kind, MarketAct.Failed, false, Salewa, 1, 0, "");
        Assert.Empty(Plan(State(Stash(0), [rule], events: [Failed(10)])));
        Assert.NotEmpty(Plan(State(Stash(0), [rule], events: [Failed(70)])));
    }

    [Fact]
    public void The_level_says_how_many_rules_work()
    {
        var settings = new MarketSettings { Rules = [Stock(1) with { On = false }, MarketRule.New(RuleKind.Refit), Stock(1), Stock(2), Stock(3)] };
        Assert.Equal([1, 2], MarketPlanner.Working(settings, 2).Select(rule => rule.Items[Salewa]));
        Assert.Equal(3, MarketPlanner.Working(settings, 0).Count);
        Assert.True(MarketPlanner.OnlyTells(settings, 0));
        Assert.False(MarketPlanner.OnlyTells(settings, 3));
        Assert.Equal([99, 6, 3, 0], new[] { Level.Easy, Level.Normal, Level.Hard, Level.Realistic }.Select(level => Rules.Of(level).Automations));
    }

    [Fact]
    public void Settings_survive_and_broken_ones_stop_everything()
    {
        var folder = Directory.CreateTempSubdirectory("pobratym").FullName;
        try
        {
            var file = new MarketSettingsFile(folder);
            Assert.False(file.Load()!.On);
            file.Save(new MarketSettings { On = true, Rules = [Stock(3)] });
            Assert.Equal(3, Assert.Single(file.Load()!.Rules).Items[Salewa]);
            File.WriteAllText(file.Path, """{ "on": true, "leave": -5, "rules": [ { "id": "a", "kind": "Stock", "items": { "bad": 1 } } ] }""");
            Assert.True(file.Load() is { Leave: 0, Rules: [{ IsComplete: false, Over: 10 }] });
            File.WriteAllText(file.Path, "{");
            Assert.Null(file.Load());
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
