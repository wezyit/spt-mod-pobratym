using System.Text.RegularExpressions;
using Pobratym.Client.Talks;
using Pobratym.Client.Voice;
using Xunit;

namespace Pobratym.Client.Tests;

public class ExpressiveVoiceTests
{
    private static readonly ServerVoice[] List = [new("ru_m1", "ru", true, ["ru", "it"], true), new("am_1", "en", true, ["en", "it"], true)];
    private static readonly VoiceOf Killa = new("ru_m1", "it", 1f, "bossKilla");

    [Theory]
    [InlineData("[whispering, scared] Non sparare...", "Non sparare...")]
    [InlineData("Va bene [sigh] hai vinto. [laughs]", "Va bene hai vinto.")]
    [InlineData("[shouting Fermo!", "shouting Fermo!")]
    [InlineData("[sigh]", "")]
    [InlineData("Fermo!", "Fermo!")]
    public void Only_the_words_are_shown(string line, string words) => Assert.Equal(words, Delivery.Strip(line));

    [Fact]
    public void The_line_keeps_its_delivery_for_the_voice_but_a_lone_sigh_is_no_answer()
    {
        var reply = AiReply.Parse("""{"intent":"peace","persuasion":0.5,"gift":0,"yes":"[tired] Va bene.","no":"[sigh]"}""")!;
        Assert.Equal(("[tired] Va bene.", ""), (reply.Yes, reply.No));
    }

    [Fact]
    public void Tags_are_asked_for_only_when_the_voices_can_act()
    {
        Assert.Contains("square brackets", ScavPrompt.Build("Vasya", "assault", "it", default, [], false, [], true));
        Assert.DoesNotContain("square brackets", ScavPrompt.Build("Vasya", "assault", "it", default, [], false, []));
        var mate = new MateSituation("Taras", "Assault", "Calm", "it", 50, 5f, 1f, false, []);
        Assert.Contains("square brackets", MatePrompt.Build(mate, true));
        Assert.Contains("never in \"subtitle\"", MatePrompt.Meddle(mate, true, "uk", true));
        Assert.DoesNotContain("square brackets", MatePrompt.Meddle(mate, true, "uk"));
    }

    [Fact]
    public void Another_engine_never_finds_the_phrases_of_the_first()
    {
        var folder = Path.Combine(Path.GetTempPath(), "pobratym-" + Guid.NewGuid().ToString("N"));
        var bank = new PhraseBank(folder, _ => throw new InvalidOperationException(), action => action());
        var local = new Voices(List).Phrase(Killa, "Granata!", "shouting");
        var online = new Voices(List, "elevenlabs", true).Phrase(Killa, "Granata!", "shouting");
        // The files made before there were engines are still good
        Assert.Equal(new Spoken("ru_m1", "it", "Granata!"), local);
        Assert.StartsWith("elevenlabs-", Path.GetFileName(bank.PathOf(online)));
        string[] paths = [bank.PathOf(local), bank.PathOf(online), bank.PathOf(online with { Character = "assault" }), bank.PathOf(online with { Style = null }), bank.PathOf(online with { Engine = "gemini" })];
        Assert.Equal(paths.Length, paths.Distinct().Count());
        Assert.Equal(folder, Path.GetDirectoryName(bank.PathOf(online with { Engine = "../x" })));
    }

    [Fact]
    public void A_new_accent_makes_again_only_what_was_said_with_one()
    {
        var bank = new PhraseBank("x", _ => throw new InvalidOperationException(), action => action());
        string PathWith(int accent, string language) =>
            bank.PathOf(new Voices(List, "elevenlabs", true, accent).Phrase(Killa with { Language = language }, "Granata!", "shouting"));
        Assert.NotEqual(PathWith(0, "it"), PathWith(1, "it"));
        Assert.NotEqual(PathWith(1, "it"), PathWith(2, "it"));
        Assert.Equal(PathWith(0, "ru"), PathWith(1, "ru"));
    }

    [Fact]
    public void A_line_that_says_how_it_is_said_needs_no_style()
    {
        var voices = new Voices(List, "elevenlabs", true);
        Assert.Null(voices.Phrase(Killa, "[calm] Va bene.", "shouting").Style);
        Assert.Equal(("shouting", "bossKilla"), (voices.Phrase(Killa, "Va bene.", "shouting").Style, voices.Phrase(Killa, "Va bene.", "shouting").Character));
    }

    [Fact]
    public void Online_only_the_shouts_of_a_fight_are_prepared()
    {
        var (all, few) = (Phrases.Essential("ru"), Phrases.Essential("ru", true));
        Assert.Equal(10, few.Length);
        Assert.Subset(all.ToHashSet(), few.ToHashSet());
        Assert.All(few, line => Assert.NotNull(line.Style));
        Assert.Single(ParleyLines.Quick("it", true));
        Assert.True(Phrases.IsFight("OnRepeatedContact"));
        Assert.False(Phrases.IsFight("OnMutter"));
    }

    [Fact]
    public void Every_style_is_something_an_actor_can_follow()
    {
        var plain = new Regex("^[a-z ,]+$");
        Assert.All(Enum.GetValues<Remark>(), remark => Assert.Matches(plain, ParleyLines.StyleOf(remark)));
        Assert.Equal("shouting, desperate", ParleyLines.StyleOf("Нет, не стреляй! Давай поговорим!"));
        Assert.Null(ParleyLines.StyleOf("Boh."));
        Assert.Equal("shouting, panicked", Phrases.StyleOf("OnEnemyGrenade"));
        Assert.Null(Phrases.StyleOf("Whatever"));
    }

    [Fact]
    public void Scavs_share_their_shouts_and_bosses_keep_their_voice()
    {
        Assert.Equal("assault", Characters.VoiceRole("marksman"));
        Assert.Equal("bossKilla", Characters.VoiceRole("bossKilla"));
        Assert.Contains(new Voices(List).Usual(), who => who is { Voice: "ru_m1", Character: "assault" });
    }
}
