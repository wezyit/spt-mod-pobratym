using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class ParleyTests
{
    private static readonly Faceoff InCover = new(false, 10f, 30f, 8f, 8f);
    private static readonly Situation Still = new() { Health = 1f, Distance = 30f, FriendsAlive = 1, Standoff = true };

    [Fact]
    public void A_standoff_needs_cover_and_silence_from_both()
    {
        Assert.True(Standoff.Is(InCover));
        Assert.False(Standoff.Is(InCover with { SeesPlayer = true }));
        Assert.False(Standoff.Is(InCover with { SinceTheyShot = 1f }));
        Assert.False(Standoff.Is(InCover with { SincePlayerShot = 1f }));
        Assert.False(Standoff.Is(InCover with { SinceSeen = 200f }));
    }

    [Fact]
    public void Only_scavs_and_pmcs_ask_to_talk_and_the_wounded_more_often()
    {
        Assert.Equal(0f, Odds.ToOpen(Still with { Standoff = false }));
        Assert.Equal(0f, Odds.ToOpen(Still with { Kind = Kind.Boss, GroupKind = Kind.Boss }));
        Assert.True(Odds.ToOpen(Still with { Kind = Kind.Pmc, GroupKind = Kind.Pmc }) > 0f);
        Assert.True(Odds.ToOpen(Still with { Health = 0.3f }) > Odds.ToOpen(Still) + 0.2f);
    }

    [Fact]
    public void Peace_is_easier_in_a_standoff_and_harder_after_insults()
    {
        var before = Odds.Of(Intent.Peace, Still);
        Assert.True(before > Odds.Of(Intent.Peace, Still with { Standoff = false }));
        Assert.True(Odds.Of(Intent.Peace, Still with { Tension = 2 }) < before - 0.2f);
    }

    [Fact]
    public void After_a_betrayal_nobody_talks_but_prisoners_can_still_go()
    {
        var betrayed = Still with { Betrayed = true, Persuasion = 1f, Leniency = 1f };
        Assert.All(new[] { Intent.Peace, Intent.Surrender, Intent.Gift, Intent.GiveLoot, Intent.Leave }, intent => Assert.Equal(0f, Odds.Of(intent, betrayed)));
        Assert.Equal(0f, Odds.ToOpen(betrayed));
        Assert.Equal(1f, Odds.Of(Intent.Leave, betrayed with { Disarmed = true }));
    }

    [Fact]
    public void Bluffs_are_rare_and_only_from_the_sly()
    {
        Assert.Equal(0f, Odds.ToBluff(Still with { Cunning = 0.5f }));
        Assert.Equal(0f, Odds.ToBluff(Still with { Cunning = 1f, Disarmed = true }));
        Assert.InRange(Enumerable.Range(0, 101).Average(i => Odds.ToBluff(Still with { Cunning = i / 100f })), 0.02f, 0.08f);
    }

    [Fact]
    public void Nobody_gives_away_their_treasure_unless_their_life_depends_on_it()
    {
        int[] values = [500, 90_000, 12_000];
        Assert.Equal([2, 0], Gifts.Offerable(values, Kind.Scav, false));
        Assert.Equal([1, 2, 0], Gifts.Offerable(values, Kind.Scav, true));
        Assert.Equal([0], Gifts.Offerable([900_000], Kind.Scav, false));
        Assert.Empty(Gifts.Offerable([], Kind.Pmc, true));
    }

    [Theory]
    [InlineData("Hai qualcosa da mangiare?", Intent.Gift)]
    [InlineData("Mi serve un medikit", Intent.Gift)]
    [InlineData("Can you give me some ammo?", Intent.Gift)]
    [InlineData("Dammi tutto", Intent.GiveLoot)]
    [InlineData("No, non sparare!", Intent.Peace)]
    public void Tells_asking_from_demanding(string text, Intent expected) => Assert.Equal(expected, IntentReader.Read(text));

    [Fact]
    public void Every_line_has_its_subtitle_in_every_language()
    {
        foreach (var remark in Enum.GetValues<Remark>())
        {
            var italian = ParleyLines.For(remark, "it");
            Assert.All(new[] { "en", "es", "fr", "pt", "ru", "uk" }, language =>
            {
                Assert.Equal(italian.Length, ParleyLines.For(remark, language).Length);
                Assert.Empty(ParleyLines.For(remark, language).Intersect(italian));
            });
            Assert.Equal(ParleyLines.For(remark, "en"), ParleyLines.For(remark, "de"));
        }

        foreach (var trigger in new[] { "OnFight", "OnMutter", "OnFirstContact", "Rat", "Frozen", "UnderFire" })
        {
            Assert.All(new[] { "en", "ru", "uk" }, language => Assert.Equal(Phrases.For(trigger, "it").Length, Phrases.For(trigger, language).Length));
        }
    }

    [Fact]
    public void Only_the_hot_headed_meddle()
    {
        Assert.Equal(0f, Manners.ChanceToMeddle(40));
        Assert.InRange(Manners.ChanceToMeddle(70), 0.4f, 0.6f);
        Assert.InRange(Manners.ChanceToMeddle(100), 0.7f, 0.8f);
    }

    [Fact]
    public void The_ai_chooses_the_gift_by_number()
    {
        Assert.Equal(2, AiReply.Parse("{\"intent\":\"ask_gift\",\"persuasion\":0.5,\"gift\":2,\"yes\":\"Tieni\",\"no\":\"No\"}")!.Gift);
        Assert.Equal(0, AiReply.Parse("{\"intent\":\"peace\",\"gift\":\"bende\"}")!.Gift);
        var prompt = ScavPrompt.Build("Vasya", "assault", "it", Still, ["Benda", "Acqua"], true, ["Them: Non sparare!"]);
        Assert.Contains("1 = Benda, 2 = Acqua", prompt);
        Assert.Contains("Them: Non sparare!", prompt);
    }

    [Fact]
    public void An_outburst_needs_its_subtitle()
    {
        Assert.Equal(new Outburst("Боягуз!", "Vigliacco!"), Outburst.Parse("{\"say\":\"Боягуз!\",\"subtitle\":\"Vigliacco!\"}"));
        Assert.Null(Outburst.Parse("{\"say\":\"Боягуз!\"}"));
        Assert.Null(Outburst.Parse("No."));
    }
}
