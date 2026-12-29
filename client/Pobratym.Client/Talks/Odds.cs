namespace Pobratym.Client.Talks;

/// <summary>What a scav knows when the player speaks to them.</summary>
public readonly record struct Situation
{
    public Kind Kind { get; init; }
    /// <summary>The hardest one of the group: a guard can't make peace against their boss's will.</summary>
    public Kind GroupKind { get; init; }
    /// <summary>Two PMCs of the same faction.</summary>
    public bool SameFaction { get; init; }
    /// <summary>The player is in a raid as a scav.</summary>
    public bool PlayerIsScav { get; init; }
    public bool PlayerHurtUs { get; init; }
    public int FriendsKilled { get; init; }
    public int FriendsAlive { get; init; }
    /// <summary>0 to 1.</summary>
    public float Health { get; init; }
    public float Distance { get; init; }
    public bool PlayerAimsAtMe { get; init; }
    /// <summary>How many times the player already asked and was refused.</summary>
    public int Refusals { get; init; }
    public bool Disarmed { get; init; }
    /// <summary>-1 (coward) to 1 (brave), fixed for each scav.</summary>
    public float Courage { get; init; }
    /// <summary>-1 to 1: how convincing the AI found the player's words. 0 without AI.</summary>
    public float Persuasion { get; init; }
    /// <summary>-1 to 1, from the settings.</summary>
    public float Leniency { get; init; }
}

/// <summary>
/// The rules of the game: the AI understands the words and writes the lines, but the outcome is decided here,
/// so a scav can't be talked into anything by a clever sentence.
/// </summary>
public static class Odds
{
    public static float Of(Intent intent, in Situation s)
    {
        var chance = intent switch
        {
            Intent.Peace => Peace(s),
            Intent.Surrender => Surrender(s),
            Intent.GiveLoot => s.Disarmed ? 0.85f : Surrender(s) - 0.1f,
            // Leaving someone alone is an easy thing to agree on
            Intent.Leave => s.Disarmed ? 1f : Peace(s) + 0.15f,
            _ => 0f,
        };
        if (chance <= 0f)
        {
            return 0f;
        }

        if (chance >= 1f)
        {
            return 1f;
        }

        chance += s.Persuasion * 0.2f + s.Leniency * 0.5f - s.Refusals * 0.1f;
        return Math.Clamp(chance, 0.02f, 0.95f);
    }

    private static float Peace(in Situation s)
    {
        var chance = (s.GroupKind, s.PlayerIsScav) switch
        {
            (Kind.Scav, true) => 0.8f,
            (Kind.Scav, false) => 0.45f,
            (Kind.Pmc, true) => 0.1f,
            (Kind.Pmc, false) => s.SameFaction ? 0.4f : 0.2f,
            // Bosses and their people normally leave scavs alone
            (_, true) => 0.6f,
            (Kind.Guard, false) => 0.08f,
            (_, false) => 0.12f,
        };
        chance -= s.PlayerHurtUs ? 0.25f : 0f;
        chance -= Math.Min(s.FriendsKilled, 3) * 0.12f;
        chance -= s.PlayerAimsAtMe ? 0.1f : 0f;
        chance -= s.Courage * 0.1f;
        // Someone who is losing prefers to stop
        chance += s.Health < 0.5f ? 0.15f : 0f;
        return Math.Max(chance, 0.02f);
    }

    private static float Surrender(in Situation s)
    {
        if (s.Kind == Kind.Boss)
        {
            return 0f;
        }

        var chance = s.Kind switch
        {
            Kind.Scav => 0.2f,
            Kind.Pmc => 0.05f,
            _ => -0.05f,
        };
        chance += s.PlayerAimsAtMe ? 0.15f : -0.05f;
        chance += s.Distance < 15f ? 0.1f : 0f;
        chance += s.Health < 0.5f ? 0.2f : 0f;
        chance += Math.Min(s.FriendsKilled, 3) * 0.1f;
        chance += s.FriendsAlive == 0 ? 0.15f : -0.08f * Math.Min(s.FriendsAlive, 4);
        chance -= s.Courage * 0.15f;
        return Math.Max(chance, 0.02f);
    }
}
