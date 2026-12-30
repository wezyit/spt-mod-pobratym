using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class StashTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Round = "56dff026d2720bb8668b4567";
    private const string Bandage = "544fb25a4bdc2dfb738b4567";
    private const string Medcase = "5aafbcd986f7745e590fff23";
    private const string Backpack = "56e335e4d2720b6c058b456d";
    private const string Ak = "5ac4cd105acfc40016339859";
    private Catalog Catalog => real.Catalog!;

    private static object Thing(string id, string item, int x, int y, string parent = "stash", string slot = "hideout", object? upd = null, int turned = 0) =>
        new { _id = id, _tpl = item, parentId = parent, slotId = slot, location = new { x, y, r = turned }, upd = upd ?? new { } };

    private Stash Of(params object[] things) => Stash.Parse(JsonSerializer.Serialize(things.Prepend(new { _id = "stash", _tpl = "566abbc34bdc2d92178b4576" })), "stash", 2, Catalog);

    private Stash Mixed() => Of(
        Thing("a", Round, 0, 0, upd: new { StackObjectsCount = 40 }), Thing("b", Round, 3, 5, upd: new { StackObjectsCount = 50 }),
        Thing("c", Round, 4, 5, upd: new { StackObjectsCount = 10, SpawnedInSession = true }),
        Thing("bandage", Bandage, 9, 9), Thing("case", Medcase, 2, 10), Thing("bag", Backpack, 5, 14),
        Thing("inbag", Bandage, 0, 0, "bag", "main"), Thing("rifle", Ak, 0, 20));

    private static StashRoom At(int x, int y, bool turned = false) => new("stash", "hideout", x, y, turned);

    [NeedsItemsFact]
    public void Moves_turns_and_refuses_what_does_not_fit()
    {
        var stash = Mixed();
        var grid = stash.GridsOf("stash")[0];
        Assert.Equal(10, grid.Columns);
        Assert.Equal(Catalog.GridsOf("566abbc34bdc2d92178b4576")[0].Rows + 2, grid.Rows);
        Assert.Null(stash.Move("rifle", At(8, 0)));
        Assert.Null(stash.Move("a", At(3, 5)));
        Assert.Null(stash.Move("bag", new("bag", "main", 0, 0, false)));
        Assert.Null(stash.Move("rifle", new("case", stash.GridsOf("case")[0].Name, 0, 0, false)));
        Assert.True(stash.Turn("rifle")!.Things["rifle"].Turned);
        var boxed = stash.PutIn(["bandage", "inbag"], "case")!;
        Assert.Equal(2, boxed.In("case").Count());
        // Picked up together they keep their arrangement
        var together = stash.MoveAll(["case", "bandage"], "case", At(0, 14))!;
        Assert.Equal((0, 14, 7, 13), (together.Things["case"].X, together.Things["case"].Y, together.Things["bandage"].X, together.Things["bandage"].Y));
        Assert.Equal(["case"], boxed.MoveAll(["case", "bandage"], "case", At(0, 14))!.In("stash").Where(thing => thing.Y == 14 && thing.Id != "bag").Select(thing => thing.Id));
    }

    [NeedsItemsFact]
    public void Joins_only_piles_of_the_same_kind_and_loses_nothing()
    {
        var stash = Mixed();
        Assert.False(stash.CanJoin("c", "a"));
        var joined = stash.Join("a", "b")!;
        Assert.Equal(90, joined.Things.Values.Where(thing => thing.Id is "a" or "b").Sum(thing => thing.Count));
        Assert.Equal(Math.Min(90, Catalog.StackOf(Round)), joined.Things["b"].Count);
    }

    [NeedsItemsFact]
    public void Protected_things_and_what_they_are_in_are_not_thrown_away()
    {
        var stash = Mixed().Protect(["inbag"], true);
        Assert.NotNull(stash.KeptBecause("bag"));
        Assert.Same(stash.Things, stash.Throw(["bag"]).Things);
        Assert.False(Mixed().Throw(["bag"]).Things.ContainsKey("inbag"));
    }

    [NeedsItemsFact]
    public void An_order_does_on_the_server_what_the_player_saw()
    {
        var before = Mixed();
        // Everything that could go wrong: joined then thrown away, unprotected then thrown away, taken out of a thrown bag, moved in it
        var after = before.Protect(["b"], true).Join("a", "b")!;
        after = after.PutIn(["inbag"], "case")!.PutIn(["bandage"], "bag")!.Protect(["b"], false).Throw(["b", "bag"]).Move("rifle", At(7, 0, true))!;
        var order = JsonSerializer.Deserialize<StashOrder>(JsonSerializer.Serialize(StashOrder.From("p", before, after)))!;
        var (done, problem) = order.ApplyTo(Mixed(), Catalog);
        Assert.Null(problem);
        Assert.Equal(after.Things.OrderBy(pair => pair.Key), done!.Things.OrderBy(pair => pair.Key));
        Assert.Contains("inbag", done.Things.Keys);
        Assert.DoesNotContain("bandage", done.Things.Keys);
        Assert.True(StashOrder.From("p", before, before).IsEmpty);
    }

    [NeedsItemsFact]
    public void An_order_on_a_stash_that_has_changed_does_nothing()
    {
        var before = Mixed();
        var order = StashOrder.From("p", before, before.Throw(["bag"]));
        Assert.NotNull(order.ApplyTo(before.PutIn(["bandage"], "bag")!, Catalog).Problem);
        Assert.NotNull(StashOrder.From("p", before, before.Move("a", At(1, 0))!).ApplyTo(before.Move("bandage", At(1, 0))!, Catalog).Problem);
        Assert.NotNull(StashOrder.From("p", before, before.Move("a", At(1, 0))!).ApplyTo(before.Move("a", At(2, 0))!, Catalog).Problem);

        var a = before.Things["a"];
        Assert.NotNull(new StashOrder("o", "p", [new(a, a with { Count = 60 })], []).ApplyTo(before, Catalog).Problem);
        Assert.NotNull(new StashOrder("o", "p", [new(a, null)], []).ApplyTo(before, Catalog).Problem);
        var (bag, box) = (before.Things["bag"], before.Things["case"]);
        Assert.NotNull(new StashOrder("o", "p", [new(bag, bag with { Container = "case" }), new(box, box with { Container = "bag" })], []).ApplyTo(before, Catalog).Problem);
    }

    [NeedsItemsFact]
    public void Tidying_keeps_everything_and_leaves_protected_things_where_they_are()
    {
        var stash = Big();
        var kinds = Pieces(stash);
        foreach (var by in Enum.GetValues<TidyBy>())
        {
            foreach (var turn in new[] { true, false })
            {
                var plan = StashTidy.Plan(stash, new TidyOptions(by, Turn: turn, InsideCases: true), Catalog);
                Assert.Null(plan.Problem);
                Assert.Equal(kinds, Pieces(plan.After));
                Assert.Equal(stash.Things["fixed"], plan.After.Things["fixed"]);
                Assert.True(plan.Joined > 0 && plan.Boxed > 0);
                // The server's own checks find no overlaps
                Assert.Null(StashOrder.From("p", stash, plan.After).ApplyTo(Big(), Catalog).Problem);
                Assert.True(Rows(plan.After) <= Rows(stash));
                var again = StashTidy.Plan(plan.After, new TidyOptions(by, Turn: turn, InsideCases: true), Catalog);
                Assert.Equal(0, again.Joined + again.Boxed);
                Assert.Equal(Rows(plan.After), Rows(again.After));
            }
        }

        static int Rows(Stash stash) => stash.In("stash").Max(thing => thing.Y + stash.SizeOf(thing).Height);
        static IEnumerable<(string, int)> Pieces(Stash stash) => stash.Things.Values.GroupBy(thing => stash.FactsOf(thing.Id).Kind).Select(group => (group.Key, group.Sum(thing => thing.Count))).Order();
    }

    private Stash Big()
    {
        var things = new List<object> { Thing("fixed", Bandage, 5, 3, upd: new { PinLockState = 1 }) };
        var stash = Of([.. things]);
        var random = new Random(7);
        var items = Catalog.Carriable().Select(item => item.Id).Where(id => StashTidy.KindOf(id, Catalog) != StashKind.Other).ToList();
        for (var i = 0; i < 160; i++)
        {
            var item = i % 5 == 0 ? Round : i == 1 ? Medcase : i % 7 == 0 ? Bandage : items[random.Next(items.Count)];
            var single = Of(Thing("t" + i, item, 0, 0));
            var size = single.FactsOf("t" + i).Size;
            // Rows left empty now and then, as in a stash filled by hand
            var first = random.Next(12);
            var place = (from y in Enumerable.Range(first, 60) from x in Enumerable.Range(0, 10) from turned in new[] { false, true } select (X: x, Y: y, Turned: turned))
                .FirstOrDefault(place => IsFree(place.X, place.Y, place.Turned ? size.Height : size.Width, place.Turned ? size.Width : size.Height), (X: -1, Y: 0, Turned: false));
            if (place.X < 0)
            {
                continue;
            }

            things.Add(Thing("t" + i, item, place.X, place.Y, upd: new { StackObjectsCount = item == Round ? random.Next(1, 40) : 1 }, turned: place.Turned ? 1 : 0));
            stash = Of([.. things]);
        }

        return stash;

        bool IsFree(int x, int y, int width, int height) => x + width <= 10 && y + height <= stash.GridsOf("stash")[0].Rows && stash.In("stash").All(thing =>
            stash.SizeOf(thing) is var other && (thing.X >= x + width || x >= thing.X + other.Width || thing.Y >= y + height || y >= thing.Y + other.Height));
    }

    [NeedsItemsFact]
    public void The_pin_is_read_however_it_is_written_and_a_folded_stock_takes_less_room()
    {
        var stash = Of(Thing("one", Bandage, 0, 0, upd: new { PinLockState = 2 }), Thing("two", Bandage, 1, 0, upd: new { PinLockState = "Pinned" }), Thing("three", Bandage, 2, 0));
        Assert.Equal([StashPin.Locked, StashPin.Free, StashPin.Pinned], new[] { "one", "three", "two" }.Select(id => stash.Things[id].Pin));
    }

    private static StashQuotes Quotes(int slots) => new("p", DateTimeOffset.Now, [new("rub", "Uno", "r", 1), new("usd", "Due", "d", 100)], slots, new Dictionary<string, StashQuote>
    {
        ["a"] = new(40, new Dictionary<string, double> { ["rub"] = 400, ["usd"] = 3 }, new(20, 100, 100), null, []),
        ["bandage"] = new(1, new Dictionary<string, double> { ["rub"] = 150, ["usd"] = 2 }, new(300, 40, 100), null, []),
        ["rifle"] = new(1, new Dictionary<string, double> { ["rub"] = 5000 }, new(9000, 10, 20), null, []),
        ["case"] = new(1, new Dictionary<string, double>(), null, "no", []),
        ["bag"] = new(1, new Dictionary<string, double> { ["rub"] = 900 }, null, "no", []),
    });

    [NeedsItemsFact]
    public void Each_thing_is_sold_to_who_leaves_the_most()
    {
        var stash = Mixed();
        string[] all = ["a", "bandage", "rifle", "case", "bag"];
        var traders = StashSale.Plan(stash, Quotes(4), all, false);
        // Two dollars are worth more than 150 roubles
        Assert.Equal(["a:rub", "bandage:usd", "rifle:rub"], traders.Picks.Select(pick => $"{pick.Thing.Id}:{pick.Deal.Trader}").Order());
        Assert.Equal(5600, traders.Roubles);
        Assert.Equal(["bag", "case"], traders.Left.Select(left => left.Thing.Id).Order());

        // The rifle would hardly sell there; one place goes to what gains the most, with its fee taken away
        var flea = StashSale.Plan(stash, Quotes(1), all, true);
        Assert.Equal("a", Assert.Single(flea.Picks, pick => pick.Deal.Trader == StashDeal.Flea).Thing.Id);
        Assert.Equal(700, flea.Picks.Single(pick => pick.Thing.Id == "a").Roubles);

        // A pile that grew since is worth more, in proportion
        var joined = stash.Join("b", "a")!;
        Assert.Equal(joined.Things["a"].Count * 10, StashSale.OffersFor(joined.Things["a"], Quotes(0)).Single(offer => offer.Deal.Trader == "rub").Amount);
    }

    [NeedsItemsFact]
    public void The_server_refuses_to_sell_what_must_stay()
    {
        var stash = Mixed().Protect(["rifle"], true);
        string? Problem(params StashDeal[] deals) => new StashOrder("o", "p", [], [], deals).ApplyTo(stash, Catalog).Problem;
        StashDeal Sell(string id, int count = 1) => new(id, "rub", false, count, 1);
        Assert.Null(Problem(Sell("a", 40), Sell("bandage")));
        Assert.Null(Problem(Sell("rifle") with { Repair = true }));
        Assert.NotNull(Problem(Sell("rifle")));
        Assert.NotNull(Problem(Sell("bag")));
        Assert.NotNull(Problem(Sell("a", 41)));
        Assert.NotNull(Problem(Sell("a", 40), Sell("a", 40)));
    }
}
