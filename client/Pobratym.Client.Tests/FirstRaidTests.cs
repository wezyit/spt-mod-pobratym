using System.Text.Json;
using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using Pobratym.Client.Voice;
using Xunit;

namespace Pobratym.Client.Tests;

/// <summary>What Michele's first raid with voices showed.</summary>
public class FirstRaidTests
{
    private static readonly Situation Pmc = new() { Kind = Kind.Pmc, GroupKind = Kind.Pmc, SameFaction = true, Health = 1f, Distance = 20f };

    [Fact]
    public void A_near_yes_asks_for_the_weapon_and_is_a_yes_once_it_is_down()
    {
        var chance = Odds.Of(Intent.Peace, Pmc);
        Assert.Equal(Outcome.Agreed, Odds.Judge(Intent.Peace, Pmc, chance - 0.01f));
        Assert.Equal(Outcome.Conditional, Odds.Judge(Intent.Peace, Pmc, chance + 0.1f));
        Assert.Equal(Outcome.Agreed, Odds.Judge(Intent.Peace, Pmc with { WeaponDown = true }, chance + 0.1f));
        Assert.Equal(Outcome.Refused, Odds.Judge(Intent.Peace, Pmc, 0.99f));
        Assert.Equal(Outcome.Refused, Odds.Judge(Intent.Surrender, Pmc, 0.4f));
        Assert.Equal(Outcome.Refused, Odds.Judge(Intent.Peace, Pmc with { Betrayed = true }, 0f));
        Assert.Equal(Outcome.Refused, Odds.Judge(Intent.Peace, Pmc with { GroupKind = Kind.Boss }, 0.4f));
        Assert.Equal(Outcome.Chat, Odds.Judge(Intent.None, Pmc, 0f));
    }

    [Fact]
    public void Lowering_the_weapon_counts_only_if_it_stays_down()
    {
        var demand = new Demand(0f, Patience.Usual);
        Assert.Equal(DemandStep.Wait, demand.Tick(1f, true, false, false));
        Assert.Equal(DemandStep.Wait, demand.Tick(1.5f, false, false, false));
        Assert.Equal(DemandStep.Wait, demand.Tick(2f, true, false, false));
        Assert.Equal(DemandStep.Met, demand.Tick(3.3f, true, false, false));
    }

    [Fact]
    public void They_warn_before_shooting_and_never_twice()
    {
        var demand = new Demand(0f, Patience.Usual);
        Assert.Equal(DemandStep.Wait, demand.Tick(2f, false, true, false));
        Assert.Equal(DemandStep.LastWarning, demand.Tick(5f, false, true, false));
        Assert.Equal(DemandStep.Wait, demand.Tick(9f, false, true, false));
        Assert.Equal(DemandStep.Expired, demand.Tick(5f + Patience.Usual.LastWait, false, false, false));
        Assert.Equal(DemandStep.LastWarning, new Demand(0f, Patience.Usual).Tick(Patience.Usual.Wait, false, false, false));
    }

    [Theory]
    [InlineData(80, 0, 7.1f)]
    [InlineData(30, 0, 7.1f)]
    [InlineData(20, 1, 18.5f)]
    [InlineData(15, 2, 27.2f)]
    [InlineData(0, 2, 27.2f)]
    public void The_calmer_they_are_the_longer_they_let_someone_aim_at_them(int aggressiveness, int reminders, float shoot)
    {
        var demand = new Demand(0f, Patience.Of(aggressiveness), 4f);
        var steps = new List<DemandStep>();
        var now = 0f;
        for (; steps.LastOrDefault() != DemandStep.Expired; now += 0.05f)
        {
            Assert.True(now < 60f);
            if (demand.Tick(now, false, true, false) is not DemandStep.Wait and var step)
            {
                steps.Add(step);
            }
        }

        Assert.Equal([.. Enumerable.Repeat(DemandStep.Reminder, reminders), DemandStep.LastWarning, DemandStep.Expired], steps);
        Assert.InRange(now, shoot - 0.4f, shoot + 0.4f);
    }

    [Fact]
    public void A_glance_through_the_sights_does_not_anger_the_calm()
    {
        var demand = new Demand(0f, Patience.Of(15));
        for (var now = 0f; now < 27.9f; now += 0.1f)
        {
            Assert.Equal(DemandStep.Wait, demand.Tick(now, false, now % 3f < 1f, false));
        }

        Assert.Equal(DemandStep.LastWarning, demand.Tick(28.1f, false, false, false));
    }

    [Fact]
    public void Nobody_loses_time_while_speaking()
    {
        var demand = new Demand(0f, Patience.Usual);
        Assert.Equal(DemandStep.Wait, demand.Tick(20f, false, true, true));
        Assert.Equal(Patience.Usual.Wait, demand.Left);
        Assert.Equal(DemandStep.Wait, demand.Tick(30f, false, false, false));
    }

    [Fact]
    public void Decides_before_the_lines_are_written()
    {
        var all = JsonDocument.Parse("{\"intent\":\"peace\",\"persuasion\":0.4,\"gift\":0,\"yes\":\"Ok\",\"no\":\"No\",\"condition\":\"Giù!\"}").RootElement.EnumerateObject().ToArray();
        Assert.False(AiReply.CanDecide(all.Take(2).ToDictionary(f => f.Name, f => f.Value)));
        var early = all.Take(3).ToDictionary(f => f.Name, f => f.Value);
        Assert.True(AiReply.CanDecide(early));
        Assert.Equal(new AiReply(Intent.Peace, 0.4f, "", ""), AiReply.From(early));
        var whole = AiReply.From(all.ToDictionary(f => f.Name, f => f.Value));
        Assert.All(new[] { (Outcome.Chat, "Ok"), (Outcome.Agreed, "Ok"), (Outcome.Refused, "No"), (Outcome.Conditional, "Giù!") }, pair => Assert.Equal(pair.Item2, whole.For(pair.Item1)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(5000)]
    public void Reads_a_voice_in_pieces_of_any_size(int size)
    {
        var samples = Enumerable.Range(0, 1000).Select(i => (short)(i * 7)).ToArray();
        var wav = Wav.Encode(samples);
        // The length isn't known while the voice is being made
        wav.AsSpan(4, 4).Fill(0xFF);
        wav.AsSpan(40, 4).Fill(0xFF);
        var reader = new WavReader();
        var read = wav.Chunk(size).SelectMany(piece => reader.Push(piece)).ToArray();
        Assert.Equal(Wav.SampleRate, reader.SampleRate);
        Assert.Equal(samples, read);
    }

    [Fact]
    public void Knows_what_is_not_a_voice()
    {
        var reader = new WavReader();
        Assert.Empty(reader.Push("{\"ok\":false,\"error\":\"no\"}"u8));
        Assert.True(reader.IsWrong);
    }

    [Fact]
    public void A_late_piece_leaves_a_silence_and_the_mouth_knows()
    {
        var timeline = new Timeline(1000);
        Assert.Equal(0, timeline.Add(500, -1));
        Assert.Equal(500, timeline.Add(500, 200));
        Assert.Equal(1300, timeline.Add(500, 1200));
        Assert.Equal(1800, timeline.Length);
        Assert.Equal(0.9f, timeline.Spoken(0.9f), 3);
        Assert.Equal(1.1f, timeline.Spoken(1.4f), 3);
    }

    [Fact]
    public void What_they_ask_stays_on_the_sign_until_it_is_done()
    {
        var sign = new ChannelSign();
        sign.Ask("GIÙ", "Premi U", "10", false);
        Assert.Equal(SignState.Asking, sign.State);
        sign.Listen(false);
        sign.Ask("GIÙ", "Premi U", "9", false);
        Assert.Equal(SignState.Listening, sign.State);
        sign.Fail("No", 0f);
        sign.Tick(100f);
        Assert.Equal((SignState.Asking, "9"), (sign.State, sign.Note));
        sign.Confirm("FATTO", "Tregua", 100f);
        Assert.Equal(SignState.Answered, sign.State);
        sign.Tick(200f);
        Assert.Equal(SignState.Hidden, sign.State);
    }

    [Fact]
    public void One_person_has_one_voice()
    {
        var voices = new Voices([new ServerVoice("am_1", "en", true, ["en", "it"], true), new ServerVoice("uk_1", "uk", true, ["uk", "it"], true)]);
        Assert.Equal(("am_1", "it"), voices.ByThemselves(Origin.Ukrainian, 3, "am_1", "it"));
        Assert.Equal(("uk_1", "uk"), voices.ByThemselves(Origin.Ukrainian, 3, "uk_1", "it"));
        Assert.Equal(("uk_1", "uk"), voices.ByThemselves(Origin.Ukrainian, 3, null, "it"));
    }
}
