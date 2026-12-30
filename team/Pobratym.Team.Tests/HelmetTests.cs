using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class HelmetTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Caiman = "68a9b3ca0a9c4f9398032c46", Mandible = "68a9b6c8d3a061d8b6058346", Applique = "68a9b601863d2a71fa0494ae", Visor = "5f60bf4558eff926626a60f2";
    private const string Wilcox = "689b8883b49f27df1c0873f8", Dovetail = "5a16b93dfcdbcbcae6687261", Pvs14 = "57235b6f24597759bf5a30f1";
    private const string Body = """
        { "_id": "equipment", "_tpl": "55d7217a4bdc2d86028b456d" }, { "_id": "stash", "_tpl": "566abbc34bdc2d92178b4576" },
        { "_id": "pockets", "_tpl": "627a4e6b255f7527fb05a0f6", "parentId": "equipment", "slotId": "Pockets" }
        """;
    private Catalog Catalog => real.Catalog!;
    private Armory Armory => new(Catalog);

    private WeaponBuild Night => new()
    {
        Name = "Notte",
        Weapon = Caiman,
        Parts = [new("mod_equipment_000", Mandible), new("mod_equipment_002", Applique), new("mod_nvg", Wilcox), new("mod_nvg/mod_nvg", Dovetail), new("mod_nvg/mod_nvg/mod_nvg", Pvs14)],
    };

    private static Loadout Wearing(string helmet, string? build, string? glasses = null)
    {
        var loadout = new Loadout { Slots = new() { [GearSlot.Headwear] = new Gear(helmet, build) } };
        if (glasses is not null)
        {
            loadout.Slots[GearSlot.Eyewear] = new Gear(glasses);
        }

        return loadout;
    }

    private static Belongings Read(string more) => Belongings.Parse($"[{Body},{more}]", "equipment", "stash");

    [NeedsItemsFact]
    public void Every_helmet_can_be_put_together_and_keeps_what_is_sewn_in()
    {
        foreach (var helmet in Catalog.For(GearSlot.Headwear))
        {
            var build = Armory.New(helmet.Id);
            Assert.Empty(Armory.Check(build));
            Assert.All(build.Parts, part => Assert.StartsWith("mod_", part.Place));
            var standard = KitBuilder.Build(Wearing(helmet.Id, null), Catalog);
            var own = KitBuilder.Build(Wearing(helmet.Id, build.Id), Catalog, builds: [build]);
            Assert.Empty(own.Problems);
            Assert.Equal(standard.Items.Select(item => (item.Template, item.Slot?.ToLowerInvariant())).Order(), own.Items.Select(item => (item.Template, item.Slot?.ToLowerInvariant())).Order());

            // Bare, it still protects
            build.Parts.Clear();
            var bare = KitBuilder.Build(Wearing(helmet.Id, build.Id), Catalog, builds: [build]).Items.Single(item => item.Template == helmet.Id);
            Assert.True(bare.Exact);
            Assert.All(Armory.HelmetOf(build)!.Zones, zone => Assert.All(zone.Classes, level => Assert.InRange(level, 1, 6)));
        }
    }

    [NeedsItemsFact]
    public void The_parts_reach_the_kit_one_on_the_other()
    {
        var kit = KitBuilder.Build(Wearing(Caiman, "111111111111111111111111"), Catalog, builds: [With(Night, "111111111111111111111111")]);
        Assert.Empty(kit.Problems);
        string? On(string part) => kit.Items.Single(item => item.Id == kit.Items.Single(item => item.Template == part).Parent).Template;
        Assert.Equal((Dovetail, Wilcox, Caiman, Caiman), (On(Pvs14), On(Dovetail), On(Wilcox), On(Mandible)));
        Assert.Contains(kit.Items, item => item.Slot == "Helmet_top");

        var stats = Armory.HelmetOf(Night)!;
        Assert.Equal((3.72, -9, -8), (stats.Weight, stats.Ergonomics, stats.Turning));
        Assert.Equal(["Sopra 4,3", "Nuca 4,3", "Viso ", "Occhi ", "Orecchie ", "Mandibola 2"], stats.Zones.Select(zone => $"{zone.Name} {string.Join(',', zone.Classes)}"));
    }

    [NeedsItemsFact]
    public void A_visor_leaves_no_room_for_glasses()
    {
        var build = Holding(Visor)!;
        var glasses = Catalog.For(GearSlot.Eyewear)[0].Id;
        var kit = KitBuilder.Build(Wearing(build.Weapon, build.Id, glasses), Catalog, builds: [build]);
        Assert.DoesNotContain(kit.Items, item => item.Template == glasses);
        Assert.Single(kit.Problems);
        Assert.Contains(GearSlot.Eyewear, Armory.HelmetOf(build)!.Blocks);

        // The ones they have on go to the stash
        var plan = Dressing.Plan(Wearing(build.Weapon, build.Id), [build], Read($$"""{ "_id": "glasses", "_tpl": "{{glasses}}", "parentId": "equipment", "slotId": "Eyewear" }"""), Catalog);
        Assert.Equal(["glasses"], plan.ToStash);
    }

    [NeedsItemsFact]
    public void One_of_their_own_gets_just_the_chosen_parts()
    {
        var night = With(Night, "111111111111111111111111");
        var owned = Read($$"""
            { "_id": "helmet", "_tpl": "{{Caiman}}", "parentId": "stash", "slotId": "hideout", "location": { "x": 0, "y": 0, "r": 0 } },
            { "_id": "applique", "_tpl": "{{Applique}}", "parentId": "helmet", "slotId": "mod_equipment_002" },
            { "_id": "mandible", "_tpl": "{{Mandible}}", "parentId": "stash", "slotId": "hideout", "location": { "x": 4, "y": 0, "r": 0 } }
            """);
        var plan = Reuse.Of(Dressing.Plan(Wearing(Caiman, night.Id), [night], owned, Catalog), owned, Catalog);
        Assert.Equal(["applique", "helmet", "mandible"], plan.Moved.Select(item => item.Id).Order());
        Assert.Equal(1, plan.Bought[Pvs14]);
        Assert.False(plan.Bought.ContainsKey(Applique));

        // Bare: what is on it comes off and stays theirs
        night.Parts.Clear();
        plan = Reuse.Of(Dressing.Plan(Wearing(Caiman, night.Id), [night], owned, Catalog), owned, Catalog);
        Assert.Equal(["applique"], plan.ToStash);

        // The standard one leaves the player's as it is
        plan = Reuse.Of(Dressing.Plan(Wearing(Caiman, null), [], owned, Catalog), owned, Catalog);
        Assert.Empty(plan.ToStash);
    }

    [NeedsItemsFact]
    public void The_helmet_they_wear_becomes_a_build_only_when_it_is_not_the_standard_one()
    {
        string Worn(string more) => $$"""
            { "_id": "helmet", "_tpl": "{{Caiman}}", "parentId": "equipment", "slotId": "Headwear" },
            {{string.Join(",\n", KitBuilder.Build(Wearing(Caiman, null), Catalog).Items.Where(item => item.Slot?.StartsWith("Helmet_") == true).Select(item => $$"""{ "_id": "{{item.Id}}", "_tpl": "{{item.Template}}", "parentId": "helmet", "slotId": "{{item.Slot}}" }"""))}}{{more}}
            """;
        var plain = Read(Worn("")).Wearing(Catalog, []);
        Assert.Empty(plain.NewBuilds);
        Assert.Null(plain.Loadout.Slots[GearSlot.Headwear].Build);

        var changed = Read(Worn($$""", { "_id": "applique", "_tpl": "{{Applique}}", "parentId": "helmet", "slotId": "mod_equipment_002" }""")).Wearing(Catalog, []);
        Assert.Equal([new BuildPart("mod_equipment_002", Applique)], Assert.Single(changed.NewBuilds).Parts);
        Assert.Equal(changed.NewBuilds[0].Id, changed.Loadout.Slots[GearSlot.Headwear].Build);
        Assert.Empty(changed.Differences);
    }

    private static WeaponBuild With(WeaponBuild build, string id)
    {
        build.Id = id;
        return build;
    }

    /// <summary>A helmet with this part on it, on another part if it must.</summary>
    private WeaponBuild? Holding(string part)
    {
        foreach (var helmet in Catalog.For(GearSlot.Headwear))
        {
            var bare = new WeaponBuild { Weapon = helmet.Id };
            foreach (var slot in Catalog.PartsOf(helmet.Id).Where(slot => slot.Name.StartsWith("mod_")))
            {
                if (Catalog.PartsFor(helmet.Id, slot.Name).Any(choice => choice.Id == part))
                {
                    return Armory.Mount(bare, slot.Name, part);
                }

                foreach (var first in Catalog.PartsFor(helmet.Id, slot.Name))
                {
                    if (Catalog.PartsOf(first.Id).FirstOrDefault(inner => Catalog.PartsFor(first.Id, inner.Name).Any(choice => choice.Id == part)) is { } inner)
                    {
                        return Armory.Mount(Armory.Mount(bare, slot.Name, first.Id), $"{slot.Name}/{inner.Name}", part);
                    }
                }
            }
        }

        return null;
    }
}
