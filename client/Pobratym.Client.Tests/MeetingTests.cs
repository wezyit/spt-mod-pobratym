using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class MeetingTests
{
    private static readonly Situation Calm = new() { Health = 1f, Distance = 30f };

    private static Situation Of(Kind kind) => Calm with { Kind = kind, GroupKind = kind };

    [Fact]
    public void Scavs_speak_first_most_often_and_bosses_seldom()
    {
        var chances = new[] { Kind.Scav, Kind.Pmc, Kind.Guard, Kind.Boss }.Select(kind => Odds.ToChallenge(Of(kind))).ToArray();
        Assert.Equal(chances.OrderByDescending(chance => chance), chances);
        Assert.InRange(chances[0], 0.7f, 0.9f);
        Assert.InRange(chances[1], 0.55f, 0.75f);
        Assert.InRange(chances[3], 0.05f, 0.2f);
    }

    [Fact]
    public void Whoever_was_hurt_or_betrayed_asks_no_questions()
    {
        Assert.Equal(0f, Odds.ToChallenge(Calm with { PlayerHurtUs = true, Aggressiveness = 0 }));
        Assert.Equal(0f, Odds.ToChallenge(Calm with { Betrayed = true, Aggressiveness = 0 }));
        Assert.True(Odds.ToChallenge(Calm with { FriendsKilled = 2 }) < Odds.ToChallenge(Calm));
    }

    [Theory]
    [InlineData(Kind.Scav)]
    [InlineData(Kind.Pmc)]
    [InlineData(Kind.Boss)]
    public void The_setting_goes_from_talkers_to_the_plain_game(Kind kind)
    {
        var chances = new[] { 0, 15, 30, 60, 100 }.Select(level => Odds.ToChallenge(Of(kind) with { Aggressiveness = level })).ToArray();
        Assert.Equal(chances.OrderByDescending(chance => chance), chances);
        Assert.True(chances[0] > 0.75f);
        Assert.Equal(0f, chances[^1]);
        Assert.True(Odds.Of(Intent.Peace, Of(kind) with { Aggressiveness = 0 }) > Odds.Of(Intent.Peace, Of(kind) with { Aggressiveness = 100 }));
    }

    [Fact]
    public void The_setting_decides_how_many_shoot_without_a_word()
    {
        int[] levels = [0, 15, 30, 60, 100];
        var ambushes = levels.Select(level => Odds.ToAmbush(level)).ToArray();
        Assert.Equal(ambushes.Order(), ambushes);
        Assert.Equal(0f, ambushes[0]);
        Assert.Equal(0.1f, ambushes[2], 3);
        Assert.Equal(1f, ambushes[^1], 3);
        Assert.Equal(0f, Odds.ToAmbush(0, true));
        Assert.All(levels[2..], level => Assert.Equal(1f, Odds.ToAmbush(level, true)));

        var notice = levels.Select(Odds.ThreatSeconds).ToArray();
        Assert.Equal(notice.OrderDescending(), notice);
        Assert.Equal(1.6f, notice[2], 3);
        Assert.True(notice[^1] > 0.5f);
    }

    [Fact]
    public void A_fight_can_stop_for_a_good_reason()
    {
        var fight = Of(Kind.Scav) with { InFight = true, PlayerHurtUs = true };
        Assert.True(Odds.Of(Intent.Peace, fight) < Odds.Of(Intent.Peace, fight with { InFight = false }));
        Assert.True(Odds.Of(Intent.Trade, fight) > Odds.Of(Intent.Peace, fight) + 0.1f);
        // Alone and wounded, or fearless
        Assert.True(Odds.Of(Intent.Peace, fight with { FriendsKilled = 1, Health = 0.3f }) > Odds.Of(Intent.Peace, fight) + 0.1f);
        Assert.True(Odds.Of(Intent.Trade, fight with { Courage = 1f }) < Odds.Of(Intent.Trade, fight with { Courage = -1f }));

        var chances = new[] { 0, 30, 60, 100 }.Select(level => Odds.Of(Intent.Trade, fight with { Aggressiveness = level })).ToArray();
        Assert.Equal(chances.OrderDescending(), chances);
        Assert.Equal(0f, chances[^1]);
        Assert.Equal(Outcome.Refused, Odds.Judge(Intent.Trade, fight with { Aggressiveness = 100 }, 0f));
    }

    [Theory]
    [InlineData("Ti do il mio zaino se smetti di sparare", Intent.Trade)]
    [InlineData("Facciamo uno scambio", Intent.Trade)]
    [InlineData("I'll give you my backpack", Intent.Trade)]
    [InlineData("Lascia lo zaino", Intent.GiveLoot)]
    [InlineData("Mi dai qualcosa da bere?", Intent.Gift)]
    public void An_offer_is_not_a_demand(string words, Intent intent) => Assert.Equal(intent, IntentReader.Read(words));

    [Fact]
    public void Looking_elsewhere_before_noticing_them_is_no_agreement()
    {
        var demand = new Demand(0f, Patience.Usual, 4f);
        for (var now = 0f; now < 3.9f; now += 0.1f)
        {
            Assert.Equal(DemandStep.Wait, demand.Tick(now, true, false, false));
        }

        Assert.Equal(DemandStep.Wait, demand.Tick(4f, true, false, false));
        Assert.Equal(DemandStep.Met, demand.Tick(5.3f, true, false, false));
    }

    [Fact]
    public void Aiming_at_them_after_the_last_warning_is_an_answer()
    {
        var demand = new Demand(0f, Patience.Usual, 4f);
        Assert.Equal(DemandStep.LastWarning, demand.Tick(5f, false, true, false));
        Assert.Equal(DemandStep.Wait, demand.Tick(5.1f, false, true, false));
        // Lowering the aim for a moment starts the count again, and so does speaking
        Assert.Equal(DemandStep.Wait, demand.Tick(7.5f, false, false, false));
        Assert.Equal(DemandStep.Wait, demand.Tick(7.6f, false, true, false));
        Assert.Equal(DemandStep.Wait, demand.Tick(9f, false, true, false));
        Assert.Equal(DemandStep.Expired, demand.Tick(10.7f, false, true, false));
    }
}
