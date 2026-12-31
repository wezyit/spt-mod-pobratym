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

    [Theory]
    // Heard in the raid of 2026-12-31
    [InlineData("Anch'io, fratello. Niente da bere, zero. Pazienza, #20", "Anch'io, fratello. Niente da bere, zero. Pazienza")]
    [InlineData("Il fucile è bello, sì. Lo pago io, con la pelle. #27", "Il fucile è bello, sì. Lo pago io, con la pelle.")]
    [InlineData("[calm] Va bene (#7).", "[calm] Va bene.")]
    [InlineData("Va bene [#7]", "Va bene")]
    [InlineData("Prendo la # 12, andiamo!", "Prendo la, andiamo!")]
    [InlineData("Hashtag 20, capito?", "capito?")]
    [InlineData("№5", "")]
    [InlineData("[sigh] #300", "")]
    [InlineData("Numero 2, sono a 50 metri.", "Numero 2, sono a 50 metri.")]
    public void No_number_is_ever_spoken(string said, string words)
    {
        Assert.Equal(words, ReadyChoice.WithoutNumbers(said));
        Assert.Equal(words, ReadyChoice.None.Resolve(said, null));
    }

    [Fact]
    public void The_number_counts_when_alone_and_the_words_when_they_come_first()
    {
        var choice = ReadyLines.Offer("mate", "it", [Moment.Repeat, Moment.Fine, Moment.Joke], Remark.Demand, Thrift.WhenTheyFit, _ => false, [], new Random(1));
        var first = choice.Lines[0].Text;
        Assert.All(["#1", "1", "[calm] #1", "[#1]", "(#1)", "# 1.", "#1 e altro", "hashtag 1"], said => Assert.Equal(first, choice.Resolve(said, null)));
        // Words that are a ready line are free, whatever number comes with them
        Assert.Equal("Che? Ridillo.", choice.Resolve("Che? Ridillo. #3", null));
        Assert.Equal("50 metri, a destra.", choice.Resolve("50 metri, a destra.", null));
        Assert.Equal("", choice.Resolve("99", null));
        Assert.Contains("never spoken", choice.Prompt(true));
    }

    [Fact]
    public void The_same_filler_never_comes_twice_in_a_row()
    {
        var all = ParleyLines.For(Remark.Thinking, "it");
        var fillers = new Fillers();
        var heard = Enumerable.Range(0, 60).Select(i => fillers.Next("Vuk", all, i * 25f, new Random(i))).ToArray();
        Assert.All(heard, Assert.NotNull);
        Assert.All(Enumerable.Range(3, 57), i => Assert.Equal(4, heard[(i - 3)..(i + 1)].Distinct().Count()));

        // Only one recorded: once, then silence
        var one = new Fillers();
        Assert.Equal("Allora...", one.Next("Vuk", ["Allora..."], 0f, new Random(1)));
        Assert.Null(one.Next("Vuk", ["Allora..."], 100f, new Random(1)));
        // Too soon for the same person, not for another
        Assert.Null(one.Next("Vuk", all, 10f, new Random(1)));
        Assert.NotNull(one.Next("Sokil", all, 10f, new Random(1)));
    }
}
