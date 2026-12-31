using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class SpecialSlotsTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Pockets = "65e080be269cbd5c5005e529";
    private const string Recorder = "6526909b539ee574cb624991";
    private const string Camera = "5b4391a586f7745321235ab2";
    private const string Marker = "5991b51486f77447b112d44f";
    private const string Multitool = "544fb5454bdc2df8738b456a";
    private const string Eye = "6655e35b6bc645cb7b059912";
    private const string QuestCamera = "6a5f857dd29aef042a02380e";
    private const string Bandage = "544fb25a4bdc2dfb738b4567";
    private const string Magazine = "5ac66bea5acfc43b321d4aec";
    private Catalog Catalog => real.Catalog!;

    /// <summary>The recorder in the first slot, a camera in the stash, and the second slot as asked.</summary>
    private static Belongings Owner(string second = "") => Belongings.Parse($$"""
        [
          { "_id": "equipment", "_tpl": "55d7217a4bdc2d86028b456d" },
          { "_id": "stash", "_tpl": "566abbc34bdc2d92178b4576" },
          { "_id": "pockets", "_tpl": "65e080be269cbd5c5005e529", "parentId": "equipment", "slotId": "Pockets" },
          { "_id": "recorder", "_tpl": "6526909b539ee574cb624991", "parentId": "pockets", "slotId": "SpecialSlot1" },
          {{second}}
          { "_id": "camera", "_tpl": "5b4391a586f7745321235ab2", "parentId": "stash", "slotId": "hideout", "location": { "x": 0, "y": 0, "r": 0 } }
        ]
        """, "equipment", "stash");

    private static string Second(string item, string upd = "") => $$"""{ "_id": "second", "_tpl": "{{item}}", "parentId": "pockets", "slotId": "SpecialSlot2" {{upd}} },""";

    private SpecialPlan Plan(Dictionary<string, string> wanted, Belongings? owned = null, bool useStash = true) => SpecialSlots.Plan(wanted, owned ?? Owner(), Catalog, useStash, new HashSet<string>());

    [NeedsItemsFact]
    public void Shows_the_slots_and_what_cannot_leave_them()
    {
        Assert.Equal([new("SpecialSlot1", "recorder", Recorder, false), new("SpecialSlot2", null, null, false), new("SpecialSlot3", null, null, false)], Owner().SpecialSlots(Catalog));
        Assert.False(Owner(Second(Marker)).SpecialSlots(Catalog)[1].Fixed);
        Assert.True(Owner(Second(Eye)).SpecialSlots(Catalog)[1].Fixed);
        Assert.True(Owner(Second(QuestCamera)).SpecialSlots(Catalog)[1].Fixed);
        Assert.True(Owner(Second(Marker, """, "upd": { "PinLockState": "Locked" }""")).SpecialSlots(Catalog)[1].Fixed);
        Assert.False(Owner(Second(Marker, """, "upd": { "PinLockState": "Pinned" }""")).SpecialSlots(Catalog)[1].Fixed);
    }

    [NeedsItemsFact]
    public void Offers_what_each_slot_takes()
    {
        var first = Catalog.ForSpecial(Pockets, "SpecialSlot1").Select(choice => choice.Id).ToList();
        Assert.Contains(Recorder, first);
        Assert.Contains(Camera, first);
        Assert.Contains(Multitool, first);
        Assert.DoesNotContain(first, id => id is Eye or QuestCamera or Bandage);
        Assert.Empty(Catalog.ForSpecial(Pockets, "SpecialSlot9"));
    }

    [NeedsItemsFact]
    public void Uses_the_stash_first_and_moves_instead_of_buying()
    {
        var plan = Plan(new() { ["SpecialSlot1"] = Camera, ["SpecialSlot2"] = Recorder, ["SpecialSlot3"] = Marker });
        Assert.Null(plan.Problem);
        Assert.Equal([new("SpecialSlot1", Camera, "camera"), new("SpecialSlot2", Recorder, "recorder"), new("SpecialSlot3", Marker, null)], plan.Changes);
        Assert.Empty(plan.ToStash);
        Assert.Null(Plan(new() { ["SpecialSlot2"] = Camera }, useStash: false).Changes.Single().Id);
    }

    [NeedsItemsFact]
    public void Empties_a_slot_and_leaves_the_others_alone()
    {
        Assert.Equal(["recorder"], Plan(new() { ["SpecialSlot1"] = "" }).ToStash);
        var same = Plan(new() { ["SpecialSlot1"] = Recorder, ["SpecialSlot3"] = "" });
        Assert.True(same is { Problem: null, Changes.Count: 0, ToStash.Count: 0 });
    }

    [NeedsItemsFact]
    public void Refuses_what_cannot_be_done()
    {
        Assert.NotNull(Plan(new() { ["SpecialSlot2"] = "" }, Owner(Second(Eye))).Problem);
        // Asking for what is there is no change
        Assert.Null(Plan(new() { ["SpecialSlot2"] = Eye }, Owner(Second(Eye))).Problem);
        Assert.NotNull(Plan(new() { ["SpecialSlot2"] = Bandage }).Problem);
        Assert.NotNull(Plan(new() { ["SpecialSlot9"] = Camera }).Problem);
    }

    [NeedsItemsFact]
    public void Only_what_is_missing_is_paid()
    {
        var bill = GearBill.ForPlayer(new PlayerGear { Special = new() { ["SpecialSlot2"] = Camera, ["SpecialSlot3"] = Marker } }, [], Owner(), Catalog, 100, bodyOnly: true);
        Assert.Equal([Marker], bill.Bought.Keys);
        Assert.Equal(Math.Ceiling(Catalog.PriceOf(Marker)), bill.Cost);
    }

    [NeedsItemsFact]
    public void The_player_has_their_own_pockets()
    {
        Assert.Equal(Pockets, Owner().PocketsItem);
        Assert.Equal([(1, 1), (1, 2), (1, 2), (1, 1)], Catalog.GridsOf(Pockets).Select(grid => (grid.Columns, grid.Rows)));

        // A magazine two cells long
        Assert.Equal(new Cells(1, 2), Catalog.SizeOf(Magazine));
        var loadout = new Loadout { Contents = [new(Magazine, Packing.Pockets, "pocket2", 0, 0)] };
        Assert.Single(new Packing(loadout, Catalog).Misplaced);
        Assert.Empty(new Packing(loadout, Catalog, Pockets).Misplaced);

        var plan = Dressing.Plan(loadout, [], Owner(), Catalog);
        var placed = Assert.Single(plan.Added, item => item.Template == Magazine);
        Assert.Equal(("pockets", "pocket2"), (placed.Parent, placed.Slot));
        Assert.DoesNotContain(KitBuilder.Contents(KitBuilder.Build(loadout, Catalog, pockets: Pockets)).Keys, id => id == Pockets);
    }
}
