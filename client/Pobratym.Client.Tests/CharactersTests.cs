using Pobratym.Client.Lips;
using Pobratym.Client.Talks;
using Pobratym.Client.Voice;
using Xunit;

namespace Pobratym.Client.Tests;

public sealed class CharactersTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "pobratym-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    [Theory]
    [InlineData("assault", Kind.Scav)]
    [InlineData("pmcUSEC", Kind.Pmc)]
    [InlineData("followerBully", Kind.Guard)]
    [InlineData("bossBully", Kind.Boss)]
    [InlineData("infectedAssault", null)]
    [InlineData("shooterBTR", null)]
    public void Everyone_who_talks_has_a_kind(string role, Kind? expected) => Assert.Equal(expected, Characters.KindOf(role));

    [Fact]
    public void The_ai_knows_who_it_is()
    {
        Assert.StartsWith("You are Reshala", ScavPrompt.Build("Решала", "bossBully", "it", default, [], false, []));
        Assert.Contains("USEC", ScavPrompt.Build("Bob", "pmcUSEC", "it", default, [], false, []));
        Assert.Contains("a scav", ScavPrompt.Build("Vasya", "assault", "it", default, [], false, []));
    }

    [Fact]
    public void Bosses_never_surrender_and_the_others_are_harder_than_scavs()
    {
        var easy = new Situation { PlayerAimsAtMe = true, Distance = 5f, Health = 0.2f, FriendsKilled = 3, Persuasion = 1f, Leniency = 1f };
        Assert.Equal(0f, Odds.Of(Intent.Surrender, easy with { Kind = Kind.Boss, GroupKind = Kind.Boss }));
        Assert.Equal(0f, Odds.Of(Intent.GiveLoot, easy with { Kind = Kind.Boss, GroupKind = Kind.Boss }));

        var calm = new Situation { Distance = 20f, Health = 1f };
        foreach (var intent in new[] { Intent.Peace, Intent.Surrender })
        {
            var scav = Odds.Of(intent, calm);
            Assert.All([Kind.Pmc, Kind.Guard], kind => Assert.True(Odds.Of(intent, calm with { Kind = kind, GroupKind = kind }) < scav));
        }

        Assert.Equal(Odds.Of(Intent.Peace, calm with { GroupKind = Kind.Boss }), Odds.Of(Intent.Peace, calm with { Kind = Kind.Boss, GroupKind = Kind.Boss }));
    }

    [Fact]
    public void Screams_stay_the_games_own_and_words_become_ours()
    {
        Assert.All(new[] { "OnAgony", "OnDeath", "OnBeingHurt", "OnBreath", "OnCough" }, trigger => Assert.Empty(Phrases.For(trigger, "it")));
        Assert.Contains("Granata!", Phrases.For("OnEnemyGrenade", "it"));
        Assert.Contains("Grenade!", Phrases.For("OnEnemyGrenade", "EN"));
        Assert.Empty(Phrases.For("OnEnemyGrenade", "fr"));
        Assert.Contains("Граната!", Phrases.For("OnEnemyGrenade", "ru"));
        Assert.Empty(Phrases.Essential("fr"));
        Assert.Equal("Ворог попереду!", Phrases.Essential("uk")[0].Text);
    }

    [Fact]
    public void Every_character_has_a_voice_and_a_language_of_their_own()
    {
        Assert.Equal(Origin.Russian, Characters.OriginOf("assault", 3));
        Assert.Equal(Origin.American, Characters.OriginOf("bossKnight", 3));
        Assert.Equal(Origin.Ukrainian, Characters.OriginOf("pmcUSEC", 3));
        Assert.Equal(Origin.American, Characters.OriginOf("pmcUSEC", 4));

        string[] all = ["it", "en", "es", "fr", "pt"];
        ServerVoice[] list =
        [
            new("ru_m1", "ru", true, [.. all, "ru", "uk"], true), new("ru_m2", "ru", true, [.. all, "ru", "uk"], true),
            new("ru_f1", "ru", false, [.. all, "ru", "uk"], true), new("uk_m1", "uk", true, [.. all, "ru", "uk"], true),
            new("am_onyx", "en", true, all, true), new("am_eric", "en", true, all, false),
        ];
        var voices = new Voices(list);
        var (own, language) = voices.ByThemselves(Origin.Russian, 7)!.Value;
        Assert.Equal("ru", language);
        // The same voice in both languages
        Assert.Equal(own, voices.ToPlayer(Origin.Russian, "it", 7));
        Assert.Equal(("uk_m1", "uk"), voices.ByThemselves(Origin.Ukrainian, 7));
        Assert.Null(voices.ToPlayer(Origin.Russian, "de", 7));
        // Only men, and only the voices already downloaded
        Assert.All(Enumerable.Range(0, 20), person => Assert.Contains(voices.ToPlayer(Origin.Russian, "it", person), new[] { "ru_m1", "ru_m2" }));
        Assert.All(Enumerable.Range(0, 20), person => Assert.Equal("am_onyx", voices.ToPlayer(Origin.American, "it", person)));
        // The voice chosen in the panel, when it speaks that language
        Assert.Equal("ru_f1", voices.ToPlayer(Origin.Russian, "it", 7, "ru_f1"));
        Assert.Equal("uk_m1", voices.ByThemselves(Origin.Ukrainian, 7, "am_onyx")!.Value.Voice);
        Assert.Equal(4, voices.Usual().Count());

        // Without the Russian voices, Russians answer with an American accent and shout with the game's own voice
        var onlyKokoro = new Voices(list[4..]);
        Assert.Equal("am_onyx", onlyKokoro.ToPlayer(Origin.Russian, "it", 7));
        Assert.Null(onlyKokoro.ByThemselves(Origin.Russian, 7));
        Assert.False(Voices.None.AnyReady);
    }

    [Fact]
    public void The_bank_makes_the_urgent_phrase_first_and_remembers_it()
    {
        var made = new List<string>();
        PhraseBank Open() => new(_folder, phrase =>
        {
            made.Add(phrase.Text);
            return Task.FromResult<(byte[]?, string?)>((Wav.Encode([1, 2, 3]), null));
        }, action => action());

        var bank = Open();
        var later = new Spoken("v", "it", "dopo");
        var now = new Spoken("v", "it", "subito");
        bank.WantLater([later]);
        bank.Want(now);
        bank.Want(now);

        Run(bank, 0f, false, () => bank.Has(now));
        bank.Tick(0.5f, false, 1f);
        Assert.False(bank.Has(later));
        // In a raid what can wait does wait
        bank.Tick(2f, true, 1f);
        Assert.False(bank.Has(later));
        Run(bank, 2f, false, () => bank.Has(later));

        Assert.Equal(["subito", "dopo"], made);
        Assert.Equal([1, 2, 3], PcmSound.Decode(File.ReadAllBytes(bank.PathOf(now)))!.Samples);
        Assert.True(Open().Has(now));
        Assert.False(Open().Has(now with { Voice = "w" }));
    }

    [Fact]
    public void The_bank_keeps_what_was_spoken_and_never_asks_for_it_again()
    {
        PhraseBank Open() => new(_folder, _ => throw new InvalidOperationException("Asked again"), action => action());
        var bank = Open();
        var said = new Spoken("ru_m1", "it", "Va bene. Non sparo.", "elevenlabs-2", "assault", "relieved");
        bank.Keep(said, [], 24000);
        Assert.False(bank.Has(said));
        bank.Keep(said, [4, 5, 6], 24000);
        Assert.True(SpinWait.SpinUntil(() => bank.Has(said), 2000));
        bank.Keep(said, [7], 24000);
        bank.WantLater([said]);
        bank.Tick(0f, false, 1f);

        var sound = PcmSound.Decode(File.ReadAllBytes(Open().PathOf(said)))!;
        Assert.Equal([4, 5, 6], sound.Samples);
        Assert.Equal(24000, sound.SampleRate);
        Assert.Null(bank.LastError);
        Assert.True(Open().Has(said));
        // Another engine or another person is another voice
        Assert.False(bank.Has(said with { Engine = "gemini" }));
        Assert.False(bank.Has(said with { Character = "pmcBEAR" }));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void A_missing_voice_waits_without_stopping_the_others()
    {
        var tries = new List<string>();
        var bank = new PhraseBank(_folder, phrase =>
        {
            tries.Add(phrase.Voice);
            return Task.FromResult<(byte[]?, string?)>(phrase.Voice == "missing" ? (null, "Mancano le voci") : (Wav.Encode([1]), null));
        }, action => action());
        var missing = new Spoken("missing", "ru", "ciao");
        var other = new Spoken("other", "en", "hello");
        bank.Want(missing);
        bank.WantLater([missing with { Text = "due" }, other]);

        bank.Tick(0f, false, 1f);
        Run(bank, 20f, false, () => bank.Has(other));
        bank.Tick(40f, false, 1f);
        Assert.Equal(["missing", "other"], tries);
        bank.Tick(301f, false, 1f);
        Assert.Equal(["missing", "other", "missing"], tries);
        Assert.False(bank.Has(missing));
    }

    [Fact]
    public void The_radio_cuts_the_low_and_high_notes_and_adds_noise()
    {
        const int rate = 24000;
        static short[] Note(float pitch) => Enumerable.Range(0, rate).Select(i => (short)(8000 * MathF.Sin(MathF.Tau * pitch * i / rate))).ToArray();
        float Heard(float pitch)
        {
            // Two notes together, so that the one in the middle sets the volume
            var mixed = Note(1200f).Zip(Note(pitch), (a, b) => (short)(a + b)).ToArray();
            var radio = RadioEffect.Apply(new PcmSound(mixed, rate), new Random(1)).Samples.AsSpan(rate / 2, rate / 4);
            double real = 0, imaginary = 0;
            for (var i = 0; i < radio.Length; i++)
            {
                real += radio[i] * Math.Cos(Math.Tau * pitch * i / rate);
                imaginary += radio[i] * Math.Sin(Math.Tau * pitch * i / rate);
            }

            return (float)Math.Sqrt(real * real + imaginary * imaginary) / radio.Length;
        }

        var middle = Heard(1500f);
        Assert.True(Heard(80f) < middle / 5f, "bass");
        Assert.True(Heard(8000f) < middle / 5f, "treble");

        var silence = RadioEffect.Apply(new PcmSound(new short[rate], rate), new Random(1));
        Assert.True(silence.Samples.Length > rate);
        Assert.InRange(Wav.Loudness(silence.Samples), 0.001f, 0.05f);
    }

    private static void Run(PhraseBank bank, float now, bool onlyUrgent, Func<bool> done)
    {
        bank.Tick(now, onlyUrgent, 1f);
        // The file is written on another thread
        Assert.True(SpinWait.SpinUntil(done, 2000));
    }
}
