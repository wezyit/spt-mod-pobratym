using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class ReadyLinesTests
{
    private static readonly string[] Characters = ["mate", "assault", "pmcBEAR", "bossKilla"];
    private static readonly Moment[] Some = [Moment.Peace, Moment.Refuse, Moment.Condition];

    private static ReadyChoice Offer(Thrift thrift, Func<string, bool>? isRecorded = null, string[]? recent = null, string language = "it", Moment[]? moments = null) =>
        ReadyLines.Offer("assault", language, moments ?? Some, Remark.Demand, thrift, isRecorded ?? (_ => false), recent ?? [], new Random(1));

    [Fact]
    public void ThereAreAbout500AndTheyAreShort()
    {
        // The prisoners' lines are the same for the three kinds of strangers
        var all = Characters.SelectMany(who => ReadyLines.Of(who, "it").SelectMany(row => row.Value)).ToArray();
        Assert.InRange(all.Distinct().Count(), 470, 530);
        foreach (var who in Characters)
        {
            var (italian, english) = (ReadyLines.Of(who, "it"), ReadyLines.Of(who, "en"));
            foreach (var (moment, lines) in italian)
            {
                Assert.True(lines.Length >= 6, $"{who} {moment}");
                Assert.Equal(lines.Length, english[moment].Length);
                Assert.Equal(lines.Length, lines.Distinct().Count());
                Assert.All(lines.Concat(english[moment]), line =>
                {
                    Assert.InRange(line.Split(' ').Length, 1, 12);
                    Assert.NotNull(ReadyLines.StyleOf(line));
                });
            }
        }

        Assert.Empty(ReadyLines.Of("mate", "de"));
    }

    [Fact]
    public void NoTeammateClaimsToBeBesideThePlayer() =>
        Assert.DoesNotContain(ReadyLines.Of("mate", "it").Concat(ReadyLines.Of("mate", "en")).SelectMany(row => row.Value), MateLines.ClaimsToBeThere);

    [Fact]
    public void EveryMomentThatIsOfferedHasLines()
    {
        var mate = new MateSituation("Vuk", "", "", "it", 50, 5f, 1f, false, []);
        foreach (var moment in ReadyLines.MomentsOf(mate).Concat(ReadyLines.MomentsOf(mate with { Fighting = true, Health = 0.2f })))
        {
            Assert.NotEmpty(ReadyLines.Of("mate", "it")[moment]);
        }

        foreach (var situation in new[] { new Situation(), new Situation { InFight = true }, new Situation { Disarmed = true } })
        {
            var moments = ReadyLines.MomentsOf(situation);
            Assert.Equal(moments, Offer(Thrift.WhenTheyFit, moments: moments).Lines.Select(line => line.Moment).Distinct());
        }
    }

    [Fact]
    public void TheNumberStandsForTheLine()
    {
        var choice = Offer(Thrift.WhenTheyFit);
        var yes = Enumerable.Range(1, choice.Lines.Count).First(i => choice.Lines[i - 1].Moment == Moment.Peace);
        var text = choice.Lines[yes - 1].Text;
        Assert.Contains($"#{yes} {text}", choice.Prompt(false));
        Assert.Equal(text, choice.Resolve($"#{yes}", "yes"));
        Assert.Equal(text, choice.Resolve($"[calm] #{yes} {text}", "yes"));
        // A yes said as a no, or a number that isn't there
        Assert.Equal("", choice.Resolve($"#{yes}", "no"));
        Assert.Equal("", choice.Resolve("#99", "yes"));
        Assert.Equal("", choice.Resolve("#0", null));
        Assert.Equal("[calm] Lascia il fucile, Vuk.", choice.Resolve("[calm] Lascia il fucile, Vuk.", "yes"));
        // Its own words, but the same as a ready line
        Assert.Equal("Scordatelo!", choice.Resolve("[angry] Scordatelo.", "no"));
    }

    [Fact]
    public void RecordedLinesComeFirst()
    {
        var peace = ReadyLines.Of("assault", "it")[Moment.Peace];
        var recorded = peace.Take(5).ToHashSet();
        var offered = Offer(Thrift.WhenTheyFit, recorded.Contains).Lines.Where(line => line.Moment == Moment.Peace).Select(line => line.Text).ToArray();
        Assert.Equal(4, offered.Length);
        Assert.Subset(recorded, offered.ToHashSet());
        // Two are enough for whoever wants to save
        var two = peace.Take(2).ToHashSet();
        Assert.Equal(two, Offer(Thrift.NearlyAlways, two.Contains).Lines.Where(line => line.Moment == Moment.Peace).Select(line => line.Text).ToHashSet());
        Assert.Equal(4, Offer(Thrift.WhenTheyFit, two.Contains).Lines.Count(line => line.Moment == Moment.Peace));
    }

    [Fact]
    public void NothingHeardLatelyComesBack()
    {
        var peace = ReadyLines.Of("assault", "it")[Moment.Peace];
        Assert.DoesNotContain(Offer(Thrift.WhenTheyFit, recent: peace[..8]).Lines, line => peace[..8].Contains(line.Text));
        Assert.DoesNotContain(Offer(Thrift.WhenTheyFit, recent: peace).Lines, line => line.Moment == Moment.Peace);
        // To save, the one heard longest ago
        Assert.Equal(peace[0], Offer(Thrift.NearlyAlways, recent: peace).Lines.Single(line => line.Moment == Moment.Peace).Text);
    }

    [Theory]
    [InlineData("[confused] Spalate? Non ho capito, fratello. Ripeti, più piano.", true)]
    [InlineData("Aggiungi cosa, fratello? Non ho capito.", true)]
    [InlineData("Ricevuto, copro la destra.", false)]
    public void AskingToRepeatIsAlwaysAReadyLine(string said, bool ready)
    {
        var all = ReadyLines.Of("mate", "it")[Moment.Repeat];
        // Also when they have all been heard lately
        var choice = ReadyLines.Offer("mate", "it", [Moment.Yes, Moment.Repeat], Remark.Demand, Thrift.WhenTheyFit, _ => false, all, new Random(1));
        Assert.Equal(ready, all.Contains(choice.Resolve(said, null)));
        Assert.Equal(said, ReadyChoice.None.Resolve(said, null));
    }

    [Fact]
    public void WithoutThemThePromptIsAsBefore()
    {
        Assert.Equal("", Offer(Thrift.Never).Prompt(false));
        Assert.Equal("", Offer(Thrift.WhenTheyFit, language: "de").Prompt(false));
        Assert.Equal("Scordatelo.", ReadyChoice.None.Resolve("Scordatelo.", "no"));
    }

    [Fact]
    public void ABareNumberInTheAnswerIsReadToo() => Assert.Equal("#7", MateReply.Parse("{\"order\":\"none\",\"say\":7}")!.Say);
}
