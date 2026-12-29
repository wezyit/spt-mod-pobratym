using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class GestureTests
{
    private static Situation Of(Kind kind, float courage = 0f) => new() { Kind = kind, GroupKind = kind, Health = 1f, Distance = 15f, Courage = courage };

    [Fact]
    public void AWaveHelpsPeace() =>
        Assert.True(Odds.Of(Intent.Peace, Of(Kind.Scav) with { Greeted = true }) > Odds.Of(Intent.Peace, Of(Kind.Scav)) + 0.1f);

    [Fact]
    public void TheMiddleFingerIsWorseWithBossesAndWhenRepeated()
    {
        Assert.True(Gestures.ToShoot(Of(Kind.Boss)) > Gestures.ToShoot(Of(Kind.Scav)));
        Assert.True(Gestures.ToShoot(Of(Kind.Scav) with { Tension = 2 }) > Gestures.ToShoot(Of(Kind.Scav)));
        Assert.True(Gestures.ToShoot(Of(Kind.Scav) with { Truce = true }) < Gestures.ToShoot(Of(Kind.Scav)));
    }

    [Fact]
    public void EveryReactionCanHappen()
    {
        var seen = Enumerable.Range(0, 100).Select(i => Gestures.Provoke(Of(Kind.Scav, -0.6f), i / 100f)).ToHashSet();
        Assert.Equal(4, seen.Count);
        Assert.All(Enumerable.Range(0, 100), i => Assert.Equal(Provoked.Silence, Gestures.Provoke(Of(Kind.Pmc) with { Disarmed = true }, i / 100f)));
    }

    [Fact]
    public void StopIsAnOrderOnlyWithAGunOnThem()
    {
        Assert.Equal(Intent.Surrender, Gestures.IntentOf(Gesture.Stop, true, true));
        Assert.Equal(Intent.Peace, Gestures.IntentOf(Gesture.Stop, true, false));
        Assert.Equal(Intent.None, Gestures.IntentOf(Gesture.Greeting, false, false));
        Assert.Equal(Order.Hold, Gestures.OrderOf(Gesture.Stop));
        Assert.Equal(Order.None, Gestures.OrderOf(Gesture.MiddleFinger));
    }
}
