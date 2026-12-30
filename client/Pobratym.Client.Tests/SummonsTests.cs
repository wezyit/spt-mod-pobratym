using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class SummonsTests
{
    [Fact]
    public void The_calm_call_for_surrender_and_the_hot_headed_would_rather_shoot()
    {
        Assert.True(Manners.ChanceToSummon("Careful", 15, true) > 0.8f);
        Assert.True(Manners.ChanceToSummon("Balanced", 70, true) < 0.5f);
        Assert.True(Manners.ChanceToSummon("Aggressive", 85, true) < 0.15f);
        Assert.Equal(0.6f, Manners.ChanceToSummon("Aggressive", 85, false));
    }

    [Fact]
    public void Only_the_trigger_happy_fire_when_they_should_not_and_not_often()
    {
        Assert.Equal(0f, Manners.ChanceToSlip(59, true));
        Assert.Equal(0f, Manners.ChanceToSlip(15, false));
        Assert.InRange(Manners.ChanceToSlip(70, true), 0.1f, 0.2f);
        Assert.InRange(Manners.ChanceToSlip(100, true), 0.3f, 0.36f);
        Assert.True(Manners.ChanceToSlip(85, false) < Manners.ChanceToSlip(85, true));
    }

    [Fact]
    public void A_teammate_convinces_less_than_the_player_and_never_a_boss()
    {
        var scav = new Situation { Health = 1f, Distance = 10f, PlayerAimsAtMe = true };
        Assert.InRange(Odds.ToObeyTeam(scav), 0.2f, Odds.Of(Intent.Surrender, scav) - 0.05f);
        Assert.True(Odds.ToObeyTeam(scav with { Kind = Kind.Pmc, GroupKind = Kind.Pmc }) < Odds.ToObeyTeam(scav));
        Assert.Equal(0f, Odds.ToObeyTeam(scav with { Kind = Kind.Boss, GroupKind = Kind.Boss }));
    }
}
