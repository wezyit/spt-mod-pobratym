namespace Pobratym.Client.Team;

public enum Formation
{
    /// <summary>Behind the player at the distance of their job, as before there were formations.</summary>
    Free,
    /// <summary>One after the other: corridors, woods, stairs.</summary>
    Column,
    /// <summary>Side by side with the player: open ground, an enemy ahead.</summary>
    Line,
    /// <summary>The player is the tip, the others open out behind.</summary>
    Wedge,
}

/// <summary>Where each one stands and which side they watch. No game object here, so it can be tested.</summary>
public static class Formations
{
    /// <summary>Metres on the right of the player and behind them, for whoever comes in that place of the living ones.</summary>
    public static (float Right, float Back) Place(Formation formation, int rank, int count)
    {
        var side = rank % 2 == 0 ? 1f : -1f;
        var row = rank / 2 + 1;
        return formation switch
        {
            // Not exactly in a row, or everyone would have a friend in the line of fire
            Formation.Column => (side * 0.9f, 3.5f * (rank + 1)),
            Formation.Line => (side * 4f * row, 0.5f),
            Formation.Wedge when IsRear(rank, count) => (0f, 3.5f * row),
            _ => (side * 3.5f * row, 3.5f * row),
        };
    }

    /// <summary>Degrees from where the team is heading to the side each one watches when they stop; positive is the right.</summary>
    public static float Watches(Formation formation, int rank, int count)
    {
        var side = rank % 2 == 0 ? 1f : -1f;
        return formation switch
        {
            Formation.Column => rank == count - 1 && count > 1 ? 180f : side * 70f,
            Formation.Line => side * 25f,
            _ => IsRear(rank, count) ? 180f : side * 60f,
        };
    }

    /// <summary>Whether to walk to their own place: with some slack, or they would shuffle at every step of the player.</summary>
    public static bool ShouldMove(float left, bool moving) => left > (moving ? 1.2f : 2.5f);

    /// <summary>An odd one out closes the wedge from behind.</summary>
    private static bool IsRear(int rank, int count) => count > 1 && count % 2 == 1 && rank == count - 1;
}

/// <summary>All around the player while they loot. No game object here, so it can be tested.</summary>
public static class Guarding
{
    /// <summary>Metres on the ground after which the player has moved off, and the guard is over.</summary>
    public const float Leaves = 8f;

    /// <summary>
    /// Which directions to watch: first where one can come from, such as a door or a corridor, which is where the way is free
    /// for longer, and each far from the others so that nobody watches the same side.
    /// </summary>
    /// <param name="free">Metres free in each direction, all around at the same angle from each other.</param>
    public static int[] Sides(IReadOnlyList<float> free, int count)
    {
        var longest = Math.Max(free.Max(), 0.1f);
        var chosen = new List<int>();
        while (chosen.Count < count && chosen.Count < free.Count)
        {
            chosen.Add(Enumerable.Range(0, free.Count).Where(i => !chosen.Contains(i))
                .MaxBy(i => free[i] / longest + (chosen.Count == 0 ? 0f : 1.5f * Math.Min(1f, chosen.Min(other => Apart(i, other, free.Count)) / (360f / count)))));
        }

        return [.. chosen];
    }

    /// <summary>Metres from the player at which to stand: out of their way, not beyond a wall, never far.</summary>
    public static float Distance(float free) => Math.Clamp(free * 0.6f, 1.5f, 6f);

    private static float Apart(int one, int other, int all)
    {
        var steps = Math.Abs(one - other);
        return Math.Min(steps, all - steps) * 360f / all;
    }
}
