namespace Pobratym.Client.Team;

/// <summary>How the ones who stay fire at a place where an enemy hides: seconds of fire, then a pause between the two.</summary>
public readonly record struct Burst(float Fire, float LeastPause, float MostPause);

/// <summary>
/// What the job chosen in the panel changes in a raid: assaulter ("Assault"), sniper ("Marksman") and machine gunner ("Support").
/// The player is always the leader, and the others arrange themselves around them. A job never says who may be shot at: that is
/// for <see cref="Mate.MayShootAt"/>. No game object here, so it can be tested.
/// </summary>
public static class Roles
{
    /// <summary>Degrees from where the player is heading: assaulters at the sides, ready to pass, machine gunners behind them, the sniper last.</summary>
    /// <param name="nth">How many with the same job come before them.</param>
    public static float Behind(string style, int nth)
    {
        var side = nth % 2 == 0 ? 1f : -1f;
        var wider = nth / 2 * 25f;
        return style switch
        {
            "Marksman" => nth == 0 ? 180f : -side * (155f - wider),
            "Support" => side * (150f - wider),
            _ => side * (110f + wider),
        };
    }

    /// <summary>Who comes first after the player in a formation, and who closes it.</summary>
    public static int Rank(string style) => style switch { "Marksman" => 2, "Support" => 1, _ => 0 };

    /// <summary>Who goes in first through a door or across an opening. The medic is the last one to risk.</summary>
    public static int EntryOrder(string style, bool medic) => Rank(style) + (medic ? 10 : 0);

    /// <summary>Metres that count as further away when choosing who covers the others: the assaulter is needed among those who go.</summary>
    public static float CoverHandicap(string style) => style == "Assault" ? 8f : 0f;

    /// <summary>The machine gunner keeps an enemy's head down with long bursts, the sniper fires single aimed shots.</summary>
    public static Burst BurstOf(string style) => style switch
    {
        "Support" => new(1.6f, 0.3f, 0.8f),
        "Marksman" => new(0.25f, 1.6f, 2.8f),
        _ => new(0.7f, 0.5f, 1.2f),
    };

    /// <summary>Seconds they go on firing at a place before they stop to look.</summary>
    public static float PinsFor(string style) => style == "Support" ? 20f : 12f;

    /// <summary>Whether they fire at where the enemy hides also when nobody is going around: so that the others and the player can move.</summary>
    public static bool Suppresses(string style) => style == "Support";

    /// <summary>Whether they look for a place with a long view while the player stands still.</summary>
    public static bool Overwatches(string style) => style == "Marksman";

    /// <summary>
    /// Who suits a side to watch, the lowest first: the sniper where one sees far, the machine gunner where someone can only come
    /// from close by, such as a door.
    /// </summary>
    /// <param name="free">Metres free on that side.</param>
    public static int WatchOrder(string style, float free) => (style, free >= 15f) switch
    {
        ("Marksman", true) or ("Support", false) => 0,
        ("Marksman", false) => 2,
        _ => 1,
    };

    /// <summary>For the AI, which plays them.</summary>
    public static string InWords(string style) => style switch
    {
        "Marksman" => "sniper: you stay further back, find a spot with a long view and watch over the others",
        "Support" => "machine gunner: you keep the enemy's head down while the others move",
        _ => "assaulter: you are the first one in and you go around the enemy",
    };
}

/// <summary>A place from which the sniper could watch over the others.</summary>
/// <param name="View">Metres one sees from there, on average, along the best directions.</param>
/// <param name="Above">Metres above the player; negative when below.</param>
/// <param name="Walk">Metres to walk there.</param>
/// <param name="SeesPlayer">Nobody watches over someone they can't see.</param>
public readonly record struct Perch(float View, float Above, float Walk, bool SeesPlayer);

/// <summary>Where the sniper goes while the player stands still. No game object here, so it can be tested.</summary>
public static class Overwatch
{
    /// <summary>Metres from the player: the voice still reaches, and so does help.</summary>
    public const float Furthest = 22f;

    /// <summary>Metres after which the player has moved on, and the sniper with them.</summary>
    public const float Leaves = 8f;

    /// <summary>Seconds the player must have been still.</summary>
    public const float Patience = 4f;

    /// <summary>The best place by its position in the list, or -1 when none is clearly better than where they are.</summary>
    public static int Pick(Perch here, IReadOnlyList<Perch> perches)
    {
        var best = -1;
        var most = Score(here) + 8f;
        for (var i = 0; i < perches.Count; i++)
        {
            if (perches[i].SeesPlayer && perches[i].Walk <= 45f && Score(perches[i]) is var score && score > most)
            {
                (best, most) = (i, score);
            }
        }

        return best;
    }

    private static float Score(Perch perch) => perch.View + Math.Clamp(perch.Above, -3f, 6f) * 3f - perch.Walk * 0.3f - (perch.SeesPlayer ? 0f : 20f);
}
