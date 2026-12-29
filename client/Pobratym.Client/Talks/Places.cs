namespace Pobratym.Client.Talks;

public enum PlaceKind { Area, Building, Exit, Trader }

/// <summary>A place with a name, for whoever speaks of where things are. The map gives the list.</summary>
/// <param name="Name">In the player's language, without an article.</param>
/// <param name="X">In the game's coordinates, metres: X and Z are the ground, Y is the height.</param>
/// <param name="Radius">How far from the point one is still there.</param>
/// <param name="Open">False for an exit that can't be used now.</param>
public sealed record Place(string Name, PlaceKind Kind, float X, float Y, float Z, float Radius, bool Open = true);

/// <summary>A point as seen from another: how far on the ground, and towards which of the eight directions, clockwise from north.</summary>
public readonly record struct Bearing(float Metres, int Direction)
{
    /// <param name="northX">Where north is on this map, as a direction on the ground: it isn't always along Z.</param>
    public static Bearing Between(float fromX, float fromZ, float toX, float toZ, float northX, float northZ)
    {
        var (x, z) = (toX - fromX, toZ - fromZ);
        if (northX == 0f && northZ == 0f)
        {
            northZ = 1f;
        }

        var degrees = (MathF.Atan2(x, z) - MathF.Atan2(northX, northZ)) * 180f / MathF.PI;
        return new Bearing(MathF.Sqrt(x * x + z * z), (((int)MathF.Round(degrees / 45f) % 8) + 8) % 8);
    }

    /// <summary>Nobody says "63 metres": to the nearest 5, 10 or 50.</summary>
    public int Rounded
    {
        get
        {
            var step = Metres < 30f ? 5 : Metres < 200f ? 10 : 50;
            return Math.Max(5, (int)MathF.Round(Metres / step) * step);
        }
    }
}

public static class PlaceFinder
{
    /// <summary>How far outside a place one may still speak of being near it.</summary>
    private const float Near = 40f;

    /// <summary>The place around a point, or just outside of it. The smallest one that holds it says the most.</summary>
    public static Place? At(IEnumerable<Place> places, float x, float z) => places
        .Select(place => (Place: place, Outside: MathF.Max(0f, Distance(place, x, z) - place.Radius)))
        .Where(found => found.Outside <= Near)
        .OrderBy(found => found.Outside).ThenBy(found => found.Place.Radius)
        .Select(found => found.Place).FirstOrDefault();

    public static Place[] Exits(IEnumerable<Place> places, float x, float z) =>
        places.Where(place => place is { Kind: PlaceKind.Exit, Open: true }).OrderBy(place => Distance(place, x, z)).ToArray();

    private static float Distance(Place place, float x, float z) => MathF.Sqrt((place.X - x) * (place.X - x) + (place.Z - z) * (place.Z - z));
}

/// <summary>Someone's position as it is said to the player.</summary>
/// <param name="Near">The name of the place there, if it has one.</param>
public readonly record struct Whereabouts(string Name, Bearing From, string? Near = null);

public enum Question
{
    None,
    /// <summary>Where the teammates are.</summary>
    You,
    /// <summary>Where the nearest exit is, and how far.</summary>
    Exit,
    /// <summary>Where the enemies are.</summary>
    Enemies,
}

/// <summary>Questions about where things are, answered without any AI. Italian and English only: the AI has the same facts for the rest.</summary>
public static class QuestionReader
{
    private static readonly (Question Question, string[] Phrases)[] Rules =
    [
        (Question.Exit,
        [
            "quanto manca", "dov e l uscita", "dove l uscita", "dove e l uscita", "dove sono le uscite", "dov e l estrazione", "dove e l estrazione", "dove l estrazione",
            "dove usciamo", "dove si esce", "da che parte si esce", "uscita piu vicina", "estrazione piu vicina",
            "where s the exit", "where is the exit", "where s the extract", "where is the extract", "how far is the ex", "how far to the ex", "nearest ex", "closest ex",
        ]),
        (Question.Enemies,
        [
            "dove sono i nemici", "dov e il nemico", "dove e il nemico", "da dove spara", "da dove ci spara", "da dove mi spara", "vedete qualcuno", "vedi qualcuno", "li vedete", "lo vedete",
            "where are they", "where are the enem", "where s the enemy", "where is the enemy", "do you see any", "see anyone", "see anybody",
        ]),
        (Question.You,
        [
            "dove siete", "dove sei", "dove ti trovi", "dove vi trovate", "la vostra posizione", "la tua posizione",
            "where are you", "where you at", "what s your position", "your position",
        ]),
    ];

    public static Question Read(string text)
    {
        var padded = " " + IntentReader.Normalize(text) + " ";
        foreach (var (question, phrases) in Rules)
        {
            if (phrases.Any(phrase => padded.Contains(" " + phrase, StringComparison.Ordinal)))
            {
                return question;
            }
        }

        return Question.None;
    }
}

/// <summary>Where things are, in words. Null for the languages that have none.</summary>
public static class PlaceLines
{
    private static readonly string[] Italian = ["nord", "nord-est", "est", "sud-est", "sud", "sud-ovest", "ovest", "nord-ovest"];
    private static readonly string[] English = ["north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest"];

    private static bool? InItalian(string language) => language.ToLowerInvariant() switch { "it" => true, "en" => false, _ => null };

    private static string To(int direction) => "a " + Italian[direction];

    /// <summary>Directions and distances are from the player: they are the one who has to turn.</summary>
    /// <param name="call">The number of who speaks, as a word: see <see cref="CallReader.Word"/>. Null without one.</param>
    public static string? Contact(Bearing enemy, string? near, string language, string? call = null) => InItalian(language) switch
    {
        true => $"{(call == null ? "Contatto" : $"{call}, contatto")} {To(enemy.Direction)}, {enemy.Rounded} metri{(near == null ? "" : $", zona {near}")}!",
        false => $"{(call == null ? "Contact" : $"{call}, contact")} {English[enemy.Direction]}, {enemy.Rounded} metres{(near == null ? "" : $", near {near}")}!",
        _ => null,
    };

    /// <summary>
    /// A contact as it is shouted in a fight. Up to about a hundred metres it says only the direction and one of five distances:
    /// quicker to hear, and so few sentences that each one is recorded once and then reused.
    /// </summary>
    /// <returns>Repeats is false for a sentence that is unlikely to come back the same.</returns>
    public static (string Text, bool Repeats)? Shout(Bearing enemy, string? near, string language, string? call = null)
    {
        int? step = enemy.Metres switch { < 18f => 10, < 38f => 25, < 63f => 50, < 88f => 80, < 113f => 100, _ => null };
        var text = step is { } metres ? Contact(enemy with { Metres = metres }, null, language, call) : Contact(enemy, near, language, call);
        return text == null ? null : (text, step != null);
    }

    /// <summary>The first one is who speaks.</summary>
    public static string? Positions(IReadOnlyList<Whereabouts> team, string language)
    {
        if (InItalian(language) is not { } italian || team.Count == 0)
        {
            return null;
        }

        var near = team[0].Near;
        if (team.All(one => one.From.Metres < 10f))
        {
            return italian
                ? (team.Count == 1 ? "Sono qui con te" : "Siamo qui con te") + (near == null ? "." : $", zona {near}.")
                : (team.Count == 1 ? "I'm right here with you" : "We're right here with you") + (near == null ? "." : $", near {near}.");
        }

        return string.Join(", ", team.Select((one, i) =>
        {
            var place = i > 0 || near == null ? "" : italian ? $", zona {near}" : $", near {near}";
            var who = i > 0 ? one.Name : italian ? "Io sono" : "I'm";
            return one.From.Metres < 10f
                ? italian ? $"{who} qui con te{place}" : $"{who} right with you{place}"
                : italian ? $"{who} {one.From.Rounded} metri {To(one.From.Direction)}{place}" : $"{who} {one.From.Rounded} metres {English[one.From.Direction]}{place}";
        })) + ".";
    }

    /// <param name="exit">Null when no exit is known.</param>
    public static string? Exit(string? exit, Bearing from, string language) => (InItalian(language), exit) switch
    {
        (null, _) => null,
        (true, null) => "Non lo so, non ho un'uscita segnata.",
        (false, null) => "No idea, I've got no exit marked.",
        // In a straight line: nobody knows the walls in between
        (true, _) => $"La più vicina è {exit}: {from.Rounded} metri {To(from.Direction)}, in linea d'aria.",
        (false, _) => $"Closest is {exit}: {from.Rounded} metres {English[from.Direction]}, as the crow flies.",
    };

    /// <summary>Where a point is, as a sentence of its own.</summary>
    public static string? Spot(Bearing from, string? near, string language) => InItalian(language) switch
    {
        true => $"{from.Rounded} metri {To(from.Direction)}{(near == null ? "" : $", zona {near}")}.",
        false => $"{from.Rounded} metres {English[from.Direction]}{(near == null ? "" : $", near {near}")}.",
        _ => null,
    };

    public static string? NoEnemies(string language) => InItalian(language) switch
    {
        true => "Non vedo nessuno.",
        false => "I don't see anyone.",
        _ => null,
    };

    /// <summary>For the AI, always in English.</summary>
    public static string Fact(string what, Bearing from, string? near) =>
        $"{what}: {from.Rounded} metres {English[from.Direction]} of the player{(near == null ? "" : $", near {near}")}";
}
