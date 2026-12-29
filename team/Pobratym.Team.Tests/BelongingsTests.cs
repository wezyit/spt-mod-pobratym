using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class BelongingsTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Ak = "5ac4cd105acfc40016339859";
    private const string Paca = "5648a7494bdc2d9d488b4583";
    private const string Rig = "5648a69d4bdc2ded0b8b457b";
    private const string Bandage = "544fb25a4bdc2dfb738b4567";
    private const string Tracer = "59e6920f86f77411d82aa167";
    private Catalog Catalog => real.Catalog!;

    /// <summary>A rifle with one attachment and rounds, a worn vest, one in the stash, and a rig with a bandage inside.</summary>
    private static Belongings Owner() => Belongings.Parse("""
        [
          { "_id": "equipment", "_tpl": "55d7217a4bdc2d86028b456d" },
          { "_id": "stash", "_tpl": "566abbc34bdc2d92178b4576" },
          { "_id": "quest", "_tpl": "566abbc34bdc2d92178b4576" },
          { "_id": "rifle", "_tpl": "5ac4cd105acfc40016339859", "parentId": "stash", "slotId": "hideout", "location": { "x": 0, "y": 0, "r": 0 }, "upd": { "Repairable": { "Durability": 71, "MaxDurability": 90 } } },
          { "_id": "magazine", "_tpl": "5ac66bea5acfc43b321d4aec", "parentId": "rifle", "slotId": "mod_magazine" },
          { "_id": "rounds", "_tpl": "56dff026d2720bb8668b4567", "parentId": "magazine", "slotId": "cartridges", "location": 0, "upd": { "StackObjectsCount": 30 } },
          { "_id": "wornvest", "_tpl": "5648a7494bdc2d9d488b4583", "parentId": "equipment", "slotId": "ArmorVest" },
          { "_id": "vest", "_tpl": "5648a7494bdc2d9d488b4583", "parentId": "stash", "slotId": "hideout" },
          { "_id": "questvest", "_tpl": "5648a7494bdc2d9d488b4583", "parentId": "quest", "slotId": "hideout" },
          { "_id": "rig", "_tpl": "5648a69d4bdc2ded0b8b457b", "parentId": "stash", "slotId": "hideout" },
          { "_id": "bandage", "_tpl": "544fb25a4bdc2dfb738b4567", "parentId": "rig", "slotId": "1", "location": { "x": 0, "y": 0, "r": 0 } }
        ]
        """, "equipment", "stash");

    [NeedsItemsFact]
    public void Offers_what_is_in_the_stash_and_marks_what_is_worn()
    {
        Assert.Equal(["vest"], Owner().For(GearSlot.ArmorVest, Catalog, worn: false).Select(choice => choice.Id));
        Assert.Equal([true, false], Owner().For(GearSlot.ArmorVest, Catalog, worn: true).Select(choice => choice.Worn).OrderDescending());
        Assert.Equal(1, Owner().CountInStash(Bandage));
        Assert.Contains(Owner().Supplies(SupplyKind.Medicine, Catalog), supply => supply.Item.Id == Bandage && supply.Count == 1);
    }

    [NeedsItemsFact]
    public void A_teammate_gets_the_players_own_rifle_as_it_is_and_nobody_else_can_have_it()
    {
        var loadout = new Loadout { Slots = new() { [GearSlot.FirstPrimaryWeapon] = new(Ak, SpareMagazines: 1), [GearSlot.TacticalVest] = new(Rig) }, Supplies = [new(Bandage, 2)] };
        var lending = new Lending(Owner());
        var first = KitBuilder.Build(loadout, Catalog, lending);

        var rifle = first.Items.Single(item => item.Template == Ak);
        Assert.Equal(71, rifle.State!.Value.GetProperty("Repairable").GetProperty("Durability").GetInt32());
        // Only the magazine is mounted on it, not the parts of the ready-made build
        Assert.Equal(["mod_magazine"], first.Items.Where(item => item.Parent == rifle.Id && item.Slot!.StartsWith("mod_")).Select(item => item.Slot));
        // The rounds it is loaded with; one bandage out of two
        Assert.All(first.Items.Where(item => item.Slot == "cartridges"), round => Assert.Equal("56dff026d2720bb8668b4567", round.Template));
        Assert.Single(first.Items, item => item.Template == Bandage);
        Assert.Single(first.Problems);
        Assert.DoesNotContain(first.Items, item => item.Id is "rifle" or "rig");

        var second = KitBuilder.Build(loadout, Catalog, lending);
        Assert.DoesNotContain(second.Items, item => item.Template is Ak or Rig or Bandage);
        Assert.Equal(3, second.Problems.Count);
    }

    [NeedsItemsFact]
    public void Rounds_that_are_not_owned_are_refused()
    {
        var kit = KitBuilder.Build(new Loadout { Slots = new() { [GearSlot.FirstPrimaryWeapon] = new(Ak, Ammo: Tracer) } }, Catalog, new Lending(Owner()));
        Assert.DoesNotContain(kit.Items, item => item.Template == Tracer);
        Assert.NotEmpty(kit.Problems);
    }

    [NeedsItemsFact]
    public void The_player_wears_the_one_they_picked_or_keeps_the_one_they_have()
    {
        var picked = Wardrobe.Choose(new Loadout { Slots = new() { [GearSlot.ArmorVest] = new(Paca, Owned: "vest"), [GearSlot.FirstPrimaryWeapon] = new(Ak) } }, Owner(), Catalog);
        Assert.Null(picked.Problem);
        Assert.Equal("vest", picked.Chosen[GearSlot.ArmorVest]);
        Assert.Equal("rifle", picked.Chosen[GearSlot.FirstPrimaryWeapon]);

        Assert.Equal("wornvest", Wardrobe.Choose(new Loadout { Slots = new() { [GearSlot.ArmorVest] = new(Paca) } }, Owner(), Catalog).Chosen[GearSlot.ArmorVest]);
        Assert.NotNull(Wardrobe.Choose(new Loadout { Slots = new() { [GearSlot.Headwear] = new("5a7c4850e899ef00150be885") } }, Owner(), Catalog).Problem);
        Assert.NotNull(Wardrobe.Choose(new Loadout { Slots = new() { [GearSlot.FirstPrimaryWeapon] = new(Ak), [GearSlot.SecondPrimaryWeapon] = new(Ak) } }, Owner(), Catalog).Problem);
        Assert.NotNull(Wardrobe.Choose(new Loadout(), Owner(), Catalog).Problem);
    }

    [NeedsItemsFact]
    public void What_the_player_wears_becomes_a_loadout_that_builds_the_same_things()
    {
        const string magazine = "5ac66bea5acfc43b321d4aec";
        const string round = "56dff026d2720bb8668b4567";
        var owner = Belongings.Parse($$"""
            [
              { "_id": "equipment", "_tpl": "55d7217a4bdc2d86028b456d" },
              { "_id": "stash", "_tpl": "566abbc34bdc2d92178b4576" },
              { "_id": "pockets", "_tpl": "627a4e6b255f7527fb05a0f6", "parentId": "equipment", "slotId": "Pockets" },
              { "_id": "bandage", "_tpl": "{{Bandage}}", "parentId": "pockets", "slotId": "pocket3", "location": { "x": 0, "y": 0, "r": 0 } },
              { "_id": "rig", "_tpl": "5ca20abf86f77418567a43f2", "parentId": "equipment", "slotId": "TacticalVest" },
              { "_id": "full", "_tpl": "{{magazine}}", "parentId": "rig", "slotId": "1", "location": { "x": 0, "y": 0, "r": "Horizontal" } },
              { "_id": "fullrounds", "_tpl": "{{Tracer}}", "parentId": "full", "slotId": "cartridges", "location": 0, "upd": { "StackObjectsCount": 30 } },
              { "_id": "empty", "_tpl": "{{magazine}}", "parentId": "rig", "slotId": "2", "location": { "x": 0, "y": 0, "r": 0 } },
              { "_id": "rifle", "_tpl": "{{Ak}}", "parentId": "equipment", "slotId": "FirstPrimaryWeapon" },
              { "_id": "loaded", "_tpl": "{{magazine}}", "parentId": "rifle", "slotId": "mod_magazine" },
              { "_id": "rounds", "_tpl": "{{round}}", "parentId": "loaded", "slotId": "cartridges", "location": 0, "upd": { "StackObjectsCount": 30 } },
              { "_id": "stashed", "_tpl": "{{Bandage}}", "parentId": "stash", "slotId": "hideout", "location": { "x": 0, "y": 0, "r": 0 } }
            ]
            """, "equipment", "stash");

        var now = owner.Wearing(Catalog, []);
        var rifle = now.Loadout.Slots[GearSlot.FirstPrimaryWeapon];
        Assert.Equal("rifle", rifle.Owned);
        Assert.Equal(round, rifle.Ammo);
        Assert.Equal([new BuildPart("mod_magazine", magazine)], Assert.Single(now.NewBuilds).Parts);
        Assert.Equal(now.NewBuilds[0].Id, rifle.Build);
        Assert.Equal(new Content(Bandage, "Pockets", "pocket3", 0, 0), now.Loadout.Contents.Single(content => content.Item == Bandage));
        Assert.Equal([Tracer, ""], now.Loadout.Contents.Where(content => content.Item == magazine).Select(content => content.Ammo));
        Assert.All(now.Loadout.Contents, content => Assert.Null(content.Loads));
        Assert.Empty(new Packing(now.Loadout, Catalog).Misplaced);

        // Saved once, then found again
        var again = owner.Wearing(Catalog, now.NewBuilds);
        Assert.Empty(again.NewBuilds);
        Assert.Equal(rifle.Build, again.Loadout.Slots[GearSlot.FirstPrimaryWeapon].Build);
    }

    [NeedsItemsFact]
    public void A_worn_magazine_keeps_its_mixed_rounds_in_order()
    {
        var owner = Belongings.Parse($$"""
            [
              { "_id": "equipment", "_tpl": "55d7217a4bdc2d86028b456d" },
              { "_id": "stash", "_tpl": "566abbc34bdc2d92178b4576" },
              { "_id": "pockets", "_tpl": "627a4e6b255f7527fb05a0f6", "parentId": "equipment", "slotId": "Pockets" },
              { "_id": "mag", "_tpl": "5ac66bea5acfc43b321d4aec", "parentId": "pockets", "slotId": "pocket1", "location": { "x": 0, "y": 0, "r": 0 } },
              { "_id": "top", "_tpl": "{{Tracer}}", "parentId": "mag", "slotId": "cartridges", "location": 1, "upd": { "StackObjectsCount": 3 } },
              { "_id": "bottom", "_tpl": "59e655cb86f77411dc52a77b", "parentId": "mag", "slotId": "cartridges", "location": 0, "upd": { "StackObjectsCount": 12 } }
            ]
            """, "equipment", "stash");
        Assert.Equal([new Load("59e655cb86f77411dc52a77b", 12), new Load(Tracer, 3)], Assert.Single(owner.Wearing(Catalog, []).Loadout.Contents).Loads!);
    }

    [Fact]
    public void A_profile_without_a_character_is_refused()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        Directory.CreateDirectory(Path.Combine(folder, "user", "profiles"));
        File.WriteAllText(Path.Combine(folder, "user", "profiles", "new.json"), """{ "characters": { "pmc": {} } }""");
        Assert.Throws<JsonException>(() => Belongings.Load(folder, "new"));
        Directory.Delete(folder, true);
    }
}
