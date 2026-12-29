namespace Pobratym;

/// <summary>How each kind of character sounds, in words, for the services that can follow a description.</summary>
public static class VoiceCast
{
    /// <summary>Who plays each of our voices in the two services. The names are theirs, and come with every account.</summary>
    private static readonly Dictionary<string, (string ElevenLabs, string Gemini)> Actors = new()
    {
        ["ru_m1"] = ("pNInz6obpgDQGcFmaJgB", "Fenrir"), // Adam
        ["ru_m2"] = ("N2lVS1w4EtoT3dr4eOWO", "Algenib"), // Callum
        ["ru_m3"] = ("SOYHLrjzK2X1ezoPC6cr", "Orus"), // Harry
        ["ru_m4"] = ("pqHfZKP75CvOlQylNhV4", "Rasalgethi"), // Bill
        ["ru_m5"] = ("nPczCjzI2devNBz1zQrb", "Alnilam"), // Brian
        ["uk_m1"] = ("JBFqnCBsd6RMkjVDRZzb", "Schedar"), // George
        ["uk_m2"] = ("CwhRBWXzGAHq8TQ4Fs17", "Iapetus"), // Roger
        ["uk_m3"] = ("iP95p4xoKVk53GoZ742B", "Charon"), // Chris
        ["uk_m4"] = ("onwK4e9ZLuTAKqWW03F9", "Sadaltager"), // Daniel
        ["uk_m5"] = ("IKne3meq5aSn9XLyUdCD", "Enceladus"), // Charlie
        ["am_adam"] = ("pNInz6obpgDQGcFmaJgB", "Charon"),
        ["am_echo"] = ("bIHbv24MWmeRgasZH58o", "Umbriel"), // Will
        ["am_eric"] = ("cjVigY5qzO86Huf0OWal", "Iapetus"), // Eric
        ["am_fenrir"] = ("SOYHLrjzK2X1ezoPC6cr", "Fenrir"),
        ["am_liam"] = ("TX3LPaxmHKxFdv7VOQHJ", "Zubenelgenubi"), // Liam
        ["am_michael"] = ("iP95p4xoKVk53GoZ742B", "Achird"),
        ["am_onyx"] = ("nPczCjzI2devNBz1zQrb", "Algieba"),
        ["am_puck"] = ("N2lVS1w4EtoT3dr4eOWO", "Puck"),
        ["bm_george"] = ("JBFqnCBsd6RMkjVDRZzb", "Schedar"),
        ["bm_lewis"] = ("onwK4e9ZLuTAKqWW03F9", "Sadaltager"),
    };

    private static readonly (string ElevenLabs, string Gemini)[] Men = [.. Actors.Values.Take(5)];

    private static readonly (string ElevenLabs, string Gemini)[] Women =
    [
        ("EXAVITQu4vr4xnSDxMaL", "Kore"), // Sarah
        ("XrExE9yKIg1WjnnlVkGX", "Gacrux"), // Matilda
        ("FGY2WhTYpPnrIDTdsKH5", "Laomedeia"), // Laura
        ("pFZP5JQG7iQjIQuC4Bku", "Vindemiatrix"), // Lily
        ("hpp4J3VqNfWAUOO0d1Us", "Autonoe"), // Bella
    ];

    /// <summary>Bosses and others whom players know by name. Words that a voice can follow, not their story.</summary>
    private static readonly Dictionary<string, string> Known = new()
    {
        ["bossBully"] = "smug, oily, greedy",
        ["bossKilla"] = "deep, brutal, growling",
        ["bossTagilla"] = "manic, roaring, laughing",
        ["bossKojaniy"] = "cold, slow, quiet menace",
        ["bossGluhar"] = "barking military commander",
        ["bossSanitar"] = "soft-spoken, polite, chilling",
        ["bossKnight"] = "dry, cynical, commanding",
        ["followerBigPipe"] = "jovial, booming, gravelly",
        ["followerBirdEye"] = "low, flat, laconic",
        ["bossZryachiy"] = "solemn, whispery, fanatical",
        ["bossBoar"] = "heavy, hoarse, bad-tempered",
        ["bossKolontay"] = "sarcastic, contemptuous",
        ["bossPartisan"] = "old, bitter, raspy",
        ["sectantPriest"] = "whispering, ominous",
        ["sectantWarrior"] = "whispering, ominous",
    };

    public static string ElevenLabsVoice(NpcVoice voice) => Actor(voice).ElevenLabs;

    public static string GeminiVoice(NpcVoice voice) => Actor(voice).Gemini;

    /// <param name="character">The game's name for the kind of character, or "mate" for a companion of the player.</param>
    public static string Manner(string? character) =>
        character is null ? "natural, tense"
        : Known.TryGetValue(character, out var known) ? known
        : character switch
        {
            "mate" => "rough, warm, tired soldier",
            "pmcBEAR" => "hard, disciplined soldier",
            "pmcUSEC" or "exUsec" or "pmcBot" => "terse, professional soldier",
            _ when character.StartsWith("boss", StringComparison.Ordinal) => "deep, arrogant, feared",
            _ when character.StartsWith("follower", StringComparison.Ordinal) => "threatening, blunt thug",
            _ => "hoarse, wary, streetwise",
        };

    /// <summary>For the service that makes a voice out of a description.</summary>
    public static string Describe(NpcVoice voice, string? character) =>
        $"A {Nation(voice.Native)} {(voice.Male ? "man" : "woman")} in {(voice.Male ? "his" : "her")} {(voice.Speaker % 2 == 0 ? "forties" : "thirties")}, {Manner(character)}. "
        + $"A real person in a war zone, never a narrator. Speaks every language with a strong {Nation(voice.Native)} accent.";

    /// <summary>Such as "Russian".</summary>
    public static string Nation(string language) => language switch
    {
        "ru" => "Russian",
        "uk" => "Ukrainian",
        "it" => "Italian",
        "es" => "Spanish",
        "fr" => "French",
        "pt" => "Brazilian",
        _ => "American",
    };

    private static (string ElevenLabs, string Gemini) Actor(NpcVoice voice) =>
        Actors.TryGetValue(voice.Name, out var actor) ? actor : voice.Male ? Men[voice.Speaker % Men.Length] : Women[voice.Speaker % Women.Length];
}
