using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class LoadoutTests
{
    private static readonly Loadout Soldier = new()
    {
        InHands = Arm.Rifle, Weapon = "M4A1", Rounds = 12, MagazineSize = 30, SpareRounds = 60, SpareMagazines = 2, SlungWeapon = "MP-153",
        Armor = 5, Helmet = 4, FaceCovered = true, Backpack = "Pilgrim", Rig = "TV-110", Health = 0.4f, HeavyBleeding = true, LightBleeding = false,
    };

    [Theory]
    [InlineData(1f)]
    [InlineData(20f)]
    [InlineData(100f)]
    public void NobodyCanCountTheRoundsFromOutside(float distance)
    {
        var seen = Soldier.SeenFrom(distance, 180f);
        Assert.Null(seen.Rounds);
        Assert.Null(seen.SpareRounds);
        Assert.Null(seen.SpareMagazines);
        Assert.DoesNotContain("rounds", seen.Describe());
    }

    [Fact]
    public void FromFarOnlyTheKindOfWeaponIsSeen()
    {
        var seen = Soldier.SeenFrom(80f, 180f);
        Assert.Equal(new Loadout { InHands = Arm.Rifle }, seen);
        Assert.DoesNotContain("M4A1", seen.Describe());
    }

    [Fact]
    public void TheBackIsHiddenFromTheFront()
    {
        Assert.Null(Soldier.SeenFrom(25f, 5f).Backpack);
        Assert.Null(Soldier.SeenFrom(25f, 5f).SlungWeapon);
        Assert.Equal("Pilgrim", Soldier.SeenFrom(25f, 90f).Backpack);
        Assert.Equal("Pilgrim", Soldier.SeenFrom(8f, 5f).Backpack);
    }

    [Fact]
    public void MightGrowsWithWeaponAndArmour()
    {
        var naked = new Loadout { InHands = Arm.Pistol, Armor = 0, Helmet = 0, Health = 1f };
        var heavy = new Loadout { InHands = Arm.Heavy, Armor = 6, Helmet = 5, Health = 1f };
        Assert.True(naked.Might() < -0.4f);
        Assert.True(heavy.Might() > 0.8f);
        Assert.True((heavy with { Health = 0.3f }).Might() < heavy.Might());
        Assert.InRange(new Loadout { InHands = Arm.None, Armor = 0, Helmet = 0, Health = 0.1f }.Might(), -1f, 1f);
    }

    [Fact]
    public void FriendsAreToldEverything()
    {
        var text = Soldier.Describe();
        Assert.Contains("12 rounds in it out of 30", text);
        Assert.Contains("bleeding heavily", text);
        Assert.DoesNotContain("a little", text);
    }

    [Theory]
    [InlineData("assaultRifle", Arm.Rifle)]
    [InlineData("machinegun", Arm.Heavy)]
    [InlineData("pistol", Arm.Pistol)]
    [InlineData("smg", Arm.Light)]
    [InlineData("sniperRifle", Arm.Precision)]
    [InlineData(null, Arm.None)]
    public void KindsOfWeapon(string? name, Arm arm) => Assert.Equal(arm, Loadout.ArmOf(name));
}
