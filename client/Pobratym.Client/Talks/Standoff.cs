namespace Pobratym.Client.Talks;

/// <summary>How a fight between someone and the player stands. The times are seconds since it last happened.</summary>
public readonly record struct Faceoff(bool SeesPlayer, float SinceSeen, float SinceFirstSeen, float SinceTheyShot, float SincePlayerShot);

/// <summary>A fight that has stopped by itself: both know about the other, both are in cover, nobody shoots.</summary>
public static class Standoff
{
    private const float Quiet = 3f;
    private const float Forgotten = 60f;

    public static bool Is(in Faceoff f) =>
        !f.SeesPlayer && f.SinceSeen is > Quiet and < Forgotten && f.SinceFirstSeen > 6f && f.SinceTheyShot > Quiet && f.SincePlayerShot > Quiet;
}

/// <summary>What someone would part with.</summary>
public static class Gifts
{
    private const int Most = 8;

    /// <summary>The positions of the things they may give, the most valuable first. To save their life they would give more.</summary>
    public static int[] Offerable(IReadOnlyList<int> values, Kind kind, bool lifeAtStake)
    {
        var limit = (kind == Kind.Scav ? 25_000 : 60_000) * (lifeAtStake ? 4 : 1);
        var all = Enumerable.Range(0, values.Count).OrderByDescending(i => values[i]).ToArray();
        var cheap = all.Where(i => values[i] <= limit).Take(Most).ToArray();
        // Nothing but treasures: the least of them
        return cheap.Length > 0 ? cheap : all.TakeLast(1).ToArray();
    }
}
