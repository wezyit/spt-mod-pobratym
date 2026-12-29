namespace Pobratym.Client.Talks;

/// <summary>
/// Which of the server's voices each person has. The same person always sounds the same: with the player they speak the
/// player's language, with their own accent; by themselves they speak their own.
/// </summary>
public static class Voices
{
    // Kokoro's voices, for Americans. The names are in core/VoiceClient.cs
    private static readonly string[] American = ["am_onyx", "am_fenrir", "am_michael", "am_eric"];

    // Supertonic's voices, for Russians and Ukrainians
    private static readonly string[] Slavic = ["M1", "M2", "M3", "M4", "M5"];

    private static readonly string[] PlayerLanguages = ["it", "en", "es", "fr", "pt"];

    /// <summary>The voice for speaking to the player. Null when the server can't speak that language.</summary>
    public static string? ToPlayer(Origin origin, string language, int person) =>
        PlayerLanguages.Contains(language, StringComparer.OrdinalIgnoreCase) ? Pick(origin, person) : null;

    /// <summary>The voice of <see cref="ToPlayer"/> when the one for that origin hasn't been downloaded.</summary>
    public static string? Substitute(string voice, int person) => Slavic.Contains(voice) ? American[person % American.Length] : null;

    /// <summary>The voice and the language for speaking to anyone else.</summary>
    /// <param name="wanted">The voice chosen in the panel, used when it can speak that language.</param>
    public static (string Voice, string Language) ByThemselves(Origin origin, int person, string? wanted = null) =>
        (wanted != null && Slavic.Contains(wanted) == (origin != Origin.American) ? wanted : Pick(origin, person), LanguageOf(origin));

    /// <summary>Two people may get the same voice: pitch tells them apart.</summary>
    public static float PitchFor(int person) => 0.9f + person / 20 % 9 * 0.02f;

    /// <summary>What is worth preparing before a raid: who, in which language.</summary>
    public static IEnumerable<(string Voice, string Language)> Usual() =>
        Slavic.Select(voice => (voice, "ru")).Concat(American.Select(voice => (voice, "en"))).Concat(Slavic.Select(voice => (voice, "uk")));

    private static string Pick(Origin origin, int person)
    {
        var voices = origin == Origin.American ? American : Slavic;
        return voices[person % voices.Length];
    }

    private static string LanguageOf(Origin origin) => origin switch
    {
        Origin.American => "en",
        Origin.Ukrainian => "uk",
        _ => "ru",
    };
}
