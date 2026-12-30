namespace Pobratym.Client.Talks;

/// <summary>What a scav knows when the player speaks to them.</summary>
public readonly record struct Situation()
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
    /// <summary>Both in cover, nobody shooting.</summary>
    public bool Standoff { get; init; }
    /// <summary>How many times the player's teammates have insulted them.</summary>
    public int Tension { get; init; }
    /// <summary>The player has already shot at them after an agreement.</summary>
    public bool Betrayed { get; init; }
    public bool Truce { get; init; }
    /// <summary>0 (honest) to 1 (would sell their mother), fixed for each person.</summary>
    public float Cunning { get; init; }
    /// <summary>-1 (coward) to 1 (brave), fixed for each scav.</summary>
    public float Courage { get; init; }
    /// <summary>-1 to 1: how convincing the AI found the player's words. 0 without AI.</summary>
    public float Persuasion { get; init; }
    /// <summary>-1 to 1, from the settings.</summary>
    public float Leniency { get; init; }
    /// <summary>0 (talks first) to 100 (shoots on sight), from the settings.</summary>
    public int Aggressiveness { get; init; } = Odds.UsualAggressiveness;
    /// <summary>The player's weapon is no threat: put away, lowered or pointed elsewhere.</summary>
    public bool WeaponDown { get; init; }
    /// <summary>What they have been able to see of the player's gear. Null if nothing.</summary>
    public Loadout? Seen { get; init; }
    /// <summary>What they want the player to leave behind before any peace, by name. Null if nothing.</summary>
    public string? Wants { get; init; }
    /// <summary>The player has waved at them, or raised their hands.</summary>
    public bool Greeted { get; init; }
    /// <summary>They are shooting at each other now, and talk without stopping.</summary>
    public bool InFight { get; init; }
}

public enum Outcome
{
    /// <summary>They asked for nothing.</summary>
    Chat,
    Agreed,
    /// <summary>Peace, if the player lowers the weapon first.</summary>
    Conditional,
    Refused,
}

/// <summary>What becomes of a scav who surrenders to a PMC.</summary>
public enum Fate
{
    Shoot,
    SendAway,
    /// <summary>They stay on their knees while the PMC goes away.</summary>
    Spare,
}

/// <summary>
/// The rules of the game: the AI understands the words and writes the lines, but the outcome is decided here,
/// so a scav can't be talked into anything by a clever sentence.
/// </summary>
public static class Odds
{
    /// <summary>Whoever is this close to a yes only wants to see the weapon down first.</summary>
    private const float NearlyYes = 0.3f;

    /// <summary>The setting that leaves the chances below as they are.</summary>
    public const int UsualAggressiveness = 30;

    /// <param name="roll">From 0 to 1, at random.</param>
    public static Outcome Judge(Intent intent, in Situation s, float roll)
    {
        if (intent == Intent.None)
        {
            return Outcome.Chat;
        }

        var chance = Of(intent, s);
        if (roll < chance)
        {
            return Outcome.Agreed;
        }

        var nearly = intent is Intent.Peace or Intent.Leave && chance > 0f && !s.Truce && !s.Disarmed && s.GroupKind <= Kind.Pmc && roll < chance + (s.InFight ? NearlyYes / 2f : NearlyYes);
        return !nearly ? Outcome.Refused : s.WeaponDown ? Outcome.Agreed : Outcome.Conditional;
    }

    public static float Of(Intent intent, in Situation s)
    {
        if (s.Betrayed && !s.Disarmed)
        {
            return 0f;
        }

        var chance = intent switch
        {
            Intent.Peace => Peace(s),
            // "On your knees" to someone who has already given up is an order, not a question
            Intent.Surrender => s.Disarmed ? 1f : Surrender(s),
            Intent.GiveLoot => s.Disarmed ? 0.85f : Surrender(s) - 0.1f,
            Intent.Gift => s.Disarmed ? 0.9f : Gift(s),
            // Something in return is worth more than words
            Intent.Trade => Peace(s) + 0.25f,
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

        chance += s.Persuasion * 0.2f + Kindness(s) * 0.5f - s.Refusals * 0.1f - Math.Min(s.Tension, 3) * 0.12f;
        chance += s.InFight ? InFight(s) : 0f;
        chance = Math.Clamp(chance, 0.02f, 0.95f);
        // Who is set to shoot on sight doesn't stop halfway either
        return s.InFight && s.Aggressiveness > UsualAggressiveness ? chance * (100 - s.Aggressiveness) / (100 - UsualAggressiveness) : chance;
    }

    /// <summary>How likely someone in cover is to be the one who asks to talk.</summary>
    public static float ToOpen(in Situation s)
    {
        if (!s.Standoff || s.Betrayed || s.GroupKind > Kind.Pmc)
        {
            return 0f;
        }

        var chance = s.Kind == Kind.Scav ? 0.3f : 0.2f;
        chance += s.PlayerIsScav || s.SameFaction ? 0.15f : 0f;
        chance += s.Health < 0.5f ? 0.25f : 0f;
        chance += Math.Min(s.FriendsKilled, 2) * 0.1f - Math.Min(s.FriendsAlive, 4) * 0.04f;
        return Temper(Math.Clamp(chance - s.Courage * 0.1f + s.Leniency * 0.3f + Awe(s) * 0.15f, 0f, 0.8f), s);
    }

    /// <summary>
    /// How likely someone who has just seen the player is to order them to stop instead of shooting at once.
    /// Never after a shot: whoever has been hurt doesn't ask questions.
    /// </summary>
    public static float ToChallenge(in Situation s)
    {
        if (s.Betrayed || s.PlayerHurtUs)
        {
            return 0f;
        }

        var chance = s.GroupKind switch
        {
            Kind.Scav => 0.8f,
            Kind.Pmc => s.SameFaction ? 0.8f : 0.65f,
            Kind.Guard => 0.25f,
            _ => 0.15f,
        };
        chance -= Math.Min(s.FriendsKilled, 3) * 0.2f;
        // The brave shoot first; whoever is hurt has less to gain from a fight
        chance += (s.Health < 0.5f ? 0.1f : 0f) - s.Courage * 0.1f + s.Leniency * 0.3f;
        // Nobody starts a fight with a walking tank if there is another way
        chance += Awe(s) * 0.1f;
        return Temper(Math.Clamp(chance, 0f, 0.9f), s);
    }

    /// <summary>How likely someone who surrenders is to come forward with the hands up, instead of getting down where they are.</summary>
    public static float ToComeForward(in Situation s)
    {
        // The brave would rather keep their distance; whoever limps stays where they are
        var chance = (s.Kind == Kind.Scav ? 0.5f : 0.25f) - s.Courage * 0.2f - (s.Health < 0.5f ? 0.15f : 0f);
        return Temper(Math.Clamp(chance, 0.05f, 0.8f), s);
    }

    /// <summary>
    /// How likely a scav who has already chosen words over bullets is to be frightened enough to come out with the hands up.
    /// Only one who is alone: the others would never let a coward decide for them.
    /// </summary>
    public static float ToGiveUp(in Situation s)
    {
        if (s.Kind != Kind.Scav || s.GroupKind != Kind.Scav || s.FriendsAlive > 0 || s.PlayerIsScav || s.Betrayed || s.Truce)
        {
            return 0f;
        }

        var chance = 0.1f - s.Courage * 0.12f + (s.Health < 0.5f ? 0.15f : 0f) + Math.Min(s.FriendsKilled, 2) * 0.1f + Awe(s) * 0.1f;
        return Math.Min(Temper(Math.Max(chance, 0f), s), 0.5f);
    }

    /// <summary>How likely a scav who is alone is to surrender to a PMC who isn't the player.</summary>
    public static float ToYield(in Situation s)
    {
        if (s.Kind != Kind.Scav || s.GroupKind != Kind.Scav || s.FriendsAlive > 0)
        {
            return 0f;
        }

        var chance = 0.25f - s.Courage * 0.15f + (s.Health < 0.5f ? 0.25f : 0f) + Math.Min(s.FriendsKilled, 2) * 0.1f;
        return Math.Min(Temper(Math.Max(chance, 0f), s), 0.6f);
    }

    /// <summary>What a PMC does with a scav who has surrendered to them.</summary>
    /// <param name="courage">Of the PMC: the hard ones take no prisoners.</param>
    public static Fate ToPrisoner(float courage, int aggressiveness, float roll)
    {
        var level = Math.Clamp(aggressiveness, 0, 100);
        var shoots = Math.Clamp(0.3f + courage * 0.2f + (level - UsualAggressiveness) / 140f, 0f, 0.9f);
        return roll < shoots ? Fate.Shoot : roll < shoots + (1f - shoots) * 0.6f ? Fate.SendAway : Fate.Spare;
    }

    /// <summary>-1 (an easy prey) to 1 (better not to fight them). The harder the people, the less a big gun impresses them.</summary>
    /// <summary>How likely someone is to give up when a teammate of the player calls on them to: as with the player, but a little less.</summary>
    /// <param name="s">With the distance from the teammate, who is aiming at them.</param>
    public static float ToObeyTeam(in Situation s) => Of(Intent.Surrender, s) * 0.7f;

    internal static float Awe(in Situation s) => s.Seen == null ? 0f : s.Seen.Might() * s.GroupKind switch
    {
        Kind.Scav => 1f,
        Kind.Pmc => 0.7f,
        Kind.Guard => 0.5f,
        _ => 0.3f,
    };

    /// <summary>How likely they are to want something the player carries before letting them go.</summary>
    public static float ToWant(in Situation s)
    {
        if (s.Truce || s.Disarmed || s.Betrayed || s.PlayerIsScav || s.SameFaction || s.Seen is not { } seen || (seen.Backpack ?? seen.SlungWeapon) == null)
        {
            return 0f;
        }

        var chance = s.GroupKind switch
        {
            Kind.Scav => 0.3f,
            Kind.Pmc => 0.2f,
            Kind.Guard => 0.35f,
            _ => 0.5f,
        };
        // Whoever robs someone needs the upper hand
        chance -= Awe(s) * 0.4f;
        chance += Math.Min(s.FriendsAlive, 4) * 0.05f - Math.Min(s.FriendsKilled, 3) * 0.1f;
        chance -= s.Health < 0.5f ? 0.2f : 0f;
        return Math.Clamp(chance + s.Courage * 0.1f - s.Leniency * 0.2f, 0f, 0.7f);
    }

    /// <summary>What becomes of an answer about peace when they want something first.</summary>
    /// <param name="asked">They have already said what they want: from then on an honest yes to the player's words is enough.</param>
    /// <param name="roll">The same as for <see cref="Judge"/>.</param>
    public static Outcome WithWish(Intent intent, Outcome outcome, in Situation s, bool asked, float roll)
    {
        if (outcome is not (Outcome.Agreed or Outcome.Conditional))
        {
            return outcome;
        }

        var talkedOut = roll < Of(intent, s) && s.Persuasion >= (asked ? 0f : 0.5f);
        return talkedOut ? Outcome.Agreed : Outcome.Conditional;
    }

    /// <summary>
    /// How likely someone who has chosen bullets is to shoot without a warning: never at 0, one in ten at the usual setting,
    /// always at 100, as in the plain game.
    /// </summary>
    /// <param name="sniper">Far away on a roof they usually don't warn anyone: only the peaceful settings change that.</param>
    public static float ToAmbush(int aggressiveness, bool sniper = false)
    {
        var level = Math.Clamp(aggressiveness, 0, 100);
        return level <= UsualAggressiveness
            ? (sniper ? 1f : 0.1f) * level / UsualAggressiveness
            : sniper ? 1f : 0.1f + 0.9f * (level - UsualAggressiveness) / (100 - UsualAggressiveness);
    }

    /// <summary>Seconds between a shouted threat and the first bullet: 2.4 at 0, 1.6 at the usual setting, 0.6 at 100.</summary>
    public static float ThreatSeconds(int aggressiveness)
    {
        var level = Math.Clamp(aggressiveness, 0, 100);
        return level <= UsualAggressiveness
            ? 2.4f - 0.8f * level / UsualAggressiveness
            : 1.6f - 1f * (level - UsualAggressiveness) / (100 - UsualAggressiveness);
    }

    /// <summary>At 0 nearly every chance to talk comes true, at 100 none does.</summary>
    private static float Temper(float chance, in Situation s) =>
        chance <= 0f ? 0f
        : s.Aggressiveness <= UsualAggressiveness ? chance + (0.95f - chance) * 0.8f * (UsualAggressiveness - s.Aggressiveness) / UsualAggressiveness
        : chance * (100 - s.Aggressiveness) / (100 - UsualAggressiveness);

    /// <summary>The peaceful are easier to convince too, but less so than to stop.</summary>
    private static float Kindness(in Situation s) => Math.Clamp(s.Leniency + (UsualAggressiveness - s.Aggressiveness) / 150f, -1f, 1f);

    /// <summary>How likely someone who makes peace is to seal it with something of theirs.</summary>
    public static float ToBeGenerous(in Situation s) =>
        s.GroupKind > Kind.Pmc ? 0f : Math.Clamp((s.Standoff ? 0.3f : 0.12f) + (s.Health < 0.5f ? 0.25f : 0f) - s.Cunning * 0.15f + s.Leniency * 0.2f, 0f, 0.8f);

    /// <summary>How likely an accepted peace is to be a lie: only for the sly ones, about one time in twenty overall.</summary>
    public static float ToBluff(in Situation s) =>
        s.Disarmed || s.Cunning < 0.6f ? 0f : (s.Cunning - 0.6f) * (s.GroupKind > Kind.Pmc ? 0.9f : 0.6f);

    /// <summary>Stopping in the middle of a fight is harder, but not for whoever is losing it.</summary>
    private static float InFight(in Situation s) =>
        -0.15f - s.Courage * 0.1f + (s.Health < 0.5f ? 0.1f : 0f) + (s.FriendsKilled > 0 && s.FriendsAlive == 0 ? 0.25f : 0f);

    private static float Gift(in Situation s)
    {
        var chance = s.Kind switch
        {
            Kind.Scav => 0.35f,
            Kind.Pmc => s.SameFaction ? 0.35f : 0.2f,
            _ => 0.03f,
        };
        chance += s.Truce ? 0.2f : 0f;
        chance -= s.PlayerHurtUs ? 0.2f : 0f;
        chance -= s.PlayerAimsAtMe ? 0.05f : 0f;
        return Math.Max(chance, 0.02f);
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
        // Nobody wants to be the first to come out
        chance += s.Standoff ? 0.2f : 0f;
        // Someone who is losing prefers to stop
        chance += s.Health < 0.5f ? 0.15f : 0f;
        chance += Awe(s) * 0.2f;
        chance += s.Greeted ? 0.15f : 0f;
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
        chance += Awe(s) * 0.25f;
        return Math.Max(chance, 0.02f);
    }
}
