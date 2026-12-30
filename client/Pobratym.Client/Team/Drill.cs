using System.Numerics;

namespace Pobratym.Client.Team;

/// <summary>What the squad says out loud during the drill.</summary>
public enum DrillCall { Flank, Grenade, Smoke }

/// <summary>Someone who could go around the enemy.</summary>
/// <param name="Free">Following the player, on their feet, and allowed to shoot at that enemy.</param>
/// <param name="ToEnemy">Metres.</param>
public readonly record struct Flanker(string Style, string Temper, bool Medic, float Health, bool Free, float ToEnemy);

/// <summary>
/// The instant reaction to contact: whoever is fired at answers at once, then two keep the enemy busy and one goes around.
/// Who, where and when; no game object here, so it can be tested. Positions are on the ground: Y is ignored.
/// </summary>
public static class Drill
{
    public const float Nearest = 12f;
    public const float Furthest = 75f;

    /// <summary>Metres around a frag in which there can be nobody but enemies.</summary>
    public const float Blast = 14f;

    /// <summary>The one who suits best, by their place in the list; -1 when nobody can, or when too few would stay to cover them.</summary>
    /// <remarks>The sniper goes only if the player asks: they are worth more where they see far.</remarks>
    /// <param name="chosen">The only ones the player asked, if they did.</param>
    public static int Pick(IReadOnlyList<Flanker> mates, IReadOnlyCollection<int>? chosen = null)
    {
        var best = -1;
        var most = float.MinValue;
        for (var i = 0; i < mates.Count; i++)
        {
            var mate = mates[i];
            if (!mate.Free || mate.Health < 0.5f || (chosen != null ? !chosen.Contains(i) : mate.Style == "Marksman"))
            {
                continue;
            }

            var score = mate.Style switch { "Assault" => 3f, "Marksman" => -4f, "Support" => -3f, _ => 0f }
                + mate.Temper switch { "Aggressive" => 2f, "Careful" => -2f, _ => 0f }
                + (mate.Medic ? -2f : 0f) + mate.Health - mate.ToEnemy / 30f;
            if (score > most)
            {
                (best, most) = (i, score);
            }
        }

        // The player and one teammate are enough to keep an enemy busy; alone the player is not
        return mates.Count < 2 ? -1 : best;
    }

    /// <summary>Where to come out: beside the enemy, seen from the player.</summary>
    /// <param name="right">On the player's right as they face the enemy.</param>
    public static Vector3 Beside(Vector3 player, Vector3 enemy, bool right)
    {
        var back = Flat(player - enemy);
        var distance = back.Length();
        if (distance < 0.1f)
        {
            return enemy;
        }

        // Seen from the enemy, the player's right is on their left
        var angle = (right ? -1f : 1f) * 70f * MathF.PI / 180f;
        var turned = new Vector3(back.X * MathF.Cos(angle) + back.Z * MathF.Sin(angle), 0f, -back.X * MathF.Sin(angle) + back.Z * MathF.Cos(angle));
        return enemy + turned / distance * Math.Clamp(distance * 0.6f, 12f, 28f);
    }

    /// <summary>
    /// Whether a way around is worth it: neither endless, nor on top of the enemy, nor across the fire of who covers it.
    /// </summary>
    /// <param name="shooters">The player and the ones who stay.</param>
    public static bool IsSafe(IReadOnlyList<Vector3> way, IReadOnlyList<Vector3> shooters, Vector3 enemy)
    {
        if (way.Count < 2)
        {
            return false;
        }

        var length = 0f;
        for (var i = 1; i < way.Count; i++)
        {
            var step = Vector3.Distance(way[i - 1], way[i]);
            length += step;
            var pieces = Math.Max(1, (int)(step / 2f));
            for (var piece = 0; piece <= pieces; piece++)
            {
                var place = Vector3.Lerp(way[i - 1], way[i], piece / (float)pieces);
                if (Flat(place - enemy).Length() < 9f)
                {
                    return false;
                }

                // Where they start from doesn't count: they are among the others
                if (Flat(place - way[0]).Length() > 5f && shooters.Any(shooter => IsInFire(shooter, enemy, place)))
                {
                    return false;
                }
            }
        }

        return length <= 90f && length <= Math.Max(35f, Flat(way[0] - enemy).Length() * 2.5f);
    }

    /// <summary>Whether someone stands between a shooter and their target, or close to that line.</summary>
    public static bool IsInFire(Vector3 shooter, Vector3 target, Vector3 friend)
    {
        var line = Flat(target - shooter);
        var length = line.Length();
        if (length < 0.1f)
        {
            return false;
        }

        line /= length;
        var offset = Flat(friend - shooter);
        var along = Vector3.Dot(offset, line);
        // A burst opens like a fan
        return along > 0f && along < length + 5f && (offset - line * along).Length() < 1f + along * 0.06f;
    }

    /// <summary>Whether a frag can be thrown: nobody who must not be hurt within the blast, nor in front of the hand.</summary>
    /// <param name="others">The player, the teammates, and whoever is talking, in a truce, surrendered or not involved.</param>
    public static bool MayThrow(Vector3 hand, Vector3 target, IEnumerable<Vector3> others, bool isFrag)
    {
        var distance = Flat(target - hand).Length();
        if (distance > 35f || distance < (isFrag ? Blast + 2f : 8f))
        {
            return false;
        }

        return others.All(other => (!isFrag || Vector3.Distance(other, target) > Blast) && !(Flat(other - hand).Length() < 12f && IsInFire(hand, target, other)));
    }

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };
}
