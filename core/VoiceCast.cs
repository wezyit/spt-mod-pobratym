namespace Pobratym;

/// <summary>How each kind of character sounds, in words, for the services that can follow a description.</summary>
public static class VoiceCast
{
    /// <summary>To raise when the voices here change, so that the plugin makes again the phrases it keeps on disk.</summary>
    public const int Edition = 2;

    /// <summary>To raise when only the way ElevenLabs is asked for a foreign accent changes: the phrases in someone's own language stay good.</summary>
    public const int AccentEdition = 1;

    /// <summary>The voice that was chosen for bosses. Whoever has a name keeps their own.</summary>
    private const string BossActor = "pqHfZKP75CvOlQylNhV4"; // Bill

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
        // The first of the player's companions: nobody else in the raid should sound like them
        ["im_nicola"] = ("cjVigY5qzO86Huf0OWal", "Umbriel"), // Eric
        ["em_alex"] = ("TX3LPaxmHKxFdv7VOQHJ", "Achird"),
        ["pm_alex"] = ("bIHbv24MWmeRgasZH58o", "Puck"),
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

    public static string ElevenLabsVoice(NpcVoice voice, string? character) => voice.Male && RoleOf(voice, character) == Boss ? BossActor : Actor(voice).ElevenLabs;

    public static string GeminiVoice(NpcVoice voice) => Actor(voice).Gemini;

    /// <summary>How a kind of character sounds.</summary>
    /// <param name="Manner">For ElevenLabs, which reads it before every line. It is paid like the words of the line.</param>
    /// <param name="Style">For Gemini, with every line.</param>
    /// <param name="Age">Only for the voices that Gemini makes, like the next one.</param>
    private sealed record Role(string Manner, string Style, string? Age = null, string? Description = null)
    {
        public Role(string manner) : this(manner, manner) { }
    }

    /// <summary>The ElevenLabs words of these five were chosen by ear.</summary>
    private static readonly Role
        Scav = new(
            "hoarse, vicious, snarling through clenched teeth",
            "snarling through clenched teeth, vicious, threatening",
            "forties",
            "A vicious street predator with a smoke-ruined, gravelly throat. Snarls through clenched teeth, unpredictable, one second from violence"),
        Bear = new(
            "ice-cold killer, low and menacing, barely holding back rage",
            "ice-cold, low, menacing, barely holding back rage",
            "thirties",
            "An ice-cold special forces killer with a deep, rough chest voice. Low, controlled, menacing, rage barely held back"),
        American = new(
            "gravelly, ruthless mercenary, dark sneer, action movie menace",
            "gravelly, ruthless, dark sneer",
            "forties",
            "A ruthless mercenary with a deep, gravelly, whiskey-worn voice and a dark sneer, like the villain of an action movie"),
        Ukrainian = new(
            "battle-scarred, bitter, growling with contained fury",
            "bitter, growling, contained fury that explodes at the end",
            "forties",
            "A battle-scarred veteran with a deep, raw, torn voice. Bitter, growling, fury about to break out"),
        Boss = new(
            "deep, slow, terrifying crime lord, savoring every word, cruel chuckle",
            "slow, deep, cruel amusement, savoring every word",
            "fifties",
            "A terrifying crime lord with a very deep, slow, gravelly voice. Savors every word, amused and cruel, and never needs to shout");

    /// <param name="character">The game's name for the kind of character, or "mate" for a companion of the player.</param>
    private static Role RoleOf(NpcVoice voice, string? character) =>
        character is null ? new Role("natural, tense")
        : Known.TryGetValue(character, out var known) ? new Role(known)
        : character switch
        {
            // A friend: the only one who doesn't threaten
            "mate" => new Role("rough, warm, tired soldier"),
            "pmcBEAR" => Bear,
            "pmcUSEC" or "exUsec" or "pmcBot" => voice.Native == "uk" ? Ukrainian : American,
            _ when character.StartsWith("boss", StringComparison.Ordinal) => Boss,
            _ when character.StartsWith("follower", StringComparison.Ordinal) => new Role("threatening, blunt thug"),
            _ => Scav,
        };

    /// <summary>For ElevenLabs. <see cref="Style"/> is for Gemini.</summary>
    public static string Manner(NpcVoice voice, string? character) => RoleOf(voice, character).Manner;

    public static string Style(NpcVoice voice, string? character) => RoleOf(voice, character).Style;

    /// <summary>For the service that makes a voice out of a description.</summary>
    public static string Describe(NpcVoice voice, string? character)
    {
        var role = RoleOf(voice, character);
        var nation = Nation(voice.Native);
        var age = role.Age ?? (voice.Speaker % 2 == 0 ? "forties" : "thirties");
        var friend = character is null or "mate";
        return $"A {nation} {(voice.Male ? "man in his" : "woman in her")} {age}. {role.Description ?? $"Sounds {role.Manner}"}. "
            + $"{(friend ? "A" : "Cinematic, dangerous, a")} real person in a war zone, never a narrator{(friend ? "" : ", never friendly")}. Speaks every language with a strong {nation} accent.";
    }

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
