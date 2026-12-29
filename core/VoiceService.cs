namespace Pobratym;

public enum VoiceProvider
{
    /// <summary>Kokoro and Supertonic on the player's own PC: free, but flat.</summary>
    Local,
    ElevenLabs,
    Gemini,
}

/// <summary>A ready-made choice of who gives the NPCs their voice.</summary>
/// <param name="KeyPage">Null when no key is needed.</param>
public sealed record VoiceService(string Name, VoiceProvider Provider, string Url, string Model, string? KeyPage)
{
    public static readonly VoiceService Local = new("Voci sul tuo PC", VoiceProvider.Local, "", "", null);

    public static readonly VoiceService ElevenLabs = new(
        "ElevenLabs",
        VoiceProvider.ElevenLabs,
        "https://api.elevenlabs.io",
        "eleven_v4_turbo",
        "https://elevenlabs.io/app/settings/api-keys"
    );

    public static readonly VoiceService Gemini = new(
        "Gemini",
        VoiceProvider.Gemini,
        "https://generativelanguage.googleapis.com",
        "gemini-3.8-flash-tts",
        "https://aistudio.google.com/apikey"
    );

    public static readonly IReadOnlyList<VoiceService> All = [Local, ElevenLabs, Gemini];
}
