using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class HandsUpTests
{
    private static readonly Situation Alone = new() { Health = 1f, Distance = 20f, Kind = Kind.Scav, GroupKind = Kind.Scav };

    [Fact]
    public void Some_come_forward_but_not_all()
    {
        Assert.InRange(Odds.ToComeForward(Alone), 0.4f, 0.6f);
        Assert.True(Odds.ToComeForward(Alone with { Courage = -1f }) > Odds.ToComeForward(Alone with { Courage = 1f }));
        Assert.True(Odds.ToComeForward(Alone with { Kind = Kind.Pmc }) < Odds.ToComeForward(Alone));
    }

    [Fact]
    public void Few_give_up_unasked_and_only_when_alone()
    {
        Assert.InRange(Odds.ToGiveUp(Alone), 0.05f, 0.15f);
        Assert.True(Odds.ToGiveUp(Alone with { Health = 0.3f, Courage = -1f }) > 0.3f);
        Assert.Equal(0f, Odds.ToGiveUp(Alone with { FriendsAlive = 1 }));
        Assert.Equal(0f, Odds.ToGiveUp(Alone with { Kind = Kind.Pmc, GroupKind = Kind.Pmc }));
        Assert.Equal(0f, Odds.ToGiveUp(Alone with { Courage = 1f }));
    }

    [Fact]
    public void Nobody_does_at_the_highest_aggressiveness()
    {
        foreach (var odds in new Func<int, float>[]
                 {
                     level => Odds.ToComeForward(Alone with { Aggressiveness = level }),
                     level => Odds.ToGiveUp(Alone with { Aggressiveness = level }),
                     level => Odds.ToYield(Alone with { Aggressiveness = level }),
                 })
        {
            var chances = new[] { 0, 15, 30, 60, 100 }.Select(odds).ToArray();
            Assert.Equal(chances.OrderByDescending(chance => chance), chances);
            Assert.Equal(0f, chances[^1]);
        }
    }

    [Fact]
    public void A_pmc_may_shoot_send_away_or_spare()
    {
        var fates = Enumerable.Range(0, 100).Select(roll => Odds.ToPrisoner(0f, 30, roll / 100f)).ToArray();
        Assert.InRange(fates.Count(fate => fate == Fate.Shoot), 25, 35);
        Assert.InRange(fates.Count(fate => fate == Fate.SendAway), 35, 50);
        Assert.Contains(Fate.Spare, fates);
        Assert.Equal(Fate.Shoot, Odds.ToPrisoner(1f, 100, 0.8f));
        Assert.NotEqual(Fate.Shoot, Odds.ToPrisoner(-1f, 0, 0.01f));
    }
}
