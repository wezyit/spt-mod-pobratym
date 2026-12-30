using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pobratym.Team;

/// <summary>One offer that this player can buy from now, with money.</summary>
/// <param name="Trader">Null when it is another player's, on the flea market.</param>
/// <param name="Count">How many can be bought: for a trader, within their stock and their limit for each player.</param>
/// <param name="Price">Of one piece, in <paramref name="Currency"/>.</param>
/// <param name="Roubles">The same, in roubles.</param>
/// <param name="Condition">From 0 to 1: the flea market sells used things too.</param>
/// <param name="Limited">The trader sells only so many to each player.</param>
public sealed record MarketOffer(string Id, string? Trader, int Count, double Price, string Currency, double Roubles, double Condition = 1, bool Limited = false);

/// <param name="Average">Of the flea market's offers, in roubles. 0 when there are none.</param>
/// <param name="Offers">How many there are in all: <paramref name="Best"/> has only the first ones.</param>
/// <param name="Best">The cheapest first.</param>
/// <param name="Closed">Why it can't be bought on the flea market.</param>
public sealed record MarketItem(double Average, int Offers, IReadOnlyList<MarketOffer> Best, string? Closed = null);

/// <summary>What an accepted quest, or the next level of a part of the hideout, still asks for. What the player owns is not taken away.</summary>
/// <param name="FoundInRaid">It has to be found: buying it is of no use.</param>
public sealed record MarketNeed(string Item, int Count, string For, bool Quest, bool FoundInRaid);

/// <param name="Closed">Why this player can't use the flea market at all: traders sell anyway.</param>
/// <param name="Traders">Their names, by id.</param>
/// <param name="Owned">All that the player has, worn too, without what is mounted on something else.</param>
/// <param name="RealPrices">When the prices of the real game in use were read. Null when they are SPT's own.</param>
public sealed record Market(string Profile, DateTimeOffset At, int Level, string? Closed, int FleaSlots, IReadOnlyDictionary<string, string> Traders, IReadOnlyDictionary<string, MarketItem> Items,
    IReadOnlyList<MarketNeed> Needs, IReadOnlyDictionary<string, int> Owned, DateTimeOffset? RealPrices = null, string? RealPricesProblem = null);

/// <summary>Something to buy from whoever sells it for least when the order is done: offers come and go in minutes.</summary>
/// <param name="Most">Roubles for one piece: no offer above this is taken.</param>
/// <param name="Used">Used things are fine too.</param>
public sealed record MarketPurchase(string Item, int Count, double Most, bool Used = false);

/// <param name="Missing">How many can't be bought at that price, or with that money.</param>
public sealed record MarketBasket(IReadOnlyList<(MarketOffer Offer, int Count)> Taken, int Missing)
{
    public int Count => Taken.Sum(taken => taken.Count);
    public double Roubles => Taken.Sum(taken => taken.Offer.Roubles * taken.Count);
    /// <summary>The dearest piece.</summary>
    public double Dearest => Taken.Select(taken => taken.Offer.Roubles).DefaultIfEmpty(0).Max();
}

public static class MarketShop
{
    public const string Roubles = Payment.Roubles;
    /// <summary>Below this a thing counts as used.</summary>
    public const double AsNew = 0.95;
    /// <summary>How much dearer it may have become between the panel and the server.</summary>
    public const double Slack = 0.05;

    /// <summary>The cheapest offers, as the server and the panel both choose them.</summary>
    /// <param name="money">By currency. It is lowered by what is spent, so that the next purchase finds what is left.</param>
    public static MarketBasket Take(IEnumerable<MarketOffer> offers, MarketPurchase wanted, IDictionary<string, double> money)
    {
        var taken = new List<(MarketOffer, int)>();
        var left = wanted.Count;
        foreach (var offer in offers.Where(offer => offer is { Price: > 0, Count: > 0 } && offer.Roubles <= wanted.Most && (wanted.Used || offer.Condition >= AsNew)).OrderBy(offer => offer.Roubles).ThenBy(offer => offer.Id, StringComparer.Ordinal))
        {
            var had = money.TryGetValue(offer.Currency, out var purse) ? purse : 0;
            var count = Math.Min(Math.Min(left, offer.Count), (int)Math.Min(int.MaxValue, Math.Floor(had / offer.Price)));
            if (count <= 0)
            {
                continue;
            }

            money[offer.Currency] = had - Math.Ceiling(offer.Price * count);
            taken.Add((offer, count));
            left -= count;
            if (left == 0)
            {
                break;
            }
        }

        return new MarketBasket(taken, left);
    }
}

/// <summary>The panel asks by writing the profile in market-asked.txt, and the server answers in market.json with what can be bought now.</summary>
public sealed class MarketFile(string modFolder)
{
    public const string AskedName = "market-asked.txt", Name = "market.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly string _asked = Path.Combine(modFolder, AskedName), _path = Path.Combine(modFolder, Name);

    public void Ask(string profile) => File.WriteAllText(_asked, profile);

    public string? Asked() => File.Exists(_asked) && File.ReadAllText(_asked).Trim() is { Length: > 0 } profile ? profile : null;

    public void Answer(Market market)
    {
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(market, Json));
        File.Move(_path + ".tmp", _path, true);
        File.Delete(_asked);
    }

    public Market? Load()
    {
        try
        {
            return File.Exists(_path) && JsonSerializer.Deserialize<Market>(File.ReadAllText(_path), Json) is { Items: not null, Needs: not null, Traders: not null, Owned: not null } market ? market : null;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    public DateTime WrittenAt => File.GetLastWriteTimeUtc(_path);
}
