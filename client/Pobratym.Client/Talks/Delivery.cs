using System.Text.RegularExpressions;

namespace Pobratym.Client.Talks;

/// <summary>How a line is to be said: "[whispering, scared] Don't shoot...". For the voice only, never for the eyes.</summary>
public static partial class Delivery
{
    /// <summary>What to ask of the AI, when the voices can act.</summary>
    public const string Request =
        """
        A voice actor will read your lines. Start each spoken line with how it is said, in square brackets, in English, 1 to 4 words, such as "[whispering, scared]" or "[shouting, furious]": choose it from the distance, the danger and your character. A short sound such as [sigh], [laughs] or [breathes heavily] may go inside, when it fits. The brackets don't count as words.
        """;

    public static bool Has(string? text) => text != null && Tag().IsMatch(text);

    /// <summary>Only the words.</summary>
    public static string Strip(string text) =>
        // A bracket left open is a mistake of the AI: better one word too many than no sentence
        Spaces().Replace(Tag().Replace(text, " ").Replace("[", "").Replace("]", ""), " ").Trim();

    [GeneratedRegex(@"\[[^\[\]]*\]")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
