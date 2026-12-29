using System.Text.Json;

namespace Pobratym.Team;

/// <summary>Something to sell or to have repaired, as the player saw it: the server works the price out again and does nothing when it has got worse.</summary>
/// <param name="Trader">Who buys or repairs it, or <see cref="Flea"/>.</param>
/// <param name="Count">How many are in the pile.</param>
/// <param name="Price">Sold: what the trader gives, in their currency, or what one piece is listed for in roubles. Repaired: what it costs, in roubles.</param>
/// <param name="Fee">What listing it on the flea market costs, in roubles.</param>
public sealed record StashDeal(string Id, string Trader, bool Repair, int Count, double Price, double Fee = 0)
{
    public const string Flea = "flea";
}

/// <param name="Rate">Roubles for one of the currency they pay with.</param>
public sealed record StashTrader(string Id, string Name, string Currency, double Rate);

/// <param name="Unit">Roubles for one piece.</param>
/// <param name="Fee">Roubles, for the whole pile, paid when it is listed.</param>
/// <param name="Chance">From 0 to 100, by the server's own rule.</param>
public sealed record FleaQuote(double Unit, double Fee, int Chance);

/// <param name="Cost">Roubles.</param>
/// <param name="After">The highest durability left after the repair, from 0 to 1 of a new one: it is drawn between the two.</param>
public sealed record RepairQuote(string Trader, double Cost, double AfterLeast, double AfterMost);

/// <param name="Count">The pile the prices are for.</param>
/// <param name="Prices">By trader, in their currency. Only who buys it.</param>
/// <param name="NoFlea">Why it can't be listed.</param>
public sealed record StashQuote(int Count, IReadOnlyDictionary<string, double> Prices, FleaQuote? Flea, string? NoFlea, IReadOnlyList<RepairQuote> Repairs);

/// <param name="FleaSlots">How many more offers the player can have on the flea market now.</param>
public sealed record StashQuotes(string Profile, DateTimeOffset At, IReadOnlyList<StashTrader> Traders, int FleaSlots, IReadOnlyDictionary<string, StashQuote> Things)
{
    public StashTrader? Find(string trader) => Traders.FirstOrDefault(each => each.Id == trader);
}

/// <param name="Amount">In the buyer's currency.</param>
/// <param name="Roubles">What is left to the player, in roubles: with the flea market's fee already taken away.</param>
public sealed record SalePick(StashThing Thing, StashDeal Deal, double Amount, double Roubles, int Chance);

/// <param name="Left">What isn't sold, and why.</param>
public sealed record SalePlan(IReadOnlyList<SalePick> Picks, IReadOnlyList<(StashThing Thing, string Why)> Left)
{
    public double Roubles => Picks.Sum(pick => pick.Roubles);
    public double Fees => Picks.Sum(pick => pick.Deal.Fee);
}

public static class StashSale
{
    /// <summary>Less than this, and the flea market is offered but never chosen by itself.</summary>
    private const int SureEnough = 90;

    /// <summary>Everyone who would take it, the best first.</summary>
    public static IReadOnlyList<SalePick> OffersFor(StashThing thing, StashQuotes quotes)
    {
        if (!quotes.Things.TryGetValue(thing.Id, out var quote))
        {
            return [];
        }

        // Piles may have been joined since the server was asked
        var share = (double)thing.Count / quote.Count;
        var offers = new List<SalePick>();
        foreach (var (id, price) in quote.Prices)
        {
            if (quotes.Find(id) is { } trader && Math.Floor(price * share) is >= 1 and var amount)
            {
                offers.Add(new SalePick(thing, new StashDeal(thing.Id, id, false, thing.Count, amount), amount, amount * trader.Rate, 100));
            }
        }

        if (quote.Flea is { } flea)
        {
            var fee = Math.Ceiling(flea.Fee * share);
            offers.Add(new SalePick(thing, new StashDeal(thing.Id, StashDeal.Flea, false, thing.Count, flea.Unit, fee), flea.Unit * thing.Count, flea.Unit * thing.Count - fee, flea.Chance));
        }

        return [.. offers.OrderByDescending(offer => offer.Roubles)];
    }

    /// <summary>Why something is left out of any sale, or null.</summary>
    public static string? KeptBecause(Stash stash, string id) =>
        stash.KeptBecause(id) ?? (stash.In(id).Any() ? "non è vuoto" : null);

    /// <summary>Each thing to who gives the most for it.</summary>
    /// <param name="useFlea">Its few places go to what gains the most from it.</param>
    /// <param name="only">Sell only to this one.</param>
    public static SalePlan Plan(Stash stash, StashQuotes quotes, IEnumerable<string> ids, bool useFlea, string? only = null)
    {
        var (picks, left) = (new List<SalePick>(), new List<(StashThing, string)>());
        var wishes = new List<(SalePick Flea, SalePick? Other)>();
        foreach (var thing in ids.Distinct().Select(id => stash.Things.GetValueOrDefault(id)).OfType<StashThing>())
        {
            if (KeptBecause(stash, thing.Id) is { } why)
            {
                left.Add((thing, why));
                continue;
            }

            var offers = OffersFor(thing, quotes).Where(offer => only is null || offer.Deal.Trader == only).ToList();
            var trader = offers.FirstOrDefault(offer => offer.Deal.Trader != StashDeal.Flea);
            var flea = offers.FirstOrDefault(offer => offer.Deal.Trader == StashDeal.Flea);
            if (flea is not null && (only is not null || (useFlea && flea.Chance >= SureEnough && flea.Roubles > (trader?.Roubles ?? 0))))
            {
                wishes.Add((flea, trader));
            }
            else if (trader is not null)
            {
                picks.Add(trader);
            }
            else
            {
                left.Add((thing, quotes.Things.ContainsKey(thing.Id) ? "nessuno lo compra" : "non ho ancora un prezzo"));
            }
        }

        foreach (var (wish, index) in wishes.OrderByDescending(wish => wish.Flea.Roubles - (wish.Other?.Roubles ?? 0)).Select((wish, index) => (wish, index)))
        {
            if (index < quotes.FleaSlots)
            {
                picks.Add(wish.Flea);
            }
            else if (wish.Other is not null)
            {
                picks.Add(wish.Other);
            }
            else
            {
                left.Add((wish.Flea.Thing, "non hai più posti sul mercatino"));
            }
        }

        return new SalePlan(picks, left);
    }
}

/// <summary>
/// How the panel asks the server for prices: it writes the profile in stash-prices-asked.txt, and the server answers in stash-prices.json.
/// Only the server knows them: they depend on the player's level, on the traders, on what is on the flea market now, and on other mods.
/// </summary>
public sealed class StashQuotesFile(string modFolder)
{
    public const string AskedName = "stash-prices-asked.txt", Name = "stash-prices.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string _asked = Path.Combine(modFolder, AskedName), _path = Path.Combine(modFolder, Name);

    public void Ask(string profile) => File.WriteAllText(_asked, profile);

    /// <summary>The profile whose prices are wanted, or null.</summary>
    public string? Asked() => File.Exists(_asked) && File.ReadAllText(_asked).Trim() is { Length: > 0 } profile ? profile : null;

    public void Answer(StashQuotes quotes)
    {
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(quotes, Json));
        File.Move(_path + ".tmp", _path, true);
        File.Delete(_asked);
    }

    /// <summary>The last answer, or null.</summary>
    public StashQuotes? Load()
    {
        try
        {
            return File.Exists(_path) && JsonSerializer.Deserialize<StashQuotes>(File.ReadAllText(_path), Json) is { Things: not null, Traders: not null } quotes ? quotes : null;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    public DateTime WrittenAt => File.GetLastWriteTimeUtc(_path);
}
