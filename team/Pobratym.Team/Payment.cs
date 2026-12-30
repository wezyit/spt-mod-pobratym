namespace Pobratym.Team;

/// <summary>Which piles of roubles pay for something. The small ones go first, so that paying also tidies up.</summary>
public static class Payment
{
    public const string Roubles = "5449016a4bdc2d6f028b456f";

    /// <param name="piles">Id and roubles of each pile that may be used.</param>
    /// <returns>What is left in each pile that changes, 0 for the ones that go; null when there isn't enough.</returns>
    public static IReadOnlyDictionary<string, long>? Pay(IEnumerable<(string Id, long Count)> piles, long amount)
    {
        var left = new Dictionary<string, long>();
        foreach (var (id, count) in piles.Where(pile => pile.Count > 0).OrderBy(pile => pile.Count))
        {
            if (amount <= 0)
            {
                break;
            }

            var used = Math.Min(count, amount);
            left[id] = count - used;
            amount -= used;
        }

        return amount > 0 ? null : left;
    }
}
