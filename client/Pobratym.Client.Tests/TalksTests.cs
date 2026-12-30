using Pobratym.Client.Talks;
using Pobratym.Client.Voice;
using Xunit;

namespace Pobratym.Client.Tests;

public class IntentReaderTests
{
    [Theory]
    [InlineData("Ehi, non sparare!", Intent.Peace)]
    [InlineData("Tranquillo, sono amico.", Intent.Peace)]
    [InlineData("Arrenditi! Getta l'arma!", Intent.Surrender)]
    [InlineData("MANI IN ALTO, bastardo", Intent.Surrender)]
    [InlineData("Dammi tutto quello che hai", Intent.GiveLoot)]
    [InlineData("Dai, vattene.", Intent.Leave)]
    [InlineData("Sei uno stronzo", Intent.Insult)]
    [InlineData("Don't shoot, I'm friendly", Intent.Peace)]
    [InlineData("Drop your weapon!", Intent.Surrender)]
    [InlineData("Che bella giornata", Intent.None)]
    [InlineData("È capace di tutto", Intent.None)]
    [InlineData("", Intent.None)]
    public void Reads(string text, Intent expected) => Assert.Equal(expected, IntentReader.Read(text));
}

public class OddsTests
{
    private static readonly Situation Calm = new() { Health = 1f, Distance = 20f, FriendsAlive = 1 };

    [Fact]
    public void Shooting_them_makes_peace_harder() =>
        Assert.True(Odds.Of(Intent.Peace, Calm with { PlayerHurtUs = true, FriendsKilled = 1 }) < Odds.Of(Intent.Peace, Calm));

    [Fact]
    public void A_wounded_scav_alone_at_gunpoint_surrenders_far_more_easily()
    {
        var cornered = Calm with { Health = 0.3f, Distance = 8f, FriendsAlive = 0, PlayerAimsAtMe = true };
        Assert.True(Odds.Of(Intent.Surrender, cornered) > Odds.Of(Intent.Surrender, Calm) + 0.4f);
    }

    [Fact]
    public void A_captive_is_always_free_to_go() => Assert.Equal(1f, Odds.Of(Intent.Leave, Calm with { Disarmed = true, Leniency = -1f }));

    [Fact]
    public void A_captive_does_as_told() => Assert.Equal(1f, Odds.Of(Intent.Surrender, Calm with { Disarmed = true, Leniency = -1f, Refusals = 3 }));

    [Fact]
    public void Insults_never_convince() => Assert.Equal(0f, Odds.Of(Intent.Insult, Calm with { Persuasion = 1f, Leniency = 1f }));

    [Fact]
    public void Words_alone_never_make_it_certain() =>
        Assert.InRange(Odds.Of(Intent.Surrender, Calm with { Persuasion = 1f, FriendsAlive = 4 }), 0.02f, 0.5f);
}

public class AiReplyTests
{
    [Fact]
    public void Reads_json_wrapped_in_chatter()
    {
        var reply = AiReply.Parse("Ecco:\n```json\n{\"intent\":\"surrender\",\"persuasion\":3,\"yes\":\"<b>Ok!\",\"no\":\"Mai!\"}\n```");
        Assert.Equal(new AiReply(Intent.Surrender, 1f, "‹b›Ok!", "Mai!"), reply);
    }

    [Theory]
    [InlineData("Non sparo.")]
    [InlineData("{\"intent\": ")]
    [InlineData("{oops}")]
    public void Anything_else_is_no_reply(string text) => Assert.Null(AiReply.Parse(text));

    [Fact]
    public void Wrong_types_fall_back() =>
        Assert.Equal(new AiReply(Intent.None, 0f, "", ""), AiReply.Parse("{\"intent\":\"dance\",\"persuasion\":\"alta\",\"yes\":null}"));
}

public class VoiceTests
{
    private static readonly short[] Loud = Enumerable.Repeat((short)8000, 1600).ToArray();
    private static readonly short[] Quiet = new short[1600];

    [Fact]
    public void Cuts_a_sentence_out_of_silence()
    {
        var cutter = new SpeechCutter(() => 0.02f, 150);
        var sentences = Enumerable.Repeat(Quiet, 20).Concat(Enumerable.Repeat(Loud, 10)).Concat(Enumerable.Repeat(Quiet, 20))
            .Select(cutter.Add).OfType<short[]>().ToList();
        Assert.Equal(10 * 1600, Assert.Single(sentences).Count(s => s != 0));
    }

    [Fact]
    public void Ignores_a_bang()
    {
        var cutter = new SpeechCutter(() => 0.02f, 150);
        Assert.All(new[] { Quiet, Loud, Loud }.Concat(Enumerable.Repeat(Quiet, 20)), chunk => Assert.Null(cutter.Add(chunk)));
    }

    [Fact]
    public void Writes_a_valid_wav_header()
    {
        var wav = Wav.Encode(Loud);
        Assert.Equal(44 + 3200, wav.Length);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(16000, BitConverter.ToInt32(wav, 24));
        Assert.Equal(3200, BitConverter.ToInt32(wav, 40));
    }
}
