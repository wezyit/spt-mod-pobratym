namespace Pobratym.Client.Talks;

public enum GoalPlace
{
    /// <summary>On the map of this raid.</summary>
    Here,
    /// <summary>On any map, so also on this one.</summary>
    Anywhere,
    /// <summary>Only on another map.</summary>
    Elsewhere,
    /// <summary>Not in a raid: handing something over, or speaking to a trader.</summary>
    Outside,
}

/// <summary>One thing that a mission asks for.</summary>
/// <param name="Text">The game's own words, in the game's language.</param>
/// <param name="Needed">How many are needed; not worth saying when it is one.</param>
/// <param name="Spot">Where it is, as seen from the player, when this map has a point for it.</param>
/// <param name="Near">The name of the place there.</param>
/// <param name="Id">The game's own, to know it again later.</param>
public sealed record Goal(string Text, bool Done, GoalPlace Place, int Have = 0, int Needed = 0, Bearing? Spot = null, string? Near = null, string Id = "")
{
    public bool ToDoNow => !Done && (Place is GoalPlace.Here or GoalPlace.Anywhere);
}

/// <summary>A mission that the player has accepted from a trader.</summary>
/// <param name="Trader">Empty when it has none.</param>
/// <param name="Story">What the trader said about it.</param>
/// <param name="ReadyToHandIn">Nothing is left to do but go back to the trader.</param>
public sealed record Mission(string Name, string Trader, string Story, IReadOnlyList<Goal> Goals, bool ReadyToHandIn = false)
{
    /// <summary>Something of it can be done in this raid, and it is meant for this map.</summary>
    public bool IsForHere => Goals.Any(goal => goal is { Done: false, Place: GoalPlace.Here });
    public bool CanBeDoneNow => Goals.Any(goal => goal.ToDoNow);
}

public static class MissionMaps
{
    // The game names maps in two ways: missions use the first one, raids and some of the conditions the others
    private static readonly Dictionary<string, string[]> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["55f2d3fd4bdc2d5f408b4567"] = ["factory4_day", "factory4_night"],
        ["59fc81d786f774390775787e"] = ["factory4_night", "factory4_day"],
        ["56f40101d2720b2a4d8b45d6"] = ["bigmap"],
        ["5704e3c2d2720bac5b8b4567"] = ["Woods"],
        ["5704e4dad2720bb55b8b4567"] = ["Lighthouse"],
        ["5704e554d2720bac5b8b456e"] = ["Shoreline"],
        ["5704e5fad2720bc05b8b4567"] = ["RezervBase"],
        ["5714dbc024597771384a510d"] = ["Interchange"],
        ["5714dc692459777137212e12"] = ["TarkovStreets"],
        ["5b0fc42d86f7744a585f9105"] = ["laboratory", "laboratory_dark"],
        ["653e6760052c01c1c805532f"] = ["Sandbox", "Sandbox_high", "Sandbox_start"],
        ["6733700029c367a3d40b02af"] = ["Labyrinth"],
        ["69af492a4819ea4ba10a69c5"] = ["Icebreaker"],
        ["6a8dd0941fc6ba7a9505908f"] = ["laboratory_event"],
        ["6a8dd1325e15a5ea2e010820"] = ["factory_event"],
    };

    /// <summary>Whether a mission's map is the one of this raid. Null when it is for any map, or for one that isn't known.</summary>
    /// <param name="wanted">What the mission says: an id, or "any".</param>
    /// <param name="raid">The raid's own name for its map, such as "bigmap".</param>
    public static bool? Matches(string? wanted, string? raid) =>
        wanted != null && raid != null && Names.TryGetValue(wanted, out var names) ? names.Contains(raid, StringComparer.OrdinalIgnoreCase) : null;

    /// <summary>Where a goal is, from everything that the mission says about it.</summary>
    /// <param name="outside">It is done at a trader or in the hideout.</param>
    /// <param name="named">The maps its own conditions name; none for any.</param>
    /// <param name="hasZones">It must be done at a precise point.</param>
    /// <param name="zoneFound">That point is on this map.</param>
    public static GoalPlace Place(bool outside, string? missionMap, IReadOnlyCollection<string> named, bool hasZones, bool zoneFound, string? raid)
    {
        if (outside)
        {
            return GoalPlace.Outside;
        }

        if (zoneFound)
        {
            return GoalPlace.Here;
        }

        if (named.Count > 0)
        {
            return named.Contains(raid ?? "", StringComparer.OrdinalIgnoreCase) ? GoalPlace.Here : GoalPlace.Elsewhere;
        }

        return Matches(missionMap, raid) switch
        {
            true => GoalPlace.Here,
            false => GoalPlace.Elsewhere,
            _ => hasZones ? GoalPlace.Elsewhere : GoalPlace.Anywhere,
        };
    }
}

/// <summary>What the AI is told of the player's missions, in English but for the game's own words.</summary>
public static class MissionFacts
{
    private const int MostTold = 5;
    private const int MostGoals = 6;
    private const int MostNamed = 8;
    private const int LongestStory = 300;

    /// <param name="map">The name of the place of this raid.</param>
    public static string[] For(IReadOnlyList<Mission> missions, string map)
    {
        if (missions.Count == 0)
        {
            return [];
        }

        var now = missions.Where(mission => mission.CanBeDoneNow).OrderBy(mission => mission.IsForHere ? 0 : 1).ToArray();
        var lines = new List<string> { $"This raid is on the map {map}." };
        foreach (var mission in now.Take(MostTold))
        {
            lines.Add($"- \"{mission.Name}\"{From(mission)}, {(mission.IsForHere ? "to do on this map" : "on any map unless its words name one")}.{Told(mission.Story)}");
            // What is left comes first: the rest may be cut
            foreach (var goal in mission.Goals.OrderBy(goal => goal.ToDoNow ? 0 : goal.Done ? 2 : 1).Take(MostGoals))
            {
                lines.Add($"  - [{State(goal)}] {goal.Text}{Count(goal)}{Where(goal)}");
            }
        }

        AddNames(lines, "Also open, if there is time", now.Skip(MostTold));
        AddNames(lines, "Finished, only to be handed in to the trader after the raid", missions.Where(mission => mission.ReadyToHandIn && !mission.CanBeDoneNow));
        AddNames(lines, "Accepted, but nothing to do for them here", missions.Where(mission => !mission.ReadyToHandIn && !mission.CanBeDoneNow));
        return [.. lines];
    }

    private static string From(Mission mission) => mission.Trader.Length > 0 ? $" from {mission.Trader}" : "";

    private static string Told(string story)
    {
        var plain = string.Join(' ', story.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return plain.Length == 0 ? "" : $" The trader said: {(plain.Length > LongestStory ? plain[..LongestStory] + "..." : plain)}";
    }

    private static string State(Goal goal) => goal switch
    {
        { Done: true } => "done",
        { Place: GoalPlace.Here } => "to do here",
        // The game doesn't always say the map but in words
        { Place: GoalPlace.Anywhere } => "to do, on any map unless its words name one",
        { Place: GoalPlace.Elsewhere } => "to do on another map",
        _ => "after the raid",
    };

    private static string Count(Goal goal) => goal is { Done: false, Needed: > 1 } ? $" ({Math.Clamp(goal.Have, 0, goal.Needed)} of {goal.Needed} done, {goal.Needed - Math.Clamp(goal.Have, 0, goal.Needed)} still to go)" : "";

    private static string Where(Goal goal) => goal is { Done: false, Place: GoalPlace.Here, Spot: { } spot } ? $" ({PlaceLines.Fact("the spot", spot, goal.Near)})" : "";

    private static void AddNames(List<string> lines, string what, IEnumerable<Mission> missions)
    {
        var names = missions.Take(MostNamed).Select(mission => $"\"{mission.Name}\"").ToArray();
        if (names.Length > 0)
        {
            lines.Add($"- {what}: {string.Join(", ", names)}.");
        }
    }
}

/// <summary>Whether the player is asking about the missions. Italian and English only: the AI covers the rest.</summary>
public static class MissionReader
{
    private static readonly string[] Phrases =
    [
        "mission", "obiettiv", "incaric", "quest ", "quests ", "guest ", "la task", "le task", "compito", "compiti",
        "cosa dobbiamo fare", "che dobbiamo fare", "cosa devo fare", "che devo fare", "cosa c e da fare", "cosa ci resta da fare", "cosa manca da fare",
        "objective", "the task", "our task", "what do we have to do", "what do we need to do", "what are we doing here", "what do i have to do", "what s left to do",
    ];

    public static bool Asks(string text)
    {
        var padded = " " + IntentReader.Normalize(text) + " ";
        return Phrases.Any(phrase => padded.Contains(" " + phrase, StringComparison.Ordinal));
    }
}

/// <summary>What there is to do, said without the AI. Null for the languages that have no lines.</summary>
public static class MissionLines
{
    public static string? Say(IReadOnlyList<Mission> missions, string language)
    {
        bool italian;
        switch (language.ToLowerInvariant())
        {
            case "it": italian = true; break;
            case "en": italian = false; break;
            default: return null;
        }

        var mission = missions.Where(one => one.CanBeDoneNow).OrderBy(one => one.IsForHere ? 0 : 1).FirstOrDefault();
        if (mission == null)
        {
            return italian ? "Qui non abbiamo missioni da fare." : "We've got no mission to do here.";
        }

        var next = NextGoal(mission)!;
        return $"{mission.Name}: {Describe(next, italian)}{(next.Spot is { } spot ? $" {PlaceLines.Spot(spot, next.Near, language)}" : "")}";
    }

    /// <summary>The nearest one, among those of this map if it has any. Null when nothing is left for this raid.</summary>
    public static Goal? NextGoal(Mission mission) =>
        mission.Goals.Where(one => one.ToDoNow).OrderBy(one => one.Place).ThenBy(one => one.Spot?.Metres ?? float.MaxValue).FirstOrDefault();

    /// <summary>What a teammate says of a mission by themselves. Null for the languages that have no lines.</summary>
    public static string? Say(MissionRemark remark, string language)
    {
        var (name, next) = (remark.Mission.Name, remark.Next);
        return (language.ToLowerInvariant(), remark.AfterGoal, next) switch
        {
            ("it", true, null) => $"Fatto. Per {name} qui abbiamo finito.",
            ("en", true, null) => $"Done. That's all for {name} here.",
            ("it", true, _) => $"Una in meno. Per {name} ci manca: {Describe(next, true)}",
            ("en", true, _) => $"One down. Still to do for {name}: {Describe(next, false)}",
            ("it", false, { }) => $"Ricordati la missione, {name}: {Describe(next, true)}",
            ("en", false, { }) => $"Remember the mission, {name}: {Describe(next, false)}",
            _ => null,
        };
    }

    private static string Describe(Goal goal, bool italian)
    {
        var count = goal.Needed > 1 ? italian ? $", {Math.Clamp(goal.Have, 0, goal.Needed)} su {goal.Needed}" : $", {Math.Clamp(goal.Have, 0, goal.Needed)} of {goal.Needed}" : "";
        return $"{goal.Text.TrimEnd('.', ' ')}{count}.";
    }
}
