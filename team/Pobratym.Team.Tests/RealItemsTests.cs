using System.Text.Json;
using System.Text.Json.Nodes;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class RealItems
{
    public static readonly string? Folder = Environment.GetEnvironmentVariable("SPT_RUNTIME");
    public Catalog? Catalog { get; } = Folder is null ? null : Catalog.Load(Folder);
}

public sealed class NeedsItemsFactAttribute : FactAttribute
{
    public NeedsItemsFactAttribute() => Skip = RealItems.Folder is null ? "SPT_RUNTIME is not set." : null;
}

public sealed class RealItemsTests(RealItems real) : IClassFixture<RealItems>
{
    private Catalog Catalog => real.Catalog!;

    [NeedsItemsFact]
    public void Every_slot_offers_something_with_a_name() => Assert.All(Enum.GetValues<GearSlot>(), slot =>
    {
        var choices = Catalog.For(slot);
        Assert.NotEmpty(choices);
        Assert.All(choices, choice => Assert.False(string.IsNullOrWhiteSpace(choice.Name)));
    });

    [NeedsItemsFact]
    public void The_starter_squads_have_no_problems() => Assert.All(Squad.Starter().Teammates.Concat(Squad.Starter().Scavs), mate =>
    {
        var kit = KitBuilder.Build(mate.Loadout, Catalog);
        Assert.Empty(kit.Problems);
        AssertSound(kit);
    });

    [NeedsItemsFact]
    public void Every_weapon_and_build_loads()
    {
        foreach (var slot in new[] { GearSlot.FirstPrimaryWeapon, GearSlot.Holster })
        {
            foreach (var weapon in Catalog.For(slot))
            {
                foreach (var build in Catalog.Builds(weapon.Id))
                {
                    var kit = KitBuilder.Build(new Loadout { Slots = new() { [slot] = new Gear(weapon.Id, build.Id), [GearSlot.TacticalVest] = new Gear("5648a69d4bdc2ded0b8b457b") } }, Catalog);
                    Assert.True(kit.Problems.All(problem => problem.StartsWith("Non c'è posto")), $"{weapon.Name} {build.Name}: {string.Join(' ', kit.Problems)}");
                    AssertSound(kit);
                    // Something to shoot, in the gun and not only in the pockets
                    var gun = kit.Items.Single(item => item.Slot == slot.ToString());
                    Assert.True(kit.Items.Any(item => item.Slot is { } name && (name.StartsWith("patron") || name.StartsWith("camora") || name == "cartridges") && IsInside(kit, item, gun.Id)), $"{weapon.Name} is empty");
                }
            }
        }
    }

    [NeedsItemsFact]
    public void Every_wearable_builds() => Assert.All(Enum.GetValues<GearSlot>().Where(slot => !Catalog.IsWeapon(slot)), slot =>
        Assert.All(Catalog.For(slot), choice =>
        {
            var kit = KitBuilder.Build(new Loadout { Slots = new() { [slot] = new Gear(choice.Id) } }, Catalog);
            Assert.Empty(kit.Problems);
            AssertSound(kit);
        }));

    [NeedsItemsFact]
    public void An_armoured_rig_leaves_the_vest_out()
    {
        var rig = Catalog.For(GearSlot.TacticalVest).First(choice => choice.Armor > 0);
        var kit = KitBuilder.Build(new Loadout { Slots = new() { [GearSlot.TacticalVest] = new Gear(rig.Id), [GearSlot.ArmorVest] = new Gear("5c0e51be86f774598e797894") } }, Catalog);
        Assert.Contains(kit.Problems, problem => problem.Contains("insieme"));
        Assert.Single(kit.Items, item => item.Slot is "ArmorVest" or "TacticalVest");
    }

    [NeedsItemsFact]
    public void What_does_not_fit_or_exist_is_left_out_and_said()
    {
        var kit = KitBuilder.Build(new Loadout
        {
            Slots = new() { [GearSlot.Headwear] = new Gear("5ac4cd105acfc40016339859"), [GearSlot.Backpack] = new Gear("000000000000000000000000") },
            Supplies = [new Supply("5751a25924597722c463c472", 15)],
        }, Catalog);
        Assert.Equal(3, kit.Problems.Count);
        AssertSound(kit);
    }

    private static bool IsInside(Kit kit, KitItem item, string container)
    {
        for (var current = item; current is not null; current = kit.Items.FirstOrDefault(other => other.Id == current.Parent))
        {
            if (current.Parent == container)
            {
                return true;
            }
        }

        return false;
    }

    private static void AssertSound(Kit kit)
    {
        var ids = kit.Items.Select(item => item.Id).ToHashSet();
        Assert.Equal(kit.Items.Count, ids.Count);
        Assert.All(kit.Items, item => Assert.True(item.Id == kit.EquipmentId || (item.Parent is not null && ids.Contains(item.Parent)), $"{item.Template} hangs on nothing"));
        Assert.All(kit.Items, item => Assert.True(item.Count > 0));
    }

    [NeedsItemsFact]
    public void A_picture_shows_the_item_first_and_each_part_on_its_holder()
    {
        const string m4 = "5447a9cd4bdc2dbd208b4567";
        var pieces = Catalog.ModelOf(m4);
        Assert.Equal(Catalog.PrefabOf(m4), pieces[0].Model);
        Assert.Null(pieces[0].Parent);
        Assert.True(pieces.Count > 5);
        for (var i = 1; i < pieces.Count; i++)
        {
            Assert.Contains(pieces.Take(i), holder => holder.Id == pieces[i].Parent);
        }

        Assert.NotEqual(pieces.Select(piece => piece.Model), Catalog.ModelOf(m4, Catalog.Builds(m4)[1].Id).Select(piece => piece.Model));
        Assert.Single(Catalog.ModelOf(Catalog.PartsFor(m4, "mod_pistol_grip")[0].Id));
        Assert.Empty(Catalog.ModelOf("nothing"));
        Assert.Empty(Catalog.ModelOf(m4, "nothing"));
    }

    [NeedsItemsFact]
    public void A_weapon_says_what_fits_on_it()
    {
        const string m4 = "5447a9cd4bdc2dbd208b4567";
        Assert.Contains(new PartSlot("mod_pistol_grip", true), Catalog.PartsOf(m4));
        var grips = Catalog.PartsFor(m4, "mod_pistol_grip");
        Assert.NotEmpty(grips);
        Assert.Empty(Catalog.PartsFor(m4, "mod_nothing"));
        Assert.EndsWith(".bundle", Catalog.PrefabOf(grips[0].Id));
    }

    [NeedsItemsFact]
    public void The_list_saved_by_the_server_adds_items_of_other_mods()
    {
        const string paca = "5648a7494bdc2d9d488b4583";
        const string modded = "aaaaaaaaaaaaaaaaaaaaaaaa";
        var database = Path.Combine(RealItems.Folder!, "SPT_Data", "database");
        JsonNode Read(params string[] path) => JsonNode.Parse(File.ReadAllText(Path.Combine([database, .. path])))!;
        var items = Read("templates", "items.json");
        var copy = items[paca]!.DeepClone();
        copy["_id"] = modded;
        items[modded] = copy;
        var handbook = Read("templates", "handbook.json");
        var listed = handbook["Items"]!.AsArray().First(item => (string)item!["Id"]! == paca)!.DeepClone();
        listed["Id"] = modded;
        handbook["Items"]!.AsArray().Add(listed);
        Dictionary<string, string> Names(string language) => Read("locales", "global", language + ".json").Deserialize<Dictionary<string, string>>()!;
        var english = Names("en");
        english[modded + " Name"] = "Modded vest";

        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            Catalog.Save(folder, items.ToJsonString(), Read("globals.json")["ItemPresets"]!.ToJsonString(), handbook.ToJsonString(), Read("templates", "customization.json").ToJsonString(),
                new Dictionary<string, Dictionary<string, string>> { ["it"] = Names("it"), ["en"] = english });
            // Always from SPT_Data, even when SPT_RUNTIME has a list saved by its server
            var original = Catalog.Load(RealItems.Folder!, modFolder: "nowhere");
            // Nothing but the saved file: SPT_Data is not in this folder
            var saved = Catalog.Load(folder, modFolder: folder);

            Assert.Contains(saved.For(GearSlot.ArmorVest), choice => choice is { Id: modded, Name: "Modded vest" });
            foreach (var slot in Enum.GetValues<GearSlot>())
            {
                Assert.Equal(original.For(slot), saved.For(slot).Where(choice => choice.Id != modded));
            }

            Assert.Equal(original.CategoryOf(paca), saved.CategoryOf(modded));
            Assert.Equal(original.Clothes(ClothingKind.Upper, "Usec"), saved.Clothes(ClothingKind.Upper, "Usec"));
            Assert.All(Squad.Starter().Teammates, mate => Assert.Equal(
                KitBuilder.Build(mate.Loadout, original).Items.Count, KitBuilder.Build(mate.Loadout, saved).Items.Count));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [NeedsItemsFact]
    public void Unpacked_for_the_player_nothing_is_lost_but_the_body() => Assert.All(Squad.Starter().Teammates, mate =>
    {
        var kit = KitBuilder.Build(mate.Loadout, Catalog);
        var loose = KitBuilder.Unpack(kit);
        Assert.Equal(kit.Items.Count - 3, loose.Count);
        var ids = loose.Select(item => item.Id).ToHashSet();
        Assert.All(loose, item => Assert.True(item.Parent is null || ids.Contains(item.Parent)));
        Assert.Contains(loose, item => item.Parent is null && item.Template == mate.Loadout.Slots[GearSlot.FirstPrimaryWeapon].Item);
    });
}
