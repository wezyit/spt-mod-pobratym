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
        Assert.Null(Soldier.SeenFrom(35f, 5f).Backpack);
        Assert.Null(Soldier.SeenFrom(25f, 5f).SlungWeapon);
        Assert.Equal("Pilgrim", Soldier.SeenFrom(35f, 90f).Backpack);
        Assert.Equal("Pilgrim", Soldier.SeenFrom(20f, 5f).Backpack);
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

public class GearInTalksTests
{
    private static readonly Loadout Weak = new() { InHands = Arm.Pistol, Armor = 0, Helmet = 0, Backpack = "Pilgrim", Health = 1f };
    private static readonly Loadout Strong = new() { InHands = Arm.Heavy, Armor = 6, Helmet = 5, Backpack = "Pilgrim", Health = 1f };

    private static Situation Before(Loadout? seen, Kind kind = Kind.Scav) => new() { Kind = kind, GroupKind = kind, Health = 1f, Distance = 20f, Seen = seen };

    [Theory]
    [InlineData(Kind.Scav)]
    [InlineData(Kind.Pmc)]
    public void AStrongPlayerIsFearedAndAWeakOneIsNot(Kind kind)
    {
        foreach (var intent in new[] { Intent.Peace, Intent.Surrender })
        {
            Assert.True(Odds.Of(intent, Before(Strong, kind)) > Odds.Of(intent, Before(null, kind)));
            Assert.True(Odds.Of(intent, Before(Weak, kind)) < Odds.Of(intent, Before(null, kind)));
        }

        Assert.True(Odds.ToWant(Before(Weak, kind)) > 2f * Odds.ToWant(Before(Strong, kind)));
    }

    [Fact]
    public void OnlyWhatIsSeenCanBeWanted()
    {
        Assert.Equal(0f, Odds.ToWant(Before(null)));
        Assert.Equal(0f, Odds.ToWant(Before(Weak with { Backpack = null })));
        Assert.Equal(0f, Odds.ToWant(Before(Weak) with { PlayerIsScav = true }));
        Assert.Equal(0f, Odds.ToWant(Before(Weak) with { Truce = true }));
        Assert.Equal(0f, Odds.Of(Intent.Surrender, Before(Strong, Kind.Boss)));
    }

    [Fact]
    public void GoodWordsCanSaveTheBackpack()
    {
        var s = Before(Weak);
        Assert.Equal(Outcome.Conditional, Odds.WithWish(Intent.Peace, Outcome.Agreed, s, false, 0f));
        Assert.Equal(Outcome.Agreed, Odds.WithWish(Intent.Peace, Outcome.Agreed, s with { Persuasion = 0.8f }, false, 0f));
        Assert.Equal(Outcome.Agreed, Odds.WithWish(Intent.Peace, Outcome.Agreed, s, true, 0f));
        Assert.Equal(Outcome.Conditional, Odds.WithWish(Intent.Peace, Outcome.Agreed, s, true, 0.99f));
        Assert.Equal(Outcome.Refused, Odds.WithWish(Intent.Peace, Outcome.Refused, s, true, 0f));
    }

    [Fact]
    public void TheAiAsksForTheRightThing()
    {
        var s = Before(Weak) with { Wants = "backpack (Pilgrim)" };
        Assert.Contains("lower their weapon first}", ScavPrompt.Build("Ivan", "assault", "it", s, [], false, []));
        Assert.Contains("leave their backpack (Pilgrim) on the ground first}", ScavPrompt.Build("Ivan", "assault", "it", s with { WeaponDown = true }, [], false, []));
        Assert.Contains("You can't see them well", ScavPrompt.Build("Ivan", "assault", "it", Before(null), [], false, []));
    }

    [Fact]
    public void ThereIsTimeToTakeOffABackpack()
    {
        var demand = new Demand(0f, Patience.Usual.ToLeaveSomething);
        Assert.Equal(DemandStep.Wait, demand.Tick(25f, false, false, false));
        Assert.Equal(DemandStep.LastWarning, demand.Tick(30f, false, false, false));
        Assert.Equal(DemandStep.Wait, demand.Tick(33f, true, false, false));
        Assert.Equal(DemandStep.Met, demand.Tick(34.5f, true, false, false));
    }
}
