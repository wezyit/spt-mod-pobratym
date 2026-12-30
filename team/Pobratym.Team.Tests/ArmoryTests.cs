using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class ArmoryTests(RealItems real) : IClassFixture<RealItems>
{
    private const string M4 = "5447a9cd4bdc2dbd208b4567";
    private Catalog Catalog => real.Catalog!;
    private Armory Armory => new(Catalog);

    [NeedsItemsFact]
    public void Every_build_of_the_game_can_be_taken_as_a_start()
    {
        var wrong = new List<string>();
        foreach (var slot in new[] { GearSlot.FirstPrimaryWeapon, GearSlot.Holster })
        {
            foreach (var weapon in Catalog.For(slot))
            {
                foreach (var ready in Catalog.Builds(weapon.Id))
                {
                    var build = Armory.New(weapon.Id, ready.Id);
                    wrong.AddRange(Armory.Check(build).Select(problem => $"{ready.Name}: {problem}"));
                    var stats = Armory.StatsOf(build)!;
                    Assert.InRange(stats.Weight, 0.05, 30);
                    Assert.True(stats.Moa > 0 && stats.VerticalRecoil >= 0 && (stats.Rounds > 0 || build.PartAt("mod_magazine") is null), $"{ready.Name} {stats}");

                    // The same weapon comes out, part by part
                    Loadout With(string id) => new() { Slots = new() { [slot] = new Gear(weapon.Id, id) } };
                    Assert.Equal(
                        KitBuilder.Build(With(ready.Id), Catalog).Items.Select(item => (item.Template, item.Slot, item.Count)).Order(),
                        KitBuilder.Build(With(Armory.Check(build).Count == 0 ? build.Id : ready.Id), Catalog, builds: [build]).Items.Select(item => (item.Template, item.Slot, item.Count)).Order());
                }
            }
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    [NeedsItemsFact]
    public void The_picture_of_a_build_has_the_same_models_as_the_build()
    {
        foreach (var weapon in Catalog.For(GearSlot.FirstPrimaryWeapon))
        {
            foreach (var ready in Catalog.Builds(weapon.Id))
            {
                var build = Armory.New(weapon.Id, ready.Id);
                var picture = build.ToPicture();
                // It goes in an address, which the server takes up to 8 KB long
                Assert.InRange(picture.Length, 1, 4000);
                var models = Catalog.ModelOf(build);
                Assert.Equal(models, Catalog.ModelOf(WeaponBuild.FromPicture(weapon.Id, picture)!));
                // A build without a magazine gets one in the armory; loose rounds are not part of it
                Assert.Empty(Catalog.ModelOf(weapon.Id, ready.Id).Select(piece => piece.Model).Where(model => !model.Contains("/patrons/")).Except(models.Select(piece => piece.Model)));
            }
        }

        Assert.Null(WeaponBuild.FromPicture(M4, "non una figura!"));
    }

    [NeedsItemsFact]
    public void The_numbers_are_the_ones_of_the_game()
    {
        var stats = Armory.StatsOf(Armory.New(M4))!;
        // The wiki shows these two for the standard M4A1
        Assert.Equal(1.82, stats.Moa);
        Assert.Equal(2.849, stats.Weight);
        Assert.Equal(800, stats.FireRate);
        Assert.Equal(30, stats.Rounds);
    }

    [NeedsItemsFact]
    public void Changing_a_part_changes_the_weapon_that_enters_the_raid()
    {
        var build = Armory.New(M4, name: "Notte");
        var other = Catalog.PartsFor(M4, "mod_pistol_grip").First(grip => grip.Id != build.PartAt("mod_pistol_grip")
            && !build.Parts.Any(part => Catalog.Conflict(part.Item, grip.Id)));
        var changed = Armory.Mount(build, "mod_pistol_grip", other.Id);
        Assert.NotEqual(other.Id, build.PartAt("mod_pistol_grip"));
        Assert.Equal(build.Parts.Count, changed.Parts.Count);

        var kit = KitBuilder.Build(With(changed.Id), Catalog, builds: [changed]);
        Assert.Empty(kit.Problems);
        Assert.Contains(kit.Items, item => item.Slot == "mod_pistol_grip" && item.Template == other.Id);
    }

    [NeedsItemsFact]
    public void Another_receiver_keeps_what_fits_on_it()
    {
        var build = Armory.New(M4);
        var other = Catalog.PartsFor(M4, "mod_reciever").First(part => part.Id != build.PartAt("mod_reciever")
            && Catalog.PartsFor(part.Id, "mod_barrel").Any(barrel => barrel.Id == build.PartAt("mod_reciever/mod_barrel")));
        var changed = Armory.Mount(build, "mod_reciever", other.Id);
        Assert.Equal(build.PartAt("mod_reciever/mod_barrel"), changed.PartAt("mod_reciever/mod_barrel"));
        Assert.DoesNotContain(Armory.Mount(build, "mod_reciever", null).Parts, part => part.Place.StartsWith("mod_reciever"));
    }

    [NeedsItemsFact]
    public void A_weapon_that_can_not_shoot_becomes_the_standard_one()
    {
        foreach (var place in new[] { "mod_reciever", "mod_magazine" })
        {
            var broken = Armory.Mount(Armory.New(M4), place, null);
            Assert.NotEmpty(Armory.Check(broken));
            var kit = KitBuilder.Build(With(broken.Id), Catalog, builds: [broken]);
            Assert.NotEmpty(kit.Problems);
            Assert.Contains(kit.Items, item => item.Slot == place);
        }

        Assert.Contains("non esiste più", Assert.Single(KitBuilder.Build(With("nothing"), Catalog, builds: []).Problems));
    }

    [NeedsItemsFact]
    public void Parts_that_do_not_go_there_are_left_out()
    {
        var build = Armory.New(M4);
        build.Parts.Add(new BuildPart("mod_nothing", "55d4887d4bdc2d962f8b4570"));
        build.Parts.Add(new BuildPart("mod_other/mod_scope", "55d4887d4bdc2d962f8b4570"));
        build.Parts.Add(build.Parts[0]);
        Assert.Equal(3, Armory.Check(build).Count);
        Assert.Equal(2.849, Armory.StatsOf(build)!.Weight);
        Assert.Null(Armory.StatsOf(new WeaponBuild { Weapon = "nothing" }));
    }

    [NeedsItemsFact]
    public void The_chambers_of_a_revolver_are_not_places_for_parts() =>
        Assert.All(Catalog.For(GearSlot.Holster), weapon => Assert.All(Armory.New(weapon.Id).Parts,
            part => Assert.DoesNotContain(Catalog.PartsOf(part.Item), slot => slot.Name.StartsWith("camora"))));

    [Fact]
    public void A_code_gives_the_same_weapon_to_a_friend()
    {
        var build = new WeaponBuild { Name = "Città", Weapon = M4, Parts = [new("mod_scope", "a"), new("mod_reciever/mod_barrel", "b")] };
        var copy = WeaponBuild.FromCode($"  {build.ToCode()}\n")!;
        Assert.Equal((build.Name, build.Weapon), (copy.Name, copy.Weapon));
        Assert.Equal(build.Parts, copy.Parts);
        Assert.NotEqual(build.Id, copy.Id);
        Assert.All(new[] { "", "ciao", "POBRATYM1:%%", "POBRATYM1:e30=", "POBRATYM1:bnVsbA==" }, code => Assert.Null(WeaponBuild.FromCode(code)));
    }

    [Fact]
    public void Builds_are_saved_with_the_squad()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var file = new SquadFile(folder);
            var squad = Squad.Starter();
            squad.Builds.Add(new WeaponBuild { Name = "Notte", Weapon = M4, Parts = [new("mod_scope", "a")] });
            file.Save(squad);
            Assert.Equal(squad.Builds[0].Id, file.Load().Builds.Single().Id);
            Assert.Equal(squad.Builds[0].Parts, file.Load().Builds.Single().Parts);

            File.WriteAllText(file.Path, """{ "teammates": [], "builds": [null, { "weapon": "x", "parts": [null, { "place": "mod_scope" }] }] }""");
            Assert.Empty(file.Load().Builds.Single().Parts);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static Loadout With(string build) => new()
    {
        Slots = new() { [GearSlot.FirstPrimaryWeapon] = new Gear(M4, build), [GearSlot.TacticalVest] = new Gear("5648a69d4bdc2ded0b8b457b") },
    };

    [NeedsItemsFact]
    public void A_folded_stock_is_kept_in_the_build_and_reaches_what_folds()
    {
        var folding = Catalog.For(GearSlot.FirstPrimaryWeapon).Select(weapon => Armory.New(weapon.Id)).Where(Armory.CanFold).ToList();
        Assert.NotEmpty(folding);
        Assert.False(Armory.CanFold(Armory.New(M4)));
        foreach (var build in folding.Where(build => Armory.Check(build).Count == 0))
        {
            Loadout Worn() => new() { Slots = new() { [GearSlot.FirstPrimaryWeapon] = new Gear(build.Weapon, build.Id) } };
            Assert.DoesNotContain(KitBuilder.Build(Worn(), Catalog, builds: [build]).Items, item => item.Folded);

            build.Folded = true;
            var parts = KitBuilder.Build(Worn(), Catalog, builds: [build]).Items.Where(item => item.Folded).ToList();
            Assert.NotEmpty(parts);
            // It survives a change of part and the code passed to a friend
            Assert.True(WeaponBuild.FromCode(build.ToCode())!.Folded);
            Assert.True(Armory.Mount(build, "mod_magazine", build.PartAt("mod_magazine")).Folded);
        }
    }
}
