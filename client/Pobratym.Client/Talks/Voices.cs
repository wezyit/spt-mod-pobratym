namespace Pobratym.Client.Talks;

/// <summary>Which Kokoro voice each scav has. The same scav always sounds the same.</summary>
public static class Voices
{
    // Every voice speaks every language, with its own accent: that suits scavs, who come from everywhere.
    // The names are Kokoro's, and core/VoiceClient.cs has the whole list
    private static readonly string[] Men =
        ["am_onyx", "am_fenrir", "am_michael", "am_eric", "bm_george", "bm_lewis", "em_alex", "pm_alex", "im_nicola"];

    private static readonly string[] Languages = ["it", "en", "es", "fr", "pt"];

    /// <summary>Null when the server can't speak that language.</summary>
    public static string? For(string language, int person) =>
        Languages.Contains(language, StringComparer.OrdinalIgnoreCase) ? Men[person % Men.Length] : null;

    /// <summary>Every voice that <see cref="For"/> can give.</summary>
    public static string[] All(string language) => For(language, 0) == null ? [] : Men;

    /// <summary>Two scavs may get the same voice: pitch tells them apart.</summary>
    public static float PitchFor(int person) => 0.88f + person / Men.Length % 9 * 0.02f;
}
