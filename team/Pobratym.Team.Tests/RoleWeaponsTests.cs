using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class RoleWeaponsTests(RealItems real) : IClassFixture<RealItems>
{
    private Catalog Catalog => real.Catalog!;

    private static Teammate Mate(Gear? weapon)
    {
        var mate = new Teammate { Name = "Vuk" };
        if (weapon is not null)
        {
            mate.Loadout.Slots[GearSlot.FirstPrimaryWeapon] = weapon;
        }

        return mate;
    }

    private static Gear? WeaponOf(Teammate mate) => mate.Loadout.Slots.GetValueOrDefault(GearSlot.FirstPrimaryWeapon);

    [NeedsItemsFact]
    public void Every_starting_weapon_suits_its_job_and_can_be_carried_and_put_together()
    {
        foreach (var origin in Enum.GetValues<MateOrigin>())
        {
            foreach (var style in Enum.GetValues<MateStyle>())
            {
                foreach (var weapon in RoleWeapons.For(style, origin))
                {
                    Assert.True(RoleWeapons.Suits(style, weapon.Item, Catalog), weapon.Item);
                    Assert.True(weapon.Build is null || Catalog.Builds(weapon.Item).Any(build => build.Id == weapon.Build), weapon.Item);
                    Assert.Empty(new Armory(Catalog).Check(new Armory(Catalog).New(weapon.Item, weapon.Build)));
                    foreach (var starter in Squad.Starter().Teammates)
                    {
                        starter.Loadout.Slots[GearSlot.FirstPrimaryWeapon] = weapon;
                        Assert.True(KitBuilder.Build(starter.Loadout, Catalog).Problems.Count == 0,
                            $"{Catalog.NameOf(weapon.Item)}, {starter.Name}: {string.Join(" ", KitBuilder.Build(starter.Loadout, Catalog).Problems)}");
                    }
                }
            }
        }
    }

    [NeedsItemsFact]
    public void The_starters_have_the_weapon_of_their_job() =>
        Assert.All(Squad.Starter().Teammates, mate => Assert.Null(RoleWeapons.OfferFor(mate, Catalog)));

    [NeedsItemsFact]
    public void A_job_brings_its_weapon_when_there_is_nothing_of_the_player_to_lose()
    {
        foreach (var had in new[] { null, RoleWeapons.For(MateStyle.Assault, MateOrigin.Ukrainian)[0] })
        {
            var mate = Mate(had);
            Assert.Null(RoleWeapons.Choose(mate, MateStyle.Support, Catalog));
            Assert.Equal((MateStyle.Support, RoleWeapons.For(MateStyle.Support, MateOrigin.Ukrainian)[0]), (mate.Style, WeaponOf(mate)));
        }
    }

    [NeedsItemsFact]
    public void The_player_s_own_weapon_is_never_replaced_without_asking()
    {
        var ours = RoleWeapons.For(MateStyle.Assault, MateOrigin.Ukrainian)[0];
        foreach (var had in new[] { ours with { Build = GameId.New() }, ours with { Ammo = "56dff3afd2720bba668b4567" }, ours with { SpareMagazines = 5 }, ours with { Owned = "x" } })
        {
            var mate = Mate(had);
            Assert.Equal(RoleWeapons.For(MateStyle.Marksman, MateOrigin.Ukrainian)[0], RoleWeapons.Choose(mate, MateStyle.Marksman, Catalog));
            Assert.Equal((MateStyle.Marksman, had), (mate.Style, WeaponOf(mate)));
        }
    }

    [NeedsItemsFact]
    public void A_weapon_that_suits_the_new_job_stays_and_nothing_is_asked()
    {
        var built = RoleWeapons.For(MateStyle.Support, MateOrigin.American)[0] with { Build = GameId.New() };
        var mate = Mate(built);
        Assert.Null(RoleWeapons.Choose(mate, MateStyle.Support, Catalog));
        Assert.Equal(built, WeaponOf(mate));
    }
}
