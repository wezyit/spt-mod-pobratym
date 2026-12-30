using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pobratym.Team;

public enum RuleKind
{
    /// <summary>Always keep so many of some things in the stash.</summary>
    Stock,
    /// <summary>Buy something when it costs little.</summary>
    Bargain,
    /// <summary>Buy what quests and hideout ask for.</summary>
    Needs,
    /// <summary>Sell what is beyond the first few of each thing.</summary>
    Duplicates,
    /// <summary>Buy again what is missing of an equipment profile.</summary>
    Refit,
}

/// <summary>One automatic rule. Each kind uses only some of the fields.</summary>
/// <param name="Items">Stock: how many of each to keep. Bargain: what to buy, with how many at most in a day. Duplicates: how many of each to keep, when it is only about some.</param>
public sealed record MarketRule(string Id, RuleKind Kind, IReadOnlyDictionary<string, int> Items)
{
    public bool On { get; init; } = true;
    /// <summary>Roubles for one piece. Null: see <see cref="Over"/>.</summary>
    public double? Most { get; init; }
    /// <summary>How much above the average price, in percent, it may pay.</summary>
    public int Over { get; init; } = 10;
    /// <summary>Duplicates: how many of each to keep.</summary>
    public int Keep { get; init; } = 5;
    /// <summary>Duplicates: only this kind of things. Null when <see cref="Items"/> says which.</summary>
    public StashKind? Category { get; init; }
    /// <summary>Duplicates: list on the flea market where it gives more. Otherwise only to traders.</summary>
    public bool UseFlea { get; init; } = true;
    public bool Quests { get; init; } = true;
    public bool Hideout { get; init; } = true;
    /// <summary>Refit: the <see cref="GearProfile.Id"/>.</summary>
    public string? Gear { get; init; }
    /// <summary>Refit: roubles in a day.</summary>
    public double Total { get; init; } = 200_000;

    public static MarketRule New(RuleKind kind, IReadOnlyDictionary<string, int>? items = null) => new(GameId.New(), kind, items ?? new Dictionary<string, int>());

    /// <summary>Whether there is enough in it to do something.</summary>
    [JsonIgnore]
    public bool IsComplete => Kind switch
    {
        RuleKind.Stock => Items.Count > 0,
        RuleKind.Bargain => Items.Count > 0 && Most > 0,
        RuleKind.Needs => Quests || Hideout,
        RuleKind.Duplicates => Category is not null || Items.Count > 0,
        _ => Gear is not null,
    };

    internal MarketRule Mended() => this with
    {
        Items = (Items ?? new Dictionary<string, int>()).Where(item => GameId.IsValid(item.Key)).ToDictionary(item => item.Key, item => Math.Clamp(item.Value, 0, 100_000)),
        Most = Most is > 0 ? Most : null, Over = Math.Clamp(Over, -90, 300), Keep = Math.Clamp(Keep, 0, 100_000), Total = Math.Max(0, Total),
    };
}

/// <summary>What the player has chosen on the flea market's page.</summary>
public sealed record MarketSettings
{
    /// <summary>The automatic rules work. Off until the player says so.</summary>
    public bool On { get; init; }
    /// <summary>They only write what they would do.</summary>
    public bool Trial { get; init; }
    /// <summary>The character they work for.</summary>
    public string? Profile { get; init; }
    /// <summary>Roubles that all the rules together can spend in a day.</summary>
    public double DailyMost { get; init; } = 250_000;
    /// <summary>Roubles that the rules never touch.</summary>
    public double Leave { get; init; } = 400_000;
    public IReadOnlyList<MarketRule> Rules { get; init; } = [];
    /// <summary>Things the player keeps an eye on.</summary>
    public IReadOnlyList<string> Followed { get; init; } = [];
    /// <summary>The flea market follows the prices of the real game, read from tarkov.dev. Off until the player says so, because it goes on the internet.</summary>
    public bool RealPrices { get; init; }
    /// <summary>Raised by the panel to have the rules looked at now.</summary>
    public int Asked { get; init; }

    internal MarketSettings Mended() => this with
    {
        DailyMost = Math.Max(0, DailyMost), Leave = Math.Max(0, Leave), Followed = Followed ?? [],
        Rules = [.. (Rules ?? []).Where(rule => rule is not null && Enum.IsDefined(rule.Kind)).Select(rule => rule.Mended())],
    };
}

/// <summary>mercato.json in the mod's folder: the panel writes it, the server reads it.</summary>
public sealed class MarketSettingsFile(string modFolder)
{
    public const string Name = "mercato.json";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, Converters = { new JsonStringEnumConverter() },
    };

    public string Path { get; } = System.IO.Path.Combine(modFolder, Name);

    /// <summary>Null when it is broken: then no rule works, rather than one the player didn't write.</summary>
    public MarketSettings? Load()
    {
        try
        {
            return File.Exists(Path) ? JsonSerializer.Deserialize<MarketSettings>(File.ReadAllText(Path), Json)?.Mended() : new MarketSettings();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    public void Save(MarketSettings settings)
    {
        File.WriteAllText(Path + ".tmp", JsonSerializer.Serialize(settings, Json));
        File.Move(Path + ".tmp", Path, true);
    }
}

public enum MarketAct { Bought, Sold, Listed, Failed }

/// <param name="Rule">The <see cref="MarketRule.Id"/>.</param>
/// <param name="Trial">It was not done: it would have been.</param>
/// <param name="Roubles">Paid or received. Listed on the flea market: what will be received.</param>
/// <param name="Why">In Italian, for the player.</param>
public sealed record MarketEvent(DateTimeOffset At, string Rule, RuleKind Kind, MarketAct Act, bool Trial, string Item, int Count, double Roubles, string Why);

/// <param name="Next">When the rules are looked at again.</param>
/// <param name="Note">Why they can't work now, if so.</param>
public sealed record MarketDiary(IReadOnlyList<MarketEvent> Events, DateTimeOffset? Next = null, string? Note = null);

/// <summary>mercato-storia.json in the mod's folder: only the server writes it.</summary>
public sealed class MarketDiaryFile(string modFolder)
{
    public const string Name = "mercato-storia.json";
    private const int Kept = 500;
    private readonly string _path = Path.Combine(modFolder, Name);

    public MarketDiary Load()
    {
        try
        {
            return File.Exists(_path) && JsonSerializer.Deserialize<MarketDiary>(File.ReadAllText(_path), MarketSettingsFile.Json) is { Events: not null } diary ? diary : new MarketDiary([]);
        }
        catch (JsonException)
        {
            return new MarketDiary([]);
        }
    }

    public void Save(MarketDiary diary)
    {
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(diary with { Events = [.. diary.Events.TakeLast(Kept)] }, MarketSettingsFile.Json));
        File.Move(_path + ".tmp", _path, true);
    }

    public DateTime WrittenAt => File.GetLastWriteTimeUtc(_path);
}

/// <summary>One thing for a rule to do: either a purchase, or sales of the same kind of thing.</summary>
public sealed record MarketStep(MarketRule Rule, string Item, int Count, double Roubles, string Why, MarketPurchase? Purchase = null, IReadOnlyList<SalePick>? Sales = null);

/// <param name="Kits">What each equipment profile is made of, by <see cref="GearProfile.Id"/>.</param>
/// <param name="Roubles">What the player can spend, without what the rules must leave.</param>
/// <param name="MostRules">How many rules the level of difficulty lets work: see <see cref="Rules.Automations"/>.</param>
public sealed record MarketState(MarketSettings Settings, Market Market, Stash Stash, StashQuotes? Quotes, IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Kits,
    IReadOnlyList<MarketEvent> Events, double Roubles, DateTimeOffset Now, int MostRules);

/// <summary>What the automatic rules would do now. It only decides: whoever does it checks prices and money again.</summary>
public static class MarketPlanner
{
    private static readonly TimeSpan Retry = TimeSpan.FromHours(1);

    /// <summary>With no rule allowed they all are looked at, but only to tell the player.</summary>
    public static bool OnlyTells(MarketSettings settings, int mostRules) => settings.Trial || mostRules <= 0;

    /// <summary>The rules that work: the first ones, when there are more than the level lets.</summary>
    public static IReadOnlyList<MarketRule> Working(MarketSettings settings, int mostRules) =>
        [.. settings.Rules.Where(rule => rule.On && rule.IsComplete).Take(mostRules <= 0 ? int.MaxValue : mostRules)];

    public static double SpentToday(IEnumerable<MarketEvent> events, DateTimeOffset now, string? rule = null) => Today(events, now, rule).Sum(done => done.Roubles);

    private static IEnumerable<MarketEvent> Today(IEnumerable<MarketEvent> events, DateTimeOffset now, string? rule) =>
        events.Where(done => done is { Act: MarketAct.Bought, Trial: false } && done.At.LocalDateTime.Date == now.LocalDateTime.Date && (rule is null || done.Rule == rule));

    /// <summary>What a set of equipment is made of. What is mounted on a weapon or an armour comes with it.</summary>
    public static IReadOnlyDictionary<string, int> KitOf(Loadout loadout, IReadOnlyList<WeaponBuild> builds, Catalog catalog) =>
        KitBuilder.Unpack(KitBuilder.Build(loadout, catalog, builds: builds, loose: true)).Where(item => item.Parent is null || item.Place is not null || item.Slot == "cartridges")
            .GroupBy(item => item.Template).ToDictionary(group => group.Key, group => group.Sum(item => item.Count));

    public static IReadOnlyList<MarketStep> Plan(MarketState state, Catalog catalog)
    {
        var (settings, market, stash) = (state.Settings, state.Market, state.Stash);
        var steps = new List<MarketStep>();
        var rules = Working(settings, state.MostRules);
        var budget = Math.Max(0, Math.Min(state.Roubles - settings.Leave, settings.DailyMost - SpentToday(state.Events, state.Now)));
        // Only roubles: a rule doesn't touch dollars and euros
        var money = new Dictionary<string, double> { [MarketShop.Roubles] = budget };
        var inStash = stash.Things.Values.GroupBy(thing => thing.Item).ToDictionary(group => group.Key, group => group.Sum(thing => thing.Count));
        var bought = new Dictionary<string, int>();
        // A thing that has just failed would fail again: a full stash doesn't empty itself in ten minutes
        var failed = state.Events.Where(done => done.Act == MarketAct.Failed && !done.Trial && state.Now - done.At < Retry).Select(done => (done.Rule, done.Item)).ToHashSet();
        int InStash(string item) => inStash.GetValueOrDefault(item) + bought.GetValueOrDefault(item);

        foreach (var rule in rules)
        {
            switch (rule.Kind)
            {
                case RuleKind.Stock:
                    foreach (var (item, keep) in rule.Items)
                    {
                        var have = InStash(item);
                        Buy(rule, item, keep - have, Cap(rule, item), $"Scorta: ne avevi {have} su {keep}");
                    }

                    break;
                case RuleKind.Bargain:
                    foreach (var (item, most) in rule.Items)
                    {
                        var done = Today(state.Events, state.Now, rule.Id).Where(done => done.Item == item).Sum(done => done.Count);
                        Buy(rule, item, Math.Max(1, most) - done, rule.Most!.Value, $"Affare: costa meno di {Text(rule.Most.Value)}");
                    }

                    break;
                case RuleKind.Needs:
                    foreach (var need in Needed(market, rule).Where(need => !need.FoundInRaid).GroupBy(need => need.Item))
                    {
                        Buy(rule, need.Key, need.Sum(each => each.Count) - InStash(need.Key), rule.Most ?? double.MaxValue, string.Join(", ", need.Select(each => each.For).Distinct().Take(2)));
                    }

                    break;
                case RuleKind.Refit when state.Kits.GetValueOrDefault(rule.Gear!) is { } kit:
                    var left = rule.Total - SpentToday(state.Events, state.Now, rule.Id);
                    foreach (var (item, count) in kit)
                    {
                        left -= Buy(rule, item, count - market.Owned.GetValueOrDefault(item) - bought.GetValueOrDefault(item), Cap(rule, item), "Manca al tuo equipaggiamento", left);
                    }

                    break;
            }
        }

        // What a rule buys, now or before, no rule sells: they would go round in circles, losing money each time
        var kept = rules.Where(rule => rule.Kind is RuleKind.Stock or RuleKind.Bargain).SelectMany(rule => rule.Items.Keys)
            .Concat(rules.Where(rule => rule.Kind == RuleKind.Refit).SelectMany(rule => state.Kits.GetValueOrDefault(rule.Gear!)?.Keys ?? []))
            .Concat(state.Events.Where(done => done is { Act: MarketAct.Bought, Trial: false }).Select(done => done.Item)).Concat(bought.Keys).ToHashSet();
        var needed = market.Needs.GroupBy(need => need.Item).ToDictionary(group => group.Key, group => group.Sum(need => need.Count));
        var slots = state.Quotes?.FleaSlots ?? 0;
        var sold = new HashSet<string>();
        foreach (var rule in rules.Where(rule => rule.Kind == RuleKind.Duplicates))
        {
            Sell(rule);
        }

        return steps;

        // Null when nobody sells it on the flea market, and there is nothing to compare with
        double Cap(MarketRule rule, string item) => rule.Most ?? (market.Items.GetValueOrDefault(item)?.Average ?? 0) * (1 + rule.Over / 100d);

        double Buy(MarketRule rule, string item, int count, double most, string why, double atMost = double.MaxValue)
        {
            if (count <= 0 || most <= 0 || atMost <= 0 || failed.Contains((rule.Id, item)) || market.Items.GetValueOrDefault(item) is not { } sale)
            {
                return 0;
            }

            var purse = new Dictionary<string, double> { [MarketShop.Roubles] = Math.Min(money[MarketShop.Roubles], atMost) };
            var basket = MarketShop.Take(sale.Best, new MarketPurchase(item, count, most), purse);
            if (basket.Count == 0)
            {
                return 0;
            }

            money[MarketShop.Roubles] -= basket.Roubles;
            bought[item] = bought.GetValueOrDefault(item) + basket.Count;
            steps.Add(new MarketStep(rule, item, basket.Count, basket.Roubles, why, new MarketPurchase(item, basket.Count, basket.Dearest)));
            return basket.Roubles;
        }

        void Sell(MarketRule rule)
        {
            if (state.Quotes is not { } quotes)
            {
                return;
            }

            var things = stash.Things.Values.Where(thing => (rule.Category is { } kind ? StashTidy.KindOf(thing.Item, catalog) == kind : rule.Items.ContainsKey(thing.Item))
                && StashTidy.KindOf(thing.Item, catalog) != StashKind.Money && !kept.Contains(thing.Item) && !failed.Contains((rule.Id, thing.Item)));
            foreach (var group in things.GroupBy(thing => thing.Item))
            {
                var have = inStash[group.Key];
                var keep = Math.Max(rule.Category is null ? rule.Items[group.Key] : rule.Keep, needed.GetValueOrDefault(group.Key));
                var over = have - keep;
                var chosen = new List<string>();
                // The most used go first, and what was found in raid last: quests may want it
                foreach (var thing in group.Where(thing => !sold.Contains(thing.Id) && StashSale.KeptBecause(stash, thing.Id) is null)
                    .OrderBy(thing => stash.FactsOf(thing.Id).FoundInRaid).ThenBy(thing => stash.FactsOf(thing.Id).Condition ?? 1).ThenBy(thing => thing.Id, StringComparer.Ordinal))
                {
                    if (thing.Count <= over)
                    {
                        chosen.Add(thing.Id);
                        over -= thing.Count;
                    }
                }

                var picks = StashSale.Plan(stash, quotes with { FleaSlots = slots }, chosen, rule.UseFlea).Picks;
                if (picks.Count == 0)
                {
                    continue;
                }

                slots -= picks.Count(pick => pick.Deal.Trader == StashDeal.Flea);
                sold.UnionWith(picks.Select(pick => pick.Thing.Id));
                // Apart, because a trader pays now and the flea market when somebody buys
                foreach (var way in picks.GroupBy(pick => pick.Deal.Trader == StashDeal.Flea).OrderBy(way => way.Key))
                {
                    steps.Add(new MarketStep(rule, group.Key, way.Sum(pick => pick.Thing.Count), way.Sum(pick => pick.Roubles), $"Doppioni: ne avevi {have}, ne tieni {keep}", Sales: [.. way]));
                }
            }
        }
    }

    public static IEnumerable<MarketNeed> Needed(Market market, MarketRule rule) => market.Needs.Where(need => need.Quest ? rule.Quests : rule.Hideout);

    private static string Text(double roubles) => $"{Math.Round(roubles).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("it-IT"))} ₽";
}
