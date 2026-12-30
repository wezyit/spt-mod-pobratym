using System.Text.Json;

namespace Pobratym.Team;

/// <summary>Something a batch needs.</summary>
/// <param name="Item">Id in the game's database.</param>
/// <param name="Count">For one batch.</param>
/// <param name="Tool">Needed in the stash, but not used up.</param>
/// <param name="Price">Roubles for one, at the game's prices, when the player has to buy it. Null when nobody sells it: then it must be in the stash.</param>
/// <param name="Limit">How many the player can still buy at that price before the trader restocks. Null when there is no limit.</param>
public sealed record ReloadNeed(string Item, int Count, bool Tool, double? Price, int? Limit = null);

/// <summary>One of the ammunition crafts of the hideout's workbench, as the server has it for this player.</summary>
/// <param name="Id">The craft's id in the game's database.</param>
/// <param name="Round">Id of the cartridge it makes.</param>
/// <param name="Count">Rounds in one batch.</param>
/// <param name="BenchLevel">The workbench level the game asks for.</param>
/// <param name="Locked">Why the player can't make it now, as a sentence for them; null when they can. The server follows <see cref="Rules.ReloadNeedsBench"/>.</param>
public sealed record ReloadRecipe(string Id, string Round, int Count, int BenchLevel, string? Locked, IReadOnlyList<ReloadNeed> Needs);

/// <param name="BenchLevel">The player's own workbench.</param>
public sealed record ReloadRecipes(string Profile, DateTimeOffset At, int BenchLevel, IReadOnlyList<ReloadRecipe> Recipes);

/// <summary>
/// A batch to make at the reloading press, inside a <see cref="StashOrder"/>. The server takes the materials from the stash,
/// buys what is missing with the player's roubles when <see cref="Buy"/> is set, and puts the rounds in the stash: all or nothing.
/// </summary>
/// <param name="Recipe"><see cref="ReloadRecipe.Id"/>.</param>
/// <param name="Batches">How many times over.</param>
/// <param name="Buy">Whether what is missing may be bought.</param>
/// <param name="Cost">Roubles the player was shown for what is bought: the server does nothing when it has become dearer.</param>
/// <param name="Rounds">How many were really made when the player stopped halfway: only what those used is taken and paid. Null for whole batches. <see cref="Batches"/> still says how many were started.</param>
public sealed record StashCraft(string Recipe, int Batches, bool Buy, double Cost, int? Rounds = null)
{
    public const int MostBatches = 100;
}

/// <summary>What a batch takes from the stash and what it costs, worked out the same way by the panel and by the server.</summary>
/// <param name="Taken">From the stash, by item.</param>
/// <param name="Bought">Missing and bought, by item.</param>
/// <param name="Cost">Roubles for what is bought.</param>
/// <param name="Problem">Why it can't be done, as a sentence for the player; null when it can.</param>
public sealed record ReloadPlan(IReadOnlyDictionary<string, int> Taken, IReadOnlyDictionary<string, int> Bought, double Cost, string? Problem)
{
    public const string Roubles = "5449016a4bdc2d6f028b456f";

    /// <summary>How many of each item the press may use: what the player has protected stays out, and so does what isn't empty.</summary>
    public static Dictionary<string, int> Owned(Stash stash) =>
        Usable(stash).GroupBy(thing => thing.Item).ToDictionary(group => group.Key, group => (int)Math.Min(int.MaxValue, group.Sum(thing => (long)thing.Count)));

    /// <summary>In the order in which they are used up: first what wasn't found in raid, which is worth less, and the smallest piles.</summary>
    public static IEnumerable<StashThing> Usable(Stash stash) =>
        stash.Things.Values.Where(thing => stash.KeptBecause(thing.Id) is null && !stash.In(thing.Id).Any())
            .OrderBy(thing => stash.FactsOf(thing.Id).FoundInRaid).ThenBy(thing => thing.Count).ThenBy(thing => thing.Id, StringComparer.Ordinal);

    /// <param name="percent"><see cref="Rules.Prices"/>: 0 takes and costs nothing, 100 is the game's prices. A tool is always bought at the game's price: it stays in the stash, and at a discount it could be sold again for more.</param>
    /// <param name="owned">From <see cref="Owned"/>.</param>
    /// <param name="name">The name of an item, for the sentences.</param>
    /// <param name="rounds"><see cref="StashCraft.Rounds"/>. Materials are in proportion, rounded up: stopping is never cheaper than finishing.</param>
    public static ReloadPlan For(ReloadRecipe recipe, int batches, bool buy, int percent, IReadOnlyDictionary<string, int> owned, Func<string, string> name, int? rounds = null)
    {
        var taken = new Dictionary<string, int>();
        var bought = new Dictionary<string, int>();
        double cost = 0;
        string? problem = recipe.Locked;
        if (batches is < 1 or > StashCraft.MostBatches)
        {
            return new ReloadPlan(taken, bought, 0, $"Si possono fare da 1 a {StashCraft.MostBatches} lotti alla volta.");
        }

        var whole = recipe.Count * batches;
        if (rounds is { } some && (some < 1 || some > whole))
        {
            return new ReloadPlan(taken, bought, 0, $"Con questi lotti si possono fare da 1 a {whole} munizioni.");
        }

        if (percent <= 0)
        {
            return new ReloadPlan(taken, bought, 0, problem);
        }

        foreach (var group in recipe.Needs.GroupBy(need => need.Item))
        {
            // A tool is needed once however many batches
            var wanted = group.Sum(need => need.Tool ? 0L : need.Count) is > 0 and var used ? (int)((used * (rounds ?? whole) + recipe.Count - 1) / recipe.Count) : group.Max(need => need.Count);
            var isTool = group.All(need => need.Tool);
            var have = Math.Min(wanted, owned.GetValueOrDefault(group.Key));
            if (!isTool && have > 0)
            {
                taken[group.Key] = have;
            }

            if (have < wanted)
            {
                var price = group.First().Price;
                if (!buy || price is null)
                {
                    problem ??= price is null ? $"Ti manca {name(group.Key)}, e adesso nessuno te lo vende: deve essere nel tuo stash." : $"Ti manca {name(group.Key)}: ne servono {wanted}, ne hai {have}.";
                }
                else
                {
                    if (group.First().Limit is { } limit && wanted - have > limit)
                    {
                        problem ??= $"{name(group.Key)}: te ne mancano {wanted - have}, ma fino al prossimo rifornimento ne puoi comprare solo {limit}.";
                    }

                    bought[group.Key] = wanted - have;
                    cost += (wanted - have) * price.Value * (isTool ? 100 : percent) / 100;
                }
            }
        }

        cost = Math.Ceiling(cost);
        var money = owned.GetValueOrDefault(Roubles) - taken.GetValueOrDefault(Roubles);
        if (problem is null && cost > money)
        {
            problem = "Non hai abbastanza rubli nello stash per comprare quello che manca.";
        }

        return new ReloadPlan(taken, bought, cost, problem);
    }
}

/// <summary>reload-asked.txt and reload-recipes.json, in the mod's folder: the panel asks, the server answers, as for the stash prices.</summary>
public sealed class ReloadRecipesFile(string modFolder)
{
    public const string AskedName = "reload-asked.txt", Name = "reload-recipes.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string _asked = Path.Combine(modFolder, AskedName), _path = Path.Combine(modFolder, Name);

    public void Ask(string profile) => File.WriteAllText(_asked, profile);

    /// <summary>The profile whose recipes are wanted, or null.</summary>
    public string? Asked() => File.Exists(_asked) && File.ReadAllText(_asked).Trim() is { Length: > 0 } profile ? profile : null;

    public void Answer(ReloadRecipes recipes)
    {
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(recipes, Json));
        File.Move(_path + ".tmp", _path, true);
        File.Delete(_asked);
    }

    /// <summary>The last answer, or null.</summary>
    public ReloadRecipes? Load()
    {
        try
        {
            return File.Exists(_path) && JsonSerializer.Deserialize<ReloadRecipes>(File.ReadAllText(_path), Json) is { Recipes: not null } recipes ? recipes : null;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    public DateTime WrittenAt => File.GetLastWriteTimeUtc(_path);
}
