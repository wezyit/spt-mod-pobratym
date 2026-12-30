using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class ReloadTests(RealItems real) : IClassFixture<RealItems>
{
    private static readonly ReloadRecipe Recipe = new("r", "round", 120, 2, null, [new("case", 100, false, 10, 250), new("powder", 1, false, null), new("tool", 1, true, 1000)]);

    private static ReloadPlan Plan(int batches, bool buy, int percent, params (string, int)[] owned) =>
        ReloadPlan.For(Recipe, batches, buy, percent, owned.ToDictionary(pair => pair.Item1, pair => pair.Item2), name => name);

    [Fact]
    public void Takes_what_there_is_and_buys_the_rest()
    {
        var plan = Plan(2, true, 50, ("case", 150), ("powder", 5), (ReloadPlan.Roubles, 1250));
        Assert.Null(plan.Problem);
        Assert.Equal((150, 2), (plan.Taken["case"], plan.Taken["powder"]));
        Assert.Equal((50, 1), (plan.Bought["case"], plan.Bought["tool"]));
        // The rounds at half price, the tool at the whole one, whatever the number of batches
        Assert.Equal(50 * 10 / 2 + 1000, plan.Cost);
        Assert.NotNull(Plan(2, true, 50, ("case", 150), ("powder", 5), (ReloadPlan.Roubles, 1249)).Problem);
    }

    [Fact]
    public void Says_why_it_cannot_be_done()
    {
        (string, int) rich = (ReloadPlan.Roubles, 1_000_000);
        Assert.Contains("nessuno", Plan(1, true, 100, rich).Problem);
        Assert.Contains("servono 100", Plan(1, false, 100, ("powder", 1), ("tool", 1)).Problem);
        Assert.Contains("solo 250", Plan(3, true, 100, rich, ("powder", 3)).Problem);
        Assert.NotNull(Plan(0, true, 0).Problem);
        Assert.NotNull(Plan(StashCraft.MostBatches + 1, true, 0).Problem);
    }

    [Fact]
    public void Stopped_halfway_takes_only_what_was_used_rounded_up()
    {
        // 100 cases and one powder for every 120 rounds
        ReloadPlan Stopped(int batches, int rounds, int percent = 100) => ReloadPlan.For(Recipe, batches, true, percent, new Dictionary<string, int> { ["case"] = 20, ["powder"] = 9, [ReloadPlan.Roubles] = 1_000_000 }, name => name, rounds);
        var plan = Stopped(2, 121);
        Assert.Null(plan.Problem);
        Assert.Equal((20, 2, 81, 1), (plan.Taken["case"], plan.Taken["powder"], plan.Bought["case"], plan.Bought["tool"]));
        Assert.Equal(81 * 10 + 1000, plan.Cost);
        Assert.Equal((1, 1), (Stopped(2, 1).Taken["case"], Stopped(2, 1).Taken["powder"]));
        Assert.Equal(Plan(2, true, 100, ("case", 20), ("powder", 9), (ReloadPlan.Roubles, 1_000_000)).Cost, Stopped(2, 240).Cost);
        Assert.True(Stopped(2, 7, 0) is { Problem: null, Cost: 0, Taken.Count: 0 });
        Assert.All(new[] { 0, -5, 241 }, rounds => Assert.NotNull(Stopped(2, rounds).Problem));
        Assert.NotNull(Stopped(2, 241, 0).Problem);
        Assert.Null(JsonSerializer.Deserialize<StashCraft>("""{"Recipe":"r","Batches":1,"Buy":true,"Cost":1}""")!.Rounds);
    }

    [Fact]
    public void Free_takes_nothing_but_a_locked_one_stays_locked()
    {
        var plan = Plan(3, false, 0);
        Assert.True(plan is { Problem: null, Cost: 0, Taken.Count: 0, Bought.Count: 0 });
        Assert.Equal("no", ReloadPlan.For(Recipe with { Locked = "no" }, 1, false, 0, new Dictionary<string, int>(), name => name).Problem);
    }

    [NeedsItemsFact]
    public void Leaves_alone_what_is_protected()
    {
        object Pile(string id, int x, object upd) => new { _id = id, _tpl = "56dff026d2720bb8668b4567", parentId = "stash", slotId = "hideout", location = new { x, y = 0, r = 0 }, upd };
        var stash = Stash.Parse(JsonSerializer.Serialize(new[]
        {
            new { _id = "stash", _tpl = "566abbc34bdc2d92178b4576" }, Pile("found", 0, new { StackObjectsCount = 5, SpawnedInSession = true }),
            Pile("bought", 1, new { StackObjectsCount = 40 }), Pile("locked", 2, new { StackObjectsCount = 60, PinLockState = "Locked" }),
        }), "stash", 0, real.Catalog!);
        Assert.Equal(45, ReloadPlan.Owned(stash)["56dff026d2720bb8668b4567"]);
        Assert.Equal(["bought", "found"], ReloadPlan.Usable(stash).Select(thing => thing.Id));
    }
}
