using System.Text.RegularExpressions;

namespace Pobratym.Client.Talks;

/// <summary>
/// Short shouted words often come back from the transcription as others that sound the same. Only what has no other sensible meaning
/// in a raid is put right here, before anyone, the AI included, reads the sentence.
/// </summary>
public static class Mishearing
{
    private const RegexOptions Loosely = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // Names shorter than this look like too many pairs of common words
    private const int ShortestName = 5;

    // All of them heard in real raids, except for the variants of the same sound
    private static readonly (Regex Heard, string Meant)[] Italian =
    [
        // "Arediti", "Arrediti", "A renditi"
        (new(@"\ba ?r{1,2}en?diti\b", Loosely), "arrenditi"),
        // "C'è t'all'arma", "C'è talarma"
        (new(@"\bc['’]? ?[eè] t['’]? ?al{1,2}['’]? ?arma\b", Loosely), "getta l'arma"),
        // "Butalearmi"
        (new(@"\bbut{1,2}ale ?armi\b", Loosely), "butta le armi"),
        // "Sperate" is about hope, which nobody shouts here: it was taken for an order not to shoot
        (new(@"\bsperate\b", Loosely), "sparate"),
        // "Fermo. Mosparo."
        (new(@"\bmosparo\b", Loosely), "o sparo"),
    ];

    private static readonly Regex Pair = new(@"(?<![\p{L}'’])(\p{L}+) (\p{L}+)(?![\p{L}'’])", RegexOptions.CultureInvariant);
    private static readonly Regex Word = new(@"\p{L}+", RegexOptions.CultureInvariant);

    /// <param name="names">Of the teammates.</param>
    public static string Repair(string text, string language, IEnumerable<string> names)
    {
        if (language == "it")
        {
            foreach (var (heard, meant) in Italian)
            {
                text = heard.Replace(text, match => char.IsUpper(match.Value[0]) ? char.ToUpperInvariant(meant[0]) + meant[1..] : meant);
            }
        }

        foreach (var name in names.Where(name => name.Length >= ShortestName && name.All(char.IsLetter)).Distinct())
        {
            text = JoinName(text, name, language);
        }

        return text;
    }

    /// <summary>"So Kila viene qui" is "Sokil, vieni qui".</summary>
    private static string JoinName(string text, string name, string language)
    {
        var wanted = IntentReader.Normalize(name);
        for (var from = 0; Pair.Match(text, from) is { Success: true } pair;)
        {
            if (!OrderReader.SoundsLike(IntentReader.Normalize(pair.Groups[1].Value + pair.Groups[2].Value), wanted)
                // "A Sokil" already has the name in it
                || Word.Matches(pair.Value).Any(word => OrderReader.SoundsLike(IntentReader.Normalize(word.Value), wanted)))
            {
                // The second word may be the first of the next pair
                from = pair.Groups[2].Index;
                continue;
            }

            var rest = text[(pair.Index + pair.Length)..];
            if (language == "it" && rest.StartsWith(" viene ", StringComparison.OrdinalIgnoreCase))
            {
                rest = " vieni " + rest[" viene ".Length..];
            }

            text = text[..pair.Index] + name + "," + rest;
            from = pair.Index + name.Length;
        }

        return text;
    }
}
