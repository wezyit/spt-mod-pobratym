using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class AttentionTests
{
    private static readonly Loadout Fine = new() { InHands = Arm.Rifle, Rounds = 30, MagazineSize = 30, SpareRounds = 60, Health = 1f, HeavyBleeding = false };
    private static readonly Loadout Dry = Fine with { Rounds = 8, SpareRounds = 0 };
    private static readonly Loadout Hurt = Fine with { Health = 0.4f };

    [Fact]
    public void SaysItOnceUntilThePlayerIsWellAgain()
    {
        var attention = new Attention();
        Assert.Equal(Need.None, attention.Look(Dry, true, 100f));
        Assert.Equal(Need.Ammo, attention.Look(Dry, true, 106f));
        Assert.Equal(Need.None, attention.Look(Dry, true, 5000f));
        attention.Look(Fine, true, 5001f);
        attention.Look(Dry, true, 5010f);
        Assert.Equal(Need.Ammo, attention.Look(Dry, true, 5016f));
    }

    [Fact]
    public void SpeaksRarely()
    {
        var attention = new Attention();
        attention.Look(Dry, true, 0f);
        Assert.Equal(Need.Ammo, attention.Look(Dry, true, 10f));
        attention.Look(Hurt, true, 20f);
        Assert.Equal(Need.None, attention.Look(Hurt, true, 100f));
        Assert.Equal(Need.Wounds, attention.Look(Hurt, true, 131f));
        attention.Look(Dry, true, 260f);
        Assert.Equal(Need.None, attention.Look(Dry, true, 300f));
        Assert.Equal(Need.Ammo, attention.Look(Dry, true, 311f));
    }

    [Fact]
    public void WaitsForTheEndOfAFight()
    {
        var attention = new Attention();
        Assert.Equal(Need.None, attention.Look(Hurt, false, 0f));
        Assert.Equal(Need.None, attention.Look(Hurt, false, 60f));
        Assert.Equal(Need.Wounds, attention.Look(Hurt, true, 61f));
    }

    [Fact]
    public void WoundsComeBeforeRounds()
    {
        var attention = new Attention();
        attention.Look(Dry with { HeavyBleeding = true }, true, 0f);
        Assert.Equal(Need.Wounds, attention.Look(Dry with { HeavyBleeding = true }, true, 6f));
    }

    [Fact]
    public void NothingToSayAboutAShortReloadASpareMagazineOrADrawnPistol()
    {
        foreach (var player in new[] { Dry with { SpareRounds = 30 }, Dry with { Rounds = 20 }, Dry with { InHands = Arm.Pistol, SlungWeapon = "M4A1" }, new Loadout() })
        {
            var attention = new Attention();
            attention.Look(player, true, 0f);
            Assert.Equal(Need.None, attention.Look(player, true, 60f));
        }

        var reloading = new Attention();
        reloading.Look(Dry, true, 0f);
        reloading.Look(Fine, true, 3f);
        Assert.Equal(Need.None, reloading.Look(Dry, true, 6f));
    }
}
