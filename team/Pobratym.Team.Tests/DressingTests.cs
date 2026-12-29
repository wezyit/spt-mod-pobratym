using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class DressingTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Ak = "5ac4cd105acfc40016339859";
    private const string Paca = "5648a7494bdc2d9d488b4583";
    private const string Rig = "5648a69d4bdc2ded0b8b457b";
    private const string ArmoredRig = "5c0e746986f7741453628fe5";
    private const string Bandage = "544fb25a4bdc2dfb738b4567";
    private const string Grenade = "5710c24ad2720bc3458b45a3";
    private Catalog Catalog => real.Catalog!;

    /// <summary>A PACA, an empty rig and two things in the pockets.</summary>
    private static Belongings Owner() => Belongings.Parse("""
        [
          { "_id": "equipment", "_tpl": "55d7217a4bdc2d86028b456d" },
          { "_id": "stash", "_tpl": "566abbc34bdc2d92178b4576" },
          { "_id": "pockets", "_tpl": "627a4e6b255f7527fb05a0f6", "parentId": "equipment", "slotId": "Pockets" },
          { "_id": "vest", "_tpl": "5648a7494bdc2d9d488b4583", "parentId": "equipment", "slotId": "ArmorVest" },
          { "_id": "rig", "_tpl": "5648a69d4bdc2ded0b8b457b", "parentId": "equipment", "slotId": "TacticalVest" },
          { "_id": "bandage", "_tpl": "544fb25a4bdc2dfb738b4567", "parentId": "pockets", "slotId": "pocket1", "location": { "x": 0, "y": 0, "r": "Horizontal" }, "upd": { "StackObjectsCount": 1 } },
          { "_id": "other", "_tpl": "544fb25a4bdc2dfb738b4567", "parentId": "pockets", "slotId": "pocket2", "location": { "x": 0, "y": 0, "r": 0 } }
        ]
        """, "equipment", "stash");

    [NeedsItemsFact]
    public void What_is_already_there_stays_and_the_rest_gives_way()
    {
        var loadout = new Loadout
        {
            Slots = new() { [GearSlot.TacticalVest] = new(Rig), [GearSlot.FirstPrimaryWeapon] = new(Ak, SpareMagazines: 0) },
            Contents = [new(Bandage, Packing.Pockets, "pocket1", 0, 0), new(Grenade, Packing.Pockets, "pocket2", 0, 0)],
        };
        var plan = Dressing.Plan(loadout, [], Owner(), Catalog);
        Assert.Null(plan.Problem);
        // The vest was not chosen and the rig is the same; only the second pocket has to be emptied
        Assert.Equal(["other"], plan.ToStash);
        Assert.Equal([Ak], plan.Added.Where(item => item.Parent == "equipment").Select(item => item.Template));
        Assert.Equal([Grenade], plan.Added.Where(item => item.Parent == "pockets").Select(item => item.Template));
        Assert.Contains(plan.Added, item => item.Slot == "cartridges" && item.Count > 1);
    }

    [NeedsItemsFact]
    public void What_cannot_be_worn_with_the_new_things_goes_to_the_stash()
    {
        var plan = Dressing.Plan(new Loadout { Slots = new() { [GearSlot.TacticalVest] = new(ArmoredRig) } }, [], Owner(), Catalog);
        Assert.Null(plan.Problem);
        Assert.Equal(["rig", "vest"], plan.ToStash.Order());
        Assert.NotEmpty(plan.Notes);
        // Its plates come with it
        Assert.True(plan.Added.Count > 1);
    }

    [NeedsItemsFact]
    public void Nothing_chosen_is_refused_and_what_has_no_place_is_not_lost()
    {
        Assert.NotNull(Dressing.Plan(new Loadout(), [], Owner(), Catalog).Problem);
        var plan = Dressing.Plan(new Loadout { Supplies = [new(Grenade, 6)] }, [], Owner(), Catalog);
        Assert.Null(plan.Problem);
        Assert.Equal(6, plan.Added.Count(item => item.Template == Grenade));
        Assert.Equal(2, plan.Added.Count(item => item.Parent is null));
    }
}
