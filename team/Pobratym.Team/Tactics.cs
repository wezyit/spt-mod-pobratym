namespace Pobratym.Team;

/// <summary>How a teammate behaves in a raid, as the player wants it. What is left empty follows from their job and temper.</summary>
public sealed class Tactics
{
    public const int MinDistance = 3, MaxDistance = 40, MinChase = 10, MaxChase = 150;

    /// <summary>Metres from the player when following. Null is what suits their job: <see cref="UsualDistance"/>.</summary>
    public int? Distance { get; set; }
    /// <summary>
    /// Metres from the player, or from the place they were told to keep, beyond which they let an enemy go and come back.
    /// Null is what suits their temper: <see cref="UsualChase"/>.
    /// </summary>
    public int? Chase { get; set; }
    public FireMode Fire { get; set; } = FireMode.Free;
    public Initiative Initiative { get; set; } = Initiative.Low;

    public static int UsualDistance(MateStyle style) => style switch
    {
        MateStyle.Marksman => 14,
        MateStyle.Support => 8,
        _ => 5,
    };

    public static int UsualChase(MateTemper temper) => temper switch
    {
        MateTemper.Careful => 20,
        MateTemper.Aggressive => 60,
        _ => 35,
    };

    public int DistanceOf(Teammate mate) => Distance ?? UsualDistance(mate.Style);

    /// <summary>Never so short that following itself is already too far.</summary>
    public int ChaseOf(Teammate mate) => Math.Max(Chase ?? UsualChase(mate.Temper), DistanceOf(mate) * 2);

    internal static Tactics Mended(Tactics? tactics)
    {
        tactics ??= new Tactics();
        tactics.Distance = tactics.Distance is { } distance ? Math.Clamp(distance, MinDistance, MaxDistance) : null;
        tactics.Chase = tactics.Chase is { } chase ? Math.Clamp(chase, MinChase, MaxChase) : null;
        return tactics;
    }
}

/// <summary>When a teammate shoots. Whoever is hit defends themselves in any case.</summary>
public enum FireMode
{
    /// <summary>At every enemy they see.</summary>
    Free,
    /// <summary>Only once somebody shoots at the team, or the player opens fire.</summary>
    WhenAttacked,
    /// <summary>Only when told "fuoco", until the fight is over.</summary>
    OnOrder,
}

/// <summary>What they do by themselves while the player stands still.</summary>
public enum Initiative
{
    /// <summary>Stay in their place and look around.</summary>
    Low,
    /// <summary>Take cover close by.</summary>
    Medium,
    /// <summary>Take cover further out, and change it now and then to watch other sides.</summary>
    High,
}
