using System.Text.Json.Nodes;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class GearBillTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Ak = "5ac4cd105acfc40016339859";
    private const string Paca = "5648a7494bdc2d9d488b4583";
    private const string Rig = "5648a69d4bdc2ded0b8b457b";
    private const string Bandage = "544fb25a4bdc2dfb738b4567";
    private const string Body = """
        { "_id": "equipment", "_tpl": "55d7217a4bdc2d86028b456d" }, { "_id": "stash", "_tpl": "566abbc34bdc2d92178b4576" },
        { "_id": "pockets", "_tpl": "627a4e6b255f7527fb05a0f6", "parentId": "equipment", "slotId": "Pockets" }
        """;
    private Catalog Catalog => real.Catalog!;

    private static string Items(string more = "") => $"[{Body}{(more.Length > 0 ? "," : "")}{more}]";

    private static Belongings Read(string items) => Belongings.Parse(items, "equipment", "stash");

    private DressingPlan Plan(Loadout loadout, string items) => Reuse.Of(Dressing.Plan(loadout, [], Read(items), Catalog), Read(items), Catalog);

    /// <summary>The profile after the plan, as the server makes it.</summary>
    private static string After(string items, DressingPlan plan)
    {
        var all = JsonNode.Parse(items)!.AsArray().ToDictionary(node => (string)node!["_id"]!, node => node!.DeepClone().AsObject());
        foreach (var item in plan.Added.Concat(plan.Moved))
        {
            var node = all.GetValueOrDefault(item.Id) ?? (all[item.Id] = new() { ["_id"] = item.Id, ["_tpl"] = item.Template, ["upd"] = new JsonObject { ["StackObjectsCount"] = item.Count } });
            (node["parentId"], node["slotId"]) = (item.Parent ?? "stash", item.Slot ?? "hideout");
            node["location"] = item.Place is { } place ? new JsonObject { ["x"] = place.X, ["y"] = place.Y, ["r"] = place.Turned ? 1 : 0 } : item.Index is { } index ? JsonValue.Create(index) : null;
        }

        foreach (var (id, left) in plan.Piles)
        {
            all[id]["upd"] = new JsonObject { ["StackObjectsCount"] = left };
            if (left == 0)
            {
                all.Remove(id);
            }
        }

        foreach (var id in plan.ToStash)
        {
            (all[id]["parentId"], all[id]["slotId"]) = ("stash", "hideout");
        }

        Assert.All(all.Values.Where(item => item["parentId"] is not null), item => Assert.Contains((string)item["parentId"]!, all.Keys));
        return new JsonArray([.. all.Values]).ToJsonString();
    }

    private static int Total(string items) => JsonNode.Parse(items)!.AsArray().Sum(item => (int?)item!["upd"]?["StackObjectsCount"] ?? 1);

    [NeedsItemsFact]
    public void Whoever_has_nothing_buys_it_all_once()
    {
        var loadout = Squad.Starter().Teammates[0].Loadout;
        var plan = Plan(loadout, Items());
        Assert.Empty(plan.Moved);
        Assert.Equal(plan.Added.Sum(item => item.Count), plan.Bought.Values.Sum());
        Assert.True(GearBill.Of(plan.Bought, 100, Catalog).Cost > 10_000);
        Assert.Equal(0, GearBill.Of(plan.Bought, 0, Catalog).Cost);

        // Asked again, nothing is left to buy
        var again = Plan(loadout, After(Items(), plan));
        Assert.Empty(again.Bought);
        Assert.Empty(again.Added);
    }

    [NeedsItemsFact]
    public void Undressed_and_dressed_again_costs_nothing_and_loses_nothing()
    {
        var (first, other) = (Squad.Starter().Teammates[0].Loadout, Squad.Starter().Teammates[1].Loadout);
        var one = Plan(first, Items());
        var owner = After(Items(), one);
        var two = Plan(other, owner);
        Assert.NotEmpty(two.Bought);
        // The whole profile, through the change and back
        var after = After(owner, two);
        var back = Plan(first, after);
        Assert.Empty(back.Bought);
        Assert.Equal(two.Bought.Values.Sum() + Total(owner), Total(after));
        Assert.Equal(Total(after), Total(After(after, back)));
    }

    [NeedsItemsFact]
    public void Other_plates_in_the_vest_they_wear_are_all_there_is_to_buy()
    {
        var vest = Squad.Starter().Teammates[0].Loadout.Slots[GearSlot.ArmorVest];
        var place = Catalog.PlatesOf(vest.Item)[0].Name;
        var owner = After(Items(), Plan(new Loadout { Slots = new() { [GearSlot.ArmorVest] = vest } }, Items()));
        var standard = KitBuilder.Build(new Loadout { Slots = new() { [GearSlot.ArmorVest] = vest } }, Catalog).Items.FirstOrDefault(item => place.Equals(item.Slot, StringComparison.OrdinalIgnoreCase))?.Template;
        var plate = Catalog.PartsFor(vest.Item, place).First(choice => choice.Id != standard).Id;
        var plan = Plan(new Loadout { Slots = new() { [GearSlot.ArmorVest] = vest with { Plates = new() { [place] = plate } } } }, owner);
        Assert.Equal(new Dictionary<string, int> { [plate] = 1 }, plan.Bought);
        Assert.Equal(standard is null ? 0 : 1, plan.ToStash.Count);
    }

    [NeedsItemsFact]
    public void One_more_thing_in_a_full_rig_costs_only_that_and_a_full_one_in_the_stash_is_emptied()
    {
        var loadout = new Loadout { Slots = new() { [GearSlot.TacticalVest] = new(Rig) }, Contents = [new(Bandage, nameof(GearSlot.TacticalVest), "1", 0, 0)] };
        var owner = After(Items(), Plan(loadout, Items()));
        loadout.Contents.Add(new(Bandage, nameof(GearSlot.TacticalVest), "2", 0, 0));
        Assert.Equal(new Dictionary<string, int> { [Bandage] = 1 }, Plan(loadout, owner).Bought);

        var full = Items($$"""
            { "_id": "rig", "_tpl": "{{Rig}}", "parentId": "stash", "slotId": "hideout", "location": { "x": 0, "y": 0, "r": 0 } },
            { "_id": "inside", "_tpl": "{{Paca}}", "parentId": "rig", "slotId": "1", "location": { "x": 0, "y": 0, "r": 0 } }
            """);
        var plan = Plan(new Loadout { Slots = new() { [GearSlot.TacticalVest] = new(Rig) } }, full);
        Assert.Empty(plan.Bought);
        Assert.Equal(["inside"], plan.ToStash);
    }

    [NeedsItemsFact]
    public void Rounds_come_from_the_piles_first()
    {
        var loadout = new Loadout { Slots = new() { [GearSlot.FirstPrimaryWeapon] = new(Ak, SpareMagazines: 0) } };
        var ammo = Plan(loadout, Items()).Added.First(item => item.Slot == "cartridges").Template;
        var plan = Plan(loadout, Items($$"""
            { "_id": "few", "_tpl": "{{ammo}}", "parentId": "stash", "slotId": "hideout", "location": { "x": 0, "y": 0, "r": 0 }, "upd": { "StackObjectsCount": 10 } }
            """));
        Assert.Equal(0, plan.Piles["few"]);
        Assert.Equal(plan.Added.Where(item => item.Template == ammo).Sum(item => item.Count) - 10, plan.Bought[ammo]);
        Assert.Empty(plan.ToStash);
    }

    [NeedsItemsFact]
    public void A_teammate_pays_once_and_two_cannot_copy_the_same_thing()
    {
        var squad = Squad.Starter();
        var lockers = new Lockers();
        lockers.Settle(squad.Teammates, [], null, Catalog);
        GearBill Bill(Belongings? owner) => lockers.BillFor(squad.Teammates, [], owner, Catalog, 100);
        Assert.Equal(0, Bill(null).Cost);

        var (one, two) = (squad.Teammates[0], squad.Teammates[1]);
        one.Loadout.Slots[GearSlot.ArmorVest] = new(Paca);
        two.Loadout.Slots[GearSlot.ArmorVest] = new(Paca);
        var had = lockers.Mates[two.Id].Count(Paca) > 0;
        Assert.True(had);
        two.Loadout.Slots[GearSlot.ArmorVest] = new("5c0e51be86f774598e797894");
        Assert.Contains(Paca, Bill(null).Bought.Keys);
        Assert.Contains("5c0e51be86f774598e797894", Bill(null).Bought.Keys);

        var vest = """{ "_id": "vest", "_tpl": "5648a7494bdc2d9d488b4583", "parentId": "stash", "slotId": "hideout", "location": { "x": 0, "y": 0, "r": 0 } }""";
        lockers.Mates[two.Id] = new();
        two.Loadout.Slots[GearSlot.ArmorVest] = new(Paca);
        Assert.Equal(1, Bill(Read(Items(vest))).Bought[Paca]);
        lockers.Settle([one], [], Read(Items(vest)), Catalog);
        Assert.Equal(1, lockers.BillFor([two], [], Read(Items(vest)), Catalog, 100).Bought[Paca]);
        Assert.Equal(0, lockers.BillFor([one], [], Read(Items()), Catalog, 100).Cost);
        Assert.Equal(new Gear(Paca), lockers.Mates[one.Id].Worn!.Slots[GearSlot.ArmorVest]);
    }

    [NeedsItemsFact]
    public void All_that_the_starters_wear_has_a_price() => Assert.All(Squad.Starter().Teammates, mate =>
    {
        var bill = new Lockers().BillFor([mate], [], null, Catalog, 100);
        Assert.All(bill.Bought.Keys, item => Assert.True(Catalog.PriceOf(item) > 0, Catalog.NameOf(item)));
        // About 250,000 roubles each when this was written
        Assert.InRange(bill.Cost, 100_000, 500_000);
    });
}
