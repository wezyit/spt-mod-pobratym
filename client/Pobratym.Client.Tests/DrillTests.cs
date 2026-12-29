using Xunit;
using System.Numerics;
using Pobratym.Client.Team;

namespace Pobratym.Client.Tests;

public class DrillTests
{
    private static readonly Vector3 Player = Vector3.Zero;
    private static readonly Vector3 Enemy = new(0f, 0f, 40f);

    [Fact]
    public void The_assaulter_goes_around_and_the_marksman_covers()
    {
        Flanker assault = new("Assault", "Balanced", false, 1f, true, 40f);
        Flanker marksman = new("Marksman", "Aggressive", false, 1f, true, 30f);
        Flanker support = new("Support", "Balanced", false, 1f, true, 40f);
        Assert.Equal(1, Drill.Pick([marksman, assault, support]));
        Assert.Equal(2, Drill.Pick([marksman, assault with { Health = 0.3f }, support]));
        // Told to stay, or not to shoot
        Assert.Equal(-1, Drill.Pick([marksman with { Free = false }, assault with { Free = false }]));
        Assert.Equal(-1, Drill.Pick([assault]));
        Assert.Equal(0, Drill.Pick([marksman, assault, support], [0]));
    }

    [Fact]
    public void They_come_out_beside_the_enemy_on_the_side_they_say()
    {
        // Looking along Z, the right is towards X
        var right = Drill.Beside(Player, Enemy, true);
        var left = Drill.Beside(Player, Enemy, false);
        Assert.True(right.X > 15f);
        Assert.True(left.X < -15f);
        Assert.Equal(24f, Vector3.Distance(right, Enemy), 1);
    }

    [Fact]
    public void Nobody_goes_around_through_the_fire_of_the_others()
    {
        var goal = Drill.Beside(Player, Enemy, true);
        Vector3 start = new(4f, 0f, -3f);
        Assert.True(Drill.IsSafe([start, new(20f, 0f, 8f), goal], [Player], Enemy));
        Assert.False(Drill.IsSafe([start, new(-10f, 0f, 15f), goal], [Player], Enemy));
        Assert.False(Drill.IsSafe([start, new(2f, 0f, 36f), goal], [Player], Enemy));
        Assert.False(Drill.IsSafe([start, new(90f, 0f, 0f), goal], [Player], Enemy));
    }

    [Fact]
    public void No_grenade_near_a_friend_or_over_their_head()
    {
        Vector3 target = new(0f, 0f, 25f);
        Assert.True(Drill.MayThrow(Player, target, [new(-5f, 0f, -2f)], true));
        Assert.False(Drill.MayThrow(Player, target, [new(8f, 0f, 20f)], true));
        Assert.False(Drill.MayThrow(Player, target, [new(0.5f, 0f, 6f)], true));
        Assert.False(Drill.MayThrow(Player, new(0f, 0f, 10f), [], true));
        Assert.True(Drill.MayThrow(Player, target, [new(8f, 0f, 20f)], false));
        Assert.False(Drill.MayThrow(Player, new(0f, 0f, 60f), [], true));
    }
}
