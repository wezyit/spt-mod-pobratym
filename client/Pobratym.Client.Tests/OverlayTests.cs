using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class OverlayTests
{
    private static readonly short[] Loud = Enumerable.Range(0, 1600).Select(i => (short)(8000 * Math.Sin(i / 5.0))).ToArray();

    [Fact]
    public void Follows_a_sentence_from_the_key_to_the_answer()
    {
        var sign = new ChannelSign();
        sign.Listen(true);
        Assert.False(sign.HeardSomething);
        sign.Hear(Loud);
        Assert.True(sign.HeardSomething);
        Assert.InRange(sign.Level, 0.5f, 1f);
        // Holding the key for long doesn't close it
        sign.Tick(1000f);
        Assert.Equal(SignState.Listening, sign.State);

        sign.Transcribe(true, 0f);
        sign.Understood("Vuk, seguimi", 1f);
        Assert.Contains("Vuk, seguimi", sign.Text);
        sign.Answer("Vuk", "Ti seguo.", 2f);
        Assert.Equal((SignState.Answered, "Ti seguo.", ""), (sign.State, sign.Text, sign.Note));
        sign.Tick(20f);
        Assert.Equal(SignState.Hidden, sign.State);
    }

    [Fact]
    public void Silence_is_recognised()
    {
        var sign = new ChannelSign();
        sign.Listen(false);
        sign.Hear(new short[1600]);
        Assert.False(sign.HeardSomething);
        Assert.Equal(0f, sign.Level);
    }

    [Fact]
    public void An_ai_that_fails_is_told_with_the_answer()
    {
        var sign = new ChannelSign();
        sign.Understood("Non sparare", 0f);
        sign.Warn("L'AI non risponde.");
        sign.Answer("Vasya", "Va bene.", 1f);
        Assert.Equal("L'AI non risponde.", sign.Note);
    }

    [Fact]
    public void Small_talk_and_news_never_cover_a_sentence()
    {
        var sign = new ChannelSign();
        sign.Answer("Vasya", "Ehi.", 0f);
        Assert.Equal(SignState.Hidden, sign.State);
        sign.Listen(true);
        sign.Tell("POBRATYM", "Attivo.", "", 0f);
        sign.Answer("Vasya", "Ehi.", 0f);
        Assert.Equal(SignState.Listening, sign.State);
        sign.Alert("MANCA LA CHIAVE DELL'AI", "Compagni e NPC non possono risponderti.", "", 0f);
        Assert.Equal(SignState.Listening, sign.State);
    }

    [Fact]
    public void An_alert_takes_the_place_of_the_start_message()
    {
        var sign = new ChannelSign();
        sign.Tell("POBRATYM", "Attivo.", "", 0f);
        sign.Alert("MANCA LA CHIAVE DELL'AI", "Compagni e NPC non possono risponderti.", "", 0f);
        Assert.Equal(SignState.Failed, sign.State);
    }

    [Fact]
    public void Radio_clicks_are_short_and_not_too_loud()
    {
        foreach (var open in new[] { true, false })
        {
            var click = RadioClick.Make(open, new Random(1));
            Assert.InRange(click.Length / (float)RadioClick.Rate, 0.05f, 0.2f);
            Assert.InRange(click.Max(Math.Abs), 0.05f, 0.9f);
        }
    }

    [Fact]
    public void What_was_just_asked_for_is_told_without_losing_who_is_waiting()
    {
        var sign = new ChannelSign();
        sign.Ask("ABBASSA L'ARMA", "Premi U.", "", false);
        sign.Report(true, "ARMA COPIATA", "«M4A1 copiata»", "", 10f);
        Assert.Equal((SignState.Answered, "ARMA COPIATA"), (sign.State, sign.Title));
        sign.Tick(16f);
        Assert.Equal((SignState.Asking, "ABBASSA L'ARMA"), (sign.State, sign.Title));

        sign.Listen(true);
        sign.Report(false, "ARMA NON COPIATA", "", "", 20f);
        Assert.Equal(SignState.Listening, sign.State);
    }

    [Fact]
    public void Says_what_a_teammate_is_doing()
    {
        Assert.Equal("ti segue · 12 m", MateLook.Describe(Order.Follow, false, false, false, 12.2f));
        Assert.Equal("in combattimento · non spara · zitto · 3 m", MateLook.Describe(Order.Hold, true, true, true, 3f));
    }
}
