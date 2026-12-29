namespace Pobratym;

public enum VoiceEngine
{
    Kokoro,
    Supertonic,
}

/// <summary>A voice that an NPC can have. To drop one, delete its line: the client plugin asks the server for this list.</summary>
/// <param name="Name">What the plugin sends to /pobratym/npc/speak.</param>
/// <param name="Speaker">Its number inside the model.</param>
/// <param name="Native">The NPC's own language. In any other language it speaks with that accent.</param>
public sealed record NpcVoice(string Name, VoiceEngine Engine, int Speaker, string Native, bool Male)
{
    public static readonly IReadOnlyList<NpcVoice> All =
    [
        American("af_heart", 3, false),
        American("af_kore", 5, false),
        American("af_nova", 7, false),
        American("af_sarah", 9, false),
        American("am_adam", 11),
        American("am_echo", 12),
        American("am_eric", 13),
        American("am_fenrir", 14),
        American("am_liam", 15),
        American("am_michael", 16),
        American("am_onyx", 17),
        American("am_puck", 18),
        .. Eastern("ru"),
        .. Eastern("uk"),
        // Other accents, kept for whoever asks for them by name
        new("bm_george", VoiceEngine.Kokoro, 26, "en", true),
        new("bm_lewis", VoiceEngine.Kokoro, 27, "en", true),
        new("em_alex", VoiceEngine.Kokoro, 29, "es", true),
        new("ff_siwis", VoiceEngine.Kokoro, 30, "fr", false),
        new("if_sara", VoiceEngine.Kokoro, 35, "it", false),
        new("im_nicola", VoiceEngine.Kokoro, 36, "it", true),
        new("pm_alex", VoiceEngine.Kokoro, 43, "pt", true),
    ];

    public static NpcVoice? Find(string name) => All.FirstOrDefault(voice => voice.Name == name);

    /// <summary>Someone who speaks the language without an accent.</summary>
    public static NpcVoice DefaultFor(string language) => All.FirstOrDefault(voice => voice.Native == language) ?? All[0];

    private static NpcVoice American(string name, int speaker, bool male = true) => new(name, VoiceEngine.Kokoro, speaker, "en", male);

    /// <summary>Russians and Ukrainians share ten speakers: the language they are given makes the difference.</summary>
    private static NpcVoice[] Eastern(string language) =>
    [
        new($"{language}_m1", VoiceEngine.Supertonic, 5, language, true),
        new($"{language}_m2", VoiceEngine.Supertonic, 6, language, true),
        new($"{language}_m3", VoiceEngine.Supertonic, 7, language, true),
        new($"{language}_m4", VoiceEngine.Supertonic, 8, language, true),
        new($"{language}_m5", VoiceEngine.Supertonic, 9, language, true),
        new($"{language}_f1", VoiceEngine.Supertonic, 0, language, false),
        new($"{language}_f2", VoiceEngine.Supertonic, 1, language, false),
        new($"{language}_f3", VoiceEngine.Supertonic, 2, language, false),
        new($"{language}_f4", VoiceEngine.Supertonic, 3, language, false),
        new($"{language}_f5", VoiceEngine.Supertonic, 4, language, false),
    ];
}
