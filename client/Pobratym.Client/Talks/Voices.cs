using Pobratym.Client.Voice;

namespace Pobratym.Client.Talks;

/// <summary>Which of our voices someone has.</summary>
/// <param name="Character">Who they are, for the voices that change with it: see <see cref="Characters.VoiceRole"/>.</param>
public readonly record struct VoiceOf(string Voice, string Language, float Pitch, string Character = "assault");

/// <summary>A voice as the server describes it.</summary>
/// <param name="Native">The language of its accent: en, ru or uk.</param>
/// <param name="Ready">False when it hasn't been downloaded.</param>
public sealed record ServerVoice(string Name, string Native, bool Male, string[] Languages, bool Ready)
{
    public bool Speaks(string language) => Languages.Contains(language, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Which of the server's voices each person has. The same person always sounds the same: with the player they speak the
/// player's language, with their own accent; by themselves they speak their own.
/// </summary>
/// <param name="engine">What makes them. Null from a server that only knows the local ones.</param>
/// <param name="expressive">True when they follow the instructions in square brackets.</param>
/// <param name="accent">Which way of making a foreign accent they have: a phrase kept with another one is made again.</param>
public sealed class Voices(IReadOnlyList<ServerVoice> all, string? engine = null, bool expressive = false, int accent = 0)
{
    private readonly string _engine = string.IsNullOrEmpty(engine) ? Spoken.Local : engine;

    // More would only mean more sentences to prepare: pitch already tells people apart
    private const int MostForEach = 5;

    public static readonly Voices None = new([]);

    public bool Expressive => expressive;

    /// <summary>Each new sentence costs the player money: only what is really needed.</summary>
    public bool AreOnline => _engine != Spoken.Local;

    /// <param name="style">How it is said, for a line that doesn't say it itself.</param>
    public Spoken Phrase(in VoiceOf who, string text, string? style) => AreOnline
        ? new Spoken(who.Voice, who.Language, text, _engine, who.Character, Delivery.Has(text) ? null : style, IsForeign(who) ? accent : 0)
        : new Spoken(who.Voice, who.Language, text);

    /// <summary>False when the player still has to download them, all of them.</summary>
    public bool AnyReady => all.Any(voice => voice.Ready);

    /// <summary>The voice for speaking to the player. Null when nobody can speak that language.</summary>
    /// <param name="wanted">The one chosen in the panel.</param>
    public string? ToPlayer(Origin origin, string language, int person, string? wanted = null) =>
        // Better the wrong accent than no voice
        Pick(origin, language, person, wanted) ?? Enum.GetValues<Origin>().Select(other => Pick(other, language, person, null)).FirstOrDefault(voice => voice != null);

    /// <summary>The voice and the language for speaking to anyone else. Null when there is no such voice.</summary>
    /// <param name="playerLanguage">For whoever has a voice that can't speak their own language: better that than two voices in one person.</param>
    public (string Voice, string Language)? ByThemselves(Origin origin, int person, string? wanted = null, string? playerLanguage = null) =>
        wanted != null && playerLanguage != null && !Has(wanted, LanguageOf(origin)) && Has(wanted, playerLanguage) ? (wanted, playerLanguage)
        : Pick(origin, LanguageOf(origin), person, wanted) is { } voice ? (voice, LanguageOf(origin)) : null;

    /// <summary>What is worth preparing before a raid: who, in which language. The Americans first: their engine is the slowest.</summary>
    public IEnumerable<VoiceOf> Usual() =>
        Enum.GetValues<Origin>().OrderByDescending(origin => origin == Origin.American).SelectMany(origin => For(origin, LanguageOf(origin)).Select(voice => new VoiceOf(voice.Name, LanguageOf(origin), 1f, origin == Origin.Russian ? "assault" : "pmcUSEC")));

    /// <summary>A little higher or lower for each person. The online voices are chosen one by one: they change less, or they would lose their character.</summary>
    public float PitchFor(int person) => AreOnline ? 0.97f + person / 20 % 9 * 0.0075f : 0.9f + person / 20 % 9 * 0.02f;

    private bool IsForeign(VoiceOf who) => all.Any(voice => voice.Name == who.Voice && !voice.Native.Equals(who.Language, StringComparison.OrdinalIgnoreCase));

    private string? Pick(Origin origin, string language, int person, string? wanted)
    {
        if (wanted != null && Has(wanted, language))
        {
            return wanted;
        }

        var voices = For(origin, language);
        return voices.Length == 0 ? null : voices[person % voices.Length].Name;
    }

    private bool Has(string name, string language) => all.Any(voice => voice.Name == name && voice.Ready && voice.Speaks(language));

    private ServerVoice[] For(Origin origin, string language) =>
        all.Where(voice => voice.Ready && voice.Male && voice.Native == LanguageOf(origin) && voice.Speaks(language)).Take(MostForEach).ToArray();

    private static string LanguageOf(Origin origin) => origin switch
    {
        Origin.American => "en",
        Origin.Ukrainian => "uk",
        _ => "ru",
    };
}
