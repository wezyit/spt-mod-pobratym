namespace Pobratym;

/// <summary>A ready-made choice of who understands the player's voice. The same choices are in installer/installa.ps1.</summary>
/// <param name="KeyPage">Null when no key is needed.</param>
public sealed record SpeechService(string Name, SpeechProvider Provider, string Url, string Model, string? KeyPage)
{
    public static readonly SpeechService Whisper = new("Whisper sul tuo PC", SpeechProvider.Local, "", "", null);

    public static readonly SpeechService Groq = new(
        "Groq",
        SpeechProvider.Online,
        "https://api.groq.com/openai/v1",
        "whisper-large-v3-turbo",
        "https://console.groq.com/keys"
    );

    public static readonly SpeechService Deepgram = new(
        "Deepgram",
        SpeechProvider.Deepgram,
        "https://api.deepgram.com/v1",
        "nova-3",
        "https://console.deepgram.com"
    );

    public static readonly IReadOnlyList<SpeechService> All = [Whisper, Groq, Deepgram];
}
