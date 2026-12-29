using System.Text.RegularExpressions;

namespace Pobratym;

/// <summary>A line as the AI writes it, such as "[whispering, scared] Non sparare... [sigh] ti prego.", taken apart.</summary>
/// <param name="Style">How the whole line is said, from the brackets at its beginning; empty when it has none.</param>
/// <param name="Marked">The line without the style, with the sounds inside it still in brackets.</param>
/// <param name="Plain">Only the words.</param>
public sealed partial record SpokenText(string Style, string Marked, string Plain)
{
    /// <summary>The services charge for what they read, and a long direction confuses them.</summary>
    private const int LongestStyle = 80;

    /// <param name="style">For lines that have no brackets of their own.</param>
    public static SpokenText Read(string text, string? style = null)
    {
        var start = Start().Match(text);
        var written = start.Success ? Tidy(start.Groups[1].Value) : "";
        var marked = Spaces().Replace(text[start.Length..], " ").Trim();
        var plain = Spaces().Replace(Bracket().Replace(marked, " "), " ").Trim();
        return new SpokenText(written.Length > 0 ? written : Tidy(style ?? ""), marked, SpaceBefore().Replace(plain, "$1"));
    }

    private static string Tidy(string style)
    {
        style = Spaces().Replace(style.Replace('[', ' ').Replace(']', ' '), " ").Trim();
        return style.Length > LongestStyle ? style[..LongestStyle] : style;
    }

    [GeneratedRegex(@"^\s*\[([^\]]*)\]")]
    private static partial Regex Start();

    [GeneratedRegex(@"\[([^\]]*)\]")]
    internal static partial Regex Bracket();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s+([,.!?…])")]
    private static partial Regex SpaceBefore();
}
