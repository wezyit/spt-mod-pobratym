using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class PackingTests(RealItems real) : IClassFixture<RealItems>
{
    private const string M60 = "65fb023261d5829b2d090755";
    private const string M60Box = "660ea4453786cc0af808a1be";
    private const string Rig = "5648a69d4bdc2ded0b8b457b";
    private const string Backpack = "56e335e4d2720b6c058b456d";
    private const string Bandage = "544fb25a4bdc2dfb738b4567";
    private const string Korund = "5c0e51be86f774598e797894";

    private Catalog Catalog => real.Catalog!;

    /// <summary>Michele's own: only narrow compartments, and no backpack.</summary>
    [NeedsItemsFact]
    public void A_box_too_wide_for_the_rig_is_said_before_the_raid_and_delivered_apart()
    {
        var loadout = new Loadout { Slots = new() { [GearSlot.FirstPrimaryWeapon] = new Gear(M60) } };
        Assert.Equal(M60Box, Assert.Single(Catalog.MagazinesFor(M60)).Id);
        Assert.Equal(new Cells(2, 2), Catalog.SizeOf(M60Box));
        Assert.False(new Packing(loadout, Catalog).CouldFit(M60Box));

        var raid = KitBuilder.Build(loadout, Catalog);
        Assert.Single(raid.Items, item => item.Template == M60Box);
        Assert.Contains(raid.Problems, problem => problem.EndsWith("ne entrano 0."));

        var delivered = KitBuilder.Unpack(KitBuilder.Build(loadout, Catalog, loose: true));
        var boxes = delivered.Where(item => item.Template == M60Box && item.Parent is null).ToArray();
        Assert.Equal(3, boxes.Length);
        Assert.All(boxes, box => Assert.Contains(delivered, round => round.Parent == box.Id && round.Slot == "cartridges"));

        loadout.Slots[GearSlot.Backpack] = new Gear(Backpack);
        Assert.Equal("Backpack", new Packing(loadout, Catalog).FirstRoom(M60Box)?.Container);
        Assert.Empty(KitBuilder.Build(loadout, Catalog).Problems);
    }

    [NeedsItemsFact]
    public void Things_stay_where_they_were_put()
    {
        var grid = Catalog.GridsOf(Backpack)[0];
        var loadout = new Loadout
        {
            Slots = new() { [GearSlot.Backpack] = new Gear(Backpack), [GearSlot.TacticalVest] = new Gear(Rig) },
            Contents = [new Content(M60Box, "Backpack", grid.Name, 1, 1, Ammo: "58dd3ad986f77403051cba8f"), new Content(Bandage, "Pockets", "pocket2", 0, 0)],
        };
        var packing = new Packing(loadout, Catalog);
        Assert.Empty(packing.Misplaced);
        Assert.False(packing.Fits(Bandage, "Backpack", grid.Name, 2, 2));
        Assert.True(packing.Fits(Bandage, "Backpack", grid.Name, 0, 0));
        Assert.False(packing.Fits(Bandage, "Backpack", grid.Name, grid.Columns, 0));
        Assert.False(packing.Fits(Bandage, "Backpack", grid.Name, -1, 0));
        Assert.False(packing.Fits(Bandage, "Nowhere", grid.Name, 0, 0));

        var kit = KitBuilder.Build(loadout, Catalog);
        Assert.Empty(kit.Problems);
        var box = kit.Items.Single(item => item.Template == M60Box);
        Assert.Equal(new KitPlace(1, 1, false), box.Place);
        Assert.Equal(kit.Items.Single(item => item.Slot == "Backpack").Id, box.Parent);
        Assert.Equal(100, kit.Items.Where(item => item.Parent == box.Id).Sum(item => item.Count));
        Assert.Equal("pocket2", kit.Items.Single(item => item.Template == Bandage).Slot);

        // Without the backpack the box has no place left; the bandage keeps its own
        loadout.Slots.Remove(GearSlot.Backpack);
        Assert.Equal(M60Box, Assert.Single(new Packing(loadout, Catalog).Misplaced).Item);
        Assert.Contains(KitBuilder.Build(loadout, Catalog).Items, item => item.Template == Bandage);
    }

    [NeedsItemsFact]
    public void Nothing_overlaps_when_everything_is_packed_together()
    {
        var mate = Squad.Starter().Teammates[1];
        mate.Loadout.Contents = [new Content(Bandage, "TacticalVest", Catalog.GridsOf(mate.Loadout.Slots[GearSlot.TacticalVest].Item)[0].Name, 0, 0)];
        var kit = KitBuilder.Build(mate.Loadout, Catalog);
        var cells = kit.Items.Where(item => item.Place is not null).SelectMany(item =>
        {
            var size = Catalog.SizeOf(item.Template);
            var (width, height) = item.Place!.Turned ? (size.Height, size.Width) : (size.Width, size.Height);
            return Enumerable.Range(0, width * height).Select(i => (item.Parent, item.Slot, X: item.Place.X + i % width, Y: item.Place.Y + i / width));
        }).ToArray();
        Assert.NotEmpty(cells);
        Assert.Equal(cells.Length, cells.Distinct().Count());
    }

    [NeedsItemsFact]
    public void Plates_can_be_changed_or_taken_out_but_not_the_inserts()
    {
        var vest = Catalog.For(GearSlot.ArmorVest).First(choice => Catalog.PlatesOf(choice.Id).Any(place => place.Standard is not null)).Id;
        var place = Catalog.PlatesOf(vest).First(place => place.Standard is not null);
        Assert.DoesNotContain(Catalog.PlatesOf(vest), slot => slot.Name.StartsWith("Soft", StringComparison.OrdinalIgnoreCase));
        var other = Catalog.PartsFor(vest, place.Name).First(choice => choice.Id != place.Standard).Id;

        Kit With(string plate) => KitBuilder.Build(new Loadout { Slots = new() { [GearSlot.ArmorVest] = new Gear(vest) { Plates = new() { [place.Name] = plate } } } }, Catalog);
        Assert.Equal(other, With(other).Items.Single(item => item.Slot == place.Name).Template);
        Assert.DoesNotContain(With("").Items, item => item.Slot == place.Name);
        Assert.Contains(With("").Items, item => item.Slot?.StartsWith("Soft", StringComparison.OrdinalIgnoreCase) == true);
        var wrong = With(Bandage);
        Assert.Single(wrong.Problems);
        Assert.Equal(place.Standard, wrong.Items.Single(item => item.Slot == place.Name).Template);
    }

    [NeedsItemsFact]
    public void Every_thing_that_can_be_carried_has_a_category_with_a_name()
    {
        var all = Catalog.Carriable();
        Assert.True(all.Count > 3000);
        Assert.All(all, choice => Assert.NotEmpty(Catalog.CategoryOf(choice.Id)));
        Assert.Equal(2, Catalog.CategoryOf(Backpack).Count);
        // A rifle with its stock and magazine is bigger than its receiver
        Assert.True(Catalog.SizeOf("5447a9cd4bdc2dbd208b4567").Width > 2);
        Assert.True(Catalog.GridsOf(Korund).Count == 0 && Catalog.PocketGrids.Count == 4);
    }

    [NeedsItemsFact]
    public void Each_side_has_its_clothes_and_nobody_a_boss_face()
    {
        foreach (var side in new[] { "Usec", "Bear", "Savage" })
        {
            foreach (var kind in Enum.GetValues<ClothingKind>())
            {
                var choices = Catalog.Clothes(kind, side);
                Assert.NotEmpty(choices);
                Assert.All(choices, choice => Assert.False(string.IsNullOrWhiteSpace(choice.Name)));
                Assert.True(kind != ClothingKind.Head || choices.All(choice => choice.Model?.Contains("boss", StringComparison.OrdinalIgnoreCase) != true));
            }
        }

        // The pictures in the menu ask for the garment by its id
        Assert.All(Enum.GetValues<ClothingKind>().SelectMany(kind => Catalog.Clothes(kind, "Usec").Where(choice => choice.Model is not null)),
            choice => Assert.Equal([Catalog.Skeleton, choice.Model!], Catalog.ModelOf(choice.Id).Select(piece => piece.Model)));

        var outfit = new Outfit { Upper = Catalog.Clothes(ClothingKind.Upper, "Usec")[0].Id, Head = Catalog.Clothes(ClothingKind.Head, "Usec")[0].Id, Lower = "nothing" };
        var body = Catalog.BodyOf(outfit, "Usec");
        Assert.True(body is { Head: not null, Body: not null, Hands: not null, Feet: null });
    }

    [NeedsItemsFact]
    public void A_magazine_can_be_half_full_or_mixed()
    {
        const string magazine = "5ac66bea5acfc43b321d4aec";
        var ammo = Catalog.AmmoIn(magazine).Select(choice => choice.Id).ToArray();
        Assert.Equal(30, Catalog.CapacityOf(magazine));
        Assert.True(ammo.Length > 5);
        Assert.All(ammo, id => Assert.True(Catalog.StatsOfRound(id) is { Damage: > 0, Penetration: > 0 }));
        Assert.Null(Catalog.StatsOfRound(magazine));
        Assert.Equal((56, 28), Catalog.StatsOfRound("56dff3afd2720bba668b4567") is { } round ? (round.Damage, round.Penetration) : default);

        IReadOnlyList<(string, int)> Put(params Load[] loads)
        {
            var kit = KitBuilder.Build(new Loadout { Contents = [new Content(magazine, Packing.Pockets, "pocket1", 0, 0) { Loads = loads }] }, Catalog, loose: true);
            var root = kit.Items.Single(item => item.Template == magazine).Id;
            var rounds = kit.Items.Where(item => item.Parent == root).ToArray();
            Assert.Equal(Enumerable.Range(0, rounds.Length).Cast<int?>(), rounds.Select(item => item.Index));
            return [.. rounds.Select(item => (item.Template, item.Count))];
        }

        Assert.Equal([(ammo[0], 10)], Put(new Load(ammo[0], 10)));
        Assert.Equal([(ammo[0], 20), (ammo[1], 5)], Put(new Load(ammo[0], 20), new Load(ammo[1], 5)));
        // No more than it holds, and nothing of another calibre
        Assert.Equal([(ammo[0], 20), (ammo[1], 10)], Put(new Load(ammo[0], 20), new Load("56dff3afd2720bba668b4567", 5), new Load(ammo[1], 90)));
        Assert.Empty(Put());
    }

    [NeedsItemsFact]
    public void Every_magazine_says_what_it_takes() => Assert.All(
        Catalog.Carriable().Where(item => Catalog.CapacityOf(item.Id) > 0), magazine => Assert.NotEmpty(Catalog.AmmoIn(magazine.Id)));
}
