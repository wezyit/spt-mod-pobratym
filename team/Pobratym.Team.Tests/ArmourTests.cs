using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class ArmourTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Vest = "6a7b45c3400bf8420f0e06fe", Plate = "64afdcb83efdfea28601d041", Side = "64afdb577bb3bfe8fe03fd1d", Bandage = "544fb25a4bdc2dfb738b4567";
    private Catalog Catalog => real.Catalog!;

    private static object Part(string id, string item, string parent, string slot, double? now = null, double? most = null) =>
        new { _id = id, _tpl = item, parentId = parent, slotId = slot, upd = now is null ? null : new { Repairable = new { Durability = now, MaxDurability = most } } };

    private Stash Two()
    {
        var insert = Catalog.SewnIn(Vest)[0];
        return Stash.Parse(JsonSerializer.Serialize(new object[]
        {
            new { _id = "stash", _tpl = "566abbc34bdc2d92178b4576" }, new { _id = "body", _tpl = "55d7217a4bdc2d86028b456d" },
            Part("worn", Vest, "body", "TacticalVest"), Part("front", Plate, "worn", "front_plate", 31, 50), Part("sewn", insert.Item, "worn", insert.Slot, 10, 20),
            new { _id = "bandage", _tpl = Bandage, parentId = "worn", slotId = "1", location = new { x = 0, y = 0, r = 0 } },
            new { _id = "kept", _tpl = Vest, parentId = "stash", slotId = "hideout", location = new { x = 0, y = 0, r = 0 } }, Part("side", Side, "kept", "Left_side_plate", 12, 18),
        }), "stash", 0, Catalog, "body");
    }

    [NeedsItemsFact]
    public void The_real_vests_come_with_their_plates_wear_and_contents()
    {
        var armour = Two().Armour;
        Assert.Equal([("worn", GearSlot.TacticalVest), ("kept", null)], armour.Select(piece => (piece.Id, piece.Slot)));
        Assert.Equal(new ArmourPlate("front", Plate, "Front_plate", new Wear(31, 50, 55)), Assert.Single(armour[0].Plates));
        Assert.Equal((10, 20, true), (armour[0].Sewn!.Now, armour[0].Sewn!.Most, armour[0].Sewn!.IsWorn));
        Assert.Equal(("bandage", "1"), (Assert.Single(armour[0].Things).Id, armour[0].Things[0].Grid));
        Assert.Equal("side", Assert.Single(armour[1].Plates).Id);
        Assert.DoesNotContain("worn", Two().Things.Keys);
    }

    [NeedsItemsFact]
    public void Only_repairs_reach_what_is_worn_or_mounted()
    {
        string? Problem(params StashDeal[] deals) => new StashOrder("o", "p", [], [], deals).ApplyTo(Two(), Catalog).Problem;
        StashDeal Fix(string id, bool repair = true, int count = 1) => new(id, "t", repair, count, 1);
        Assert.Null(Problem(Fix("front"), Fix("worn"), Fix("side"), Fix("kept")));
        Assert.NotNull(Problem(Fix("front", false)));
        Assert.NotNull(Problem(Fix("worn", false)));
        Assert.NotNull(Problem(Fix("front", count: 2)));
        Assert.NotNull(Problem(Fix("bandage")));
        Assert.NotNull(Problem(Fix("side"), Fix("kept", false)));
        // Thrown away in the same order
        Assert.NotNull(new StashOrder("o", "p", [], [new StashThrow("kept", 0)], [Fix("side")]).ApplyTo(Two(), Catalog).Problem);
    }
}
