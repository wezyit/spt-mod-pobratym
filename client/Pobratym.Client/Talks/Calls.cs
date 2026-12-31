namespace Pobratym.Client.Talks;

/// <summary>How a teammate can be called.</summary>
/// <param name="Nick">"" for none.</param>
/// <param name="Number">0 for none: scavs are called by name.</param>
public readonly record struct CallSign(string Name, string Nick = "", int Number = 0);

/// <summary>
/// Who the player is speaking to: by name, by nickname or by number, one or more. The player is always number one.
/// A number is also a number of things ("due nemici"), so it only calls someone where a call would be: at the start, before what they have to do, or at the end.
/// </summary>
public static class CallReader
{
    private static readonly string[][] Numbers = [[], ["1", "uno", "one"], ["2", "due", "two"], ["3", "tre", "three"], ["4", "quattro", "four"], ["5", "cinque", "five"]];
    private static readonly string[] Italian = ["", "Uno", "Due", "Tre", "Quattro", "Cinque"];
    private static readonly string[] English = ["", "One", "Two", "Three", "Four", "Five"];
    private static readonly HashSet<string> And = ["e", "ed", "and"];

    /// <summary>What may come before a call without being part of it.</summary>
    private static readonly HashSet<string> Openers = ["ehi", "hey", "ei", "ok", "okay", "allora", "va", "bene", "numero", "number", "qui", "senti", "sentite", "ragazzi"];

    /// <summary>What may follow a number that calls someone, besides an order or a question.</summary>
    private static readonly HashSet<string> Verbs =
    [
        "hai", "vedi", "vai", "andate", "guarda", "guardate", "controlla", "controllate", "prendi", "prendete", "sei", "siete", "come", "cosa", "che", "chi", "dove", "quanto", "quanti", "mi", "ci",
        "rispondi", "rispondete", "tutto", "parla", "state", "stai", "avete", "vedete", "non", "tu", "voi", "qui", "ricevuto", "puoi", "potete", "dammi", "portami", "mettiti", "mettetevi",
        "do", "are", "can", "what", "where", "how", "who", "go", "you", "look", "check", "watch", "give", "bring", "report", "this", "come", "don", "get", "take", "keep",
    ];

    /// <summary>The number as it is said on the radio, null without one or in a language without lines.</summary>
    public static string? Word(int number, string language) => number is < 1 or > 5 ? null : language.ToLowerInvariant() switch
    {
        "it" => Italian[number],
        "en" => English[number],
        _ => null,
    };

    /// <returns>The names of who is called, in the order of the team. None is everyone.</returns>
    public static string[] Read(string text, IReadOnlyList<CallSign> team)
    {
        var words = Split(text);
        var called = new HashSet<string>();
        foreach (var mate in team)
        {
            foreach (var name in new[] { mate.Name, mate.Nick })
            {
                if (IntentReader.Normalize(name) is { Length: > 0 } wanted && words.Any(word => OrderReader.SoundsLike(word.Text, wanted)))
                {
                    called.Add(mate.Name);
                }
            }
        }

        if (team.Any(mate => mate.Number > 0))
        {
            var numbers = ReadNumbers(words, called.Count > 0);
            called.UnionWith(team.Where(mate => numbers.Contains(mate.Number)).Select(mate => mate.Name));
        }

        return team.Select(mate => mate.Name).Where(called.Contains).ToArray();
    }

    private static HashSet<int> ReadNumbers((string Text, bool Ends)[] words, bool named)
    {
        var found = new HashSet<int>();
        for (var i = 0; i < words.Length; i++)
        {
            if (NumberIn(words[i].Text) == 0)
            {
                continue;
            }

            // "Due, tre e quattro" is one call
            var start = i;
            var group = new List<int> { NumberIn(words[i].Text) };
            while (true)
            {
                var next = i + 1 < words.Length && And.Contains(words[i + 1].Text) ? i + 2 : i + 1;
                if (next >= words.Length || NumberIn(words[next].Text) == 0)
                {
                    break;
                }

                i = next;
                group.Add(NumberIn(words[i].Text));
            }

            var before = words[..start];
            var opens = before.All(word => Openers.Contains(word.Text) || And.Contains(word.Text)) || (named && start > 0 && And.Contains(words[start - 1].Text))
                || (before.Length > 0 && before[^1].Ends);
            var after = string.Join(' ', words[(i + 1)..].Select(word => word.Text));
            // "Uno, due, tre!" is a count, and nobody calls themselves
            var isCount = group[0] == 1 && group.Count > 1;
            var closes = after.Length == 0 && before.Length > 0 && (before[^1].Ends || EndsAnOrder(before));
            if (!isCount && ((opens && (after.Length == 0 || words[i].Ends || StartsSomething(after))) || closes))
            {
                found.UnionWith(group);
            }
        }

        return found;
    }

    /// <summary>"Seguimi due", but not "siamo in due", "voi due" or "tutti e tre".</summary>
    private static bool EndsAnOrder((string Text, bool Ends)[] before)
    {
        if (before[^1].Text is "in" or "voi" or "noi" or "altri" or "gli" or "i" or "le" or "e" or "per" or "tra" or "fra" or "a" or "you" or "the" or "other" or "all" or "and" or "for")
        {
            return false;
        }

        return OrderReader.Read(string.Join(' ', before.Select(word => word.Text)), []).Order != Order.None;
    }

    private static bool StartsSomething(string after)
    {
        var words = after.Split(' ');
        return Verbs.Contains(words[0]) || Openers.Contains(words[0])
            // What comes first must be the order itself: in "due nemici, spara" it isn't
            || Enumerable.Range(1, Math.Min(4, words.Length)).Any(count => OrderReader.StartsWithOrder(string.Join(' ', words[..count])));
    }

    private static int NumberIn(string word) => Math.Max(0, Array.FindIndex(Numbers, names => names.Contains(word)));

    /// <summary>Words without accents or capitals, and whether a pause follows each of them.</summary>
    private static (string Text, bool Ends)[] Split(string text)
    {
        var result = new List<(string, bool)>();
        foreach (var piece in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var inside = IntentReader.Normalize(piece).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < inside.Length; i++)
            {
                result.Add((inside[i], i == inside.Length - 1 && piece[^1] is ',' or '.' or '!' or '?' or ':' or ';'));
            }
        }

        return [.. result];
    }
}

/// <summary>A kind of teammate the player may ask for instead of a name: "chi ha il fucile di precisione".</summary>
public enum Speciality { None, Precision, Heavy, Light, Medic, Assault }

public static class SpecialityReader
{
    private static readonly string[] Asking = ["chi ha", "chi porta", "chi e il", "chi fa il", "quello con", "quella con", "who has", "who s got", "whoever has", "the one with", "who is the", "who s the"];

    private static readonly (Speciality Kind, string[] Words)[] Kinds =
    [
        (Speciality.Precision, ["cecchin", "precisione", "tiratore", "ottica", "sniper", "marksman", "scope"]),
        (Speciality.Heavy, ["mitragliatrice", "mitraglier", "lanciagranate", "machine gun", "machinegun", "gunner", "grenade launcher"]),
        (Speciality.Light, ["fucile a pompa", "pompa", "mitra ", "mitraglietta", "shotgun", "smg", "submachine"]),
        (Speciality.Medic, ["medico", "dottore", "medic", "doctor"]),
        (Speciality.Assault, ["assaltator", "assaulter"]),
    ];

    /// <summary>Only when they are the ones spoken to: "spara al cecchino" is about an enemy.</summary>
    public static Speciality Read(string text)
    {
        var plain = IntentReader.Normalize(text) + " ";
        var padded = " " + plain;
        var at = Asking.Select(asking => padded.IndexOf(" " + asking + " ", StringComparison.Ordinal)).Where(index => index >= 0).DefaultIfEmpty(-1).Min();
        foreach (var (kind, words) in Kinds)
        {
            if (words.Any(word => plain.StartsWith(word, StringComparison.Ordinal) || (at >= 0 && padded.IndexOf(" " + word, at, StringComparison.Ordinal) >= 0)))
            {
                return kind;
            }
        }

        return Speciality.None;
    }

    public static bool Suits(Speciality kind, IEnumerable<Arm> arms, bool medic) => kind switch
    {
        Speciality.Precision => arms.Contains(Arm.Precision),
        Speciality.Heavy => arms.Contains(Arm.Heavy),
        Speciality.Light => arms.Contains(Arm.Light),
        Speciality.Medic => medic,
        _ => false,
    };

    /// <summary>Whether it is the job they were given in the panel, whatever they carry now.</summary>
    public static bool IsJob(Speciality kind, string style) => (kind, style) is (Speciality.Precision, "Marksman") or (Speciality.Heavy, "Support") or (Speciality.Assault, "Assault");

    /// <summary>Who is meant: whoever has both the job and the weapon, or the weapon, or at least the job.</summary>
    public static string[] Best(Speciality kind, IReadOnlyCollection<(string Name, Arm[] Arms, bool Medic, string Style)> team)
    {
        var suited = team.Where(one => Suits(kind, one.Arms, one.Medic)).ToArray();
        var employed = team.Where(one => IsJob(kind, one.Style)).ToArray();
        var both = suited.Intersect(employed).ToArray();
        return [.. (both.Length > 0 ? both : suited.Length > 0 ? suited : employed).Select(one => one.Name)];
    }

    /// <summary>When nobody does.</summary>
    public static string? Nobody(string language) => language.ToLowerInvariant() switch
    {
        "it" => "Nessuno di noi ce l'ha.",
        "en" => "None of us has one.",
        _ => null,
    };
}
