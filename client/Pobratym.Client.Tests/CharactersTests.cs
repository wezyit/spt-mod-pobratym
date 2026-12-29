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
        Assert.StartsWith("You are Reshala", ScavPrompt.Build("Решала", "bossBully", default));
        Assert.Contains("USEC", ScavPrompt.Build("Bob", "pmcUSEC", default));
        Assert.Contains("a scav", ScavPrompt.Build("Vasya", "assault", default));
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
        Assert.Empty(Phrases.All("fr"));
        Assert.Equal("Contatto!", Phrases.All("it").First());
        Assert.Contains("In posizione.", Phrases.All("it"));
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
    public void Without_voices_the_bank_waits_and_tries_again()
    {
        var tries = 0;
        var bank = new PhraseBank(_folder, _ => Task.FromResult<(byte[]?, string?)>((null, ++tries > 0 ? "Mancano le voci" : null)), action => action());
        var phrase = new Spoken("v", "it", "ciao");
        bank.Want(phrase);

        bank.Tick(0f, true, 1f);
        bank.Tick(30f, true, 1f);
        Assert.Equal(1, tries);
        bank.Tick(61f, true, 1f);
        Assert.Equal(2, tries);
        Assert.False(bank.Has(phrase));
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
