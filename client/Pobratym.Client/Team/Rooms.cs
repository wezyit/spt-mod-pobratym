using System.Numerics;

namespace Pobratym.Client.Team;

/// <summary>What the squad says out loud while it clears a room or gets past a dangerous place.</summary>
public enum RoomCall { Ready, Going, Clear, Contact, Someone, Locked, Stuck, NotAll, NoDoor, NoWay, NoStairs, Come }

/// <summary>A doorway, seen from the side the team is on.</summary>
/// <param name="Along">To the right of whoever goes in.</param>
/// <param name="Into">Straight ahead of them.</param>
public readonly record struct Doorway(Vector3 Middle, Vector3 Along, Vector3 Into, float Half)
{
    /// <param name="outside">Where the team is.</param>
    /// <param name="heading">Which way the player looks: it decides when they stand in the doorway itself.</param>
    public static Doorway Between(Vector3 one, Vector3 other, Vector3 outside, Vector3 heading)
    {
        var line = Rooms.Flat(other - one);
        var half = line.Length() / 2f;
        line = half < 0.01f ? Vector3.UnitX : line / (half * 2f);
        Vector3 into = new(-line.Z, 0f, line.X);
        var middle = (one + other) / 2f;
        var depth = Vector3.Dot(Rooms.Flat(outside - middle), into);
        if (Math.Abs(depth) < 0.5f ? Vector3.Dot(Rooms.Flat(heading), into) < 0f : depth > 0f)
        {
            into = -into;
        }

        return new Doorway(middle, new Vector3(into.Z, 0f, -into.X), into, half);
    }

    public Vector3 At(float along, float into) => Middle + Along * along + Into * into;

    /// <summary>Metres to the right of the middle.</summary>
    public float Side(Vector3 place) => Vector3.Dot(Rooms.Flat(place - Middle), Along);

    /// <summary>Metres beyond the threshold.</summary>
    public float Depth(Vector3 place) => Vector3.Dot(Rooms.Flat(place - Middle), Into);
}

/// <summary>A place one can walk to, and from which other one.</summary>
public readonly record struct Cell(Vector3 Place, int Steps, int From);

/// <summary>
/// Clearing a room without knowing it in advance: the game has no map of rooms, only doors and the ground one can walk on.
/// No game object here, so it can be tested.
/// </summary>
public static class Rooms
{
    /// <summary>Metres from the door within which it is still that room.</summary>
    public const float Reach = 12f;

    /// <summary>Square metres under which only one goes in: a cupboard, a toilet.</summary>
    public const int Tiny = 5;

    /// <summary>All the ground that can be reached on foot, a metre at a time, the closest first.</summary>
    /// <param name="step">Where one arrives going from a place to another; null when there is something in between.</param>
    public static List<Cell> Flood(Vector3 start, float reach, Func<Vector3, Vector3, Vector3?> step, int most = 220)
    {
        List<Cell> cells = [new(start, 0, -1)];
        HashSet<(int, int, int)> known = [Key(start, start)];
        for (var i = 0; i < cells.Count && cells.Count < most; i++)
        {
            foreach (var way in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
            {
                // From where the grid is, not from where the ground was found: small errors would add up
                var from = cells[i].Place;
                Vector3 wanted = new(start.X + MathF.Round(from.X - start.X) + way.X, from.Y, start.Z + MathF.Round(from.Z - start.Z) + way.Z);
                if (Flat(wanted - start).Length() > reach || known.Contains(Key(wanted, start)) || step(from, wanted) is not { } place || !known.Add(Key(place with { X = wanted.X, Z = wanted.Z }, start)))
                {
                    continue;
                }

                cells.Add(new Cell(place, cells[i].Steps + 1, i));
            }
        }

        return cells;

        // Two floors can be one above the other
        static (int, int, int) Key(Vector3 place, Vector3 start) =>
            ((int)MathF.Round(place.X - start.X), (int)MathF.Round(place.Z - start.Z), (int)MathF.Round((place.Y - start.Y) / 2f));
    }

    /// <summary>Whether a step goes through a doorway.</summary>
    public static bool Crosses(Vector3 from, Vector3 to, Vector3 one, Vector3 other)
    {
        return Side(one, other, from) * Side(one, other, to) < 0f && Side(from, to, one) * Side(from, to, other) < 0f;

        static float Side(Vector3 a, Vector3 b, Vector3 p) => (b.X - a.X) * (p.Z - a.Z) - (b.Z - a.Z) * (p.X - a.X);
    }

    /// <summary>
    /// Where to wait beside the door, never in front of it: in turn on one side and on the other, or all on the side with a wall to lean on.
    /// </summary>
    /// <param name="right">Metres free along the wall on the right of the door; the same for the left.</param>
    /// <returns>Metres along the wall and metres into the room, which are negative: they are still outside.</returns>
    public static (float Along, float Into)[] Stack(int count, float half, float right, float left)
    {
        var near = half + 0.7f;
        var hasRight = right >= near;
        var hasLeft = left >= near;
        var spots = new (float, float)[count];
        for (var i = 0; i < count; i++)
        {
            var onBoth = hasRight == hasLeft;
            var isRight = onBoth ? i % 2 == 0 : hasRight;
            var row = onBoth ? i / 2 : i;
            spots[i] = ((isRight ? 1f : -1f) * (near + row * 1.2f), -0.8f);
        }

        return spots;
    }

    /// <summary>
    /// Where the ones who go in end up, on opposite sides: out of the doorway, near the wall of the door, with the room in front of them.
    /// With a wall right beside the door that one goes deeper instead.
    /// </summary>
    /// <param name="isStraight">Whether that place is reached from the door without going around anything.</param>
    public static List<Vector3> Places(Doorway door, IReadOnlyList<Cell> cells, int count, Func<Vector3, bool> isStraight)
    {
        var inside = cells.Select(cell => cell.Place).Where(place => door.Depth(place) > 0.4f).ToList();
        var places = new List<Vector3>();
        if (inside.Count == 0)
        {
            return places;
        }

        // First towards where there is more room
        var side = inside.Sum(place => MathF.Sign(door.Side(place))) >= 0 ? 1f : -1f;
        for (var i = 0; i < count; i++, side = -side)
        {
            var free = inside.Where(place => places.All(other => Flat(other - place).Length() > 1.5f)).ToArray();
            if (free.Length == 0)
            {
                break;
            }

            places.Add(free.MaxBy(place =>
            {
                var beside = door.Side(place) * side;
                return Math.Min(beside, 3.5f) + 0.5f * Math.Min(door.Depth(place), 3f) - (beside > 0.8f ? Math.Max(0f, door.Depth(place) - 3f) * 0.3f : 0f) - (isStraight(place) ? 0f : 3f);
            }));
        }

        return places;
    }

    /// <summary>
    /// Which place along a way is the dangerous one: where one can be seen from furthest on the sides, such as an open door or a corridor.
    /// </summary>
    /// <param name="free">Metres free on the right and on the left at each metre of the way.</param>
    /// <returns>-1 when nothing opens on the sides.</returns>
    public static int Danger(IReadOnlyList<(float Right, float Left)> free)
    {
        var worst = -1;
        var most = 5f;
        // Where they are now and where they are going to are not what they have to get past
        for (var i = 1; i < free.Count - 1; i++)
        {
            var open = Math.Max(free[i].Right, free[i].Left);
            if (open > most)
            {
                (worst, most) = (i, open);
            }
        }

        return worst;
    }

    /// <summary>The first flat place on the next floor, or the landing when the floor is too far; -1 when there are no stairs.</summary>
    /// <param name="height">Of whoever has to climb, or go down.</param>
    public static int EndOfStairs(IReadOnlyList<Cell> cells, float height, bool up)
    {
        var landing = -1;
        for (var i = 0; i < cells.Count; i++)
        {
            var climbed = (cells[i].Place.Y - height) * (up ? 1f : -1f);
            if (climbed < 1.2f || cells.Count(other => Flat(other.Place - cells[i].Place).Length() is > 0.5f and < 1.6f && Math.Abs(other.Place.Y - cells[i].Place.Y) < 0.15f) < 3)
            {
                continue;
            }

            if (climbed >= 2.2f)
            {
                return i;
            }

            landing = landing < 0 ? i : landing;
        }

        return landing;
    }

    /// <summary>Points at regular distances along a way.</summary>
    public static List<Vector3> Along(IReadOnlyList<Vector3> corners, float step)
    {
        List<Vector3> points = [corners[0]];
        var missing = step;
        for (var i = 1; i < corners.Count; i++)
        {
            var from = corners[i - 1];
            while (Vector3.Distance(from, corners[i]) >= missing)
            {
                from += Vector3.Normalize(corners[i] - from) * missing;
                points.Add(from);
                missing = step;
            }

            missing -= Vector3.Distance(from, corners[i]);
        }

        if (Vector3.Distance(points[^1], corners[^1]) > 0.3f)
        {
            points.Add(corners[^1]);
        }

        return points;
    }

    internal static Vector3 Flat(Vector3 v) => v with { Y = 0f };
}

/// <summary>
/// What has been seen of a room. "Clear" is a promise: only what someone has really looked at counts, whatever the mod knows about who is there.
/// </summary>
public sealed class Sweep(IEnumerable<Vector3> places)
{
    private const float Furthest = 16f;
    // Half of what they notice in front of them
    private static readonly float Edge = MathF.Cos(50f * MathF.PI / 180f);
    private readonly Vector3[] _places = [.. places];
    private readonly HashSet<int> _seen = [];

    public int Left => _places.Length - _seen.Count;
    public bool IsDone => Left == 0;

    /// <param name="isFree">Whether nothing stands between the eyes and that place.</param>
    public void Look(Vector3 eyes, Vector3 direction, Func<Vector3, bool> isFree)
    {
        for (var i = 0; i < _places.Length; i++)
        {
            if (!_seen.Contains(i) && Sees(eyes, direction, _places[i]) && isFree(_places[i]))
            {
                _seen.Add(i);
            }
        }
    }

    public static bool Sees(Vector3 eyes, Vector3 direction, Vector3 place)
    {
        var to = place - eyes;
        var far = to.Length();
        // Underfoot there is nothing to look at
        return far < 1.5f || (far < Furthest && Vector3.Dot(Vector3.Normalize(Rooms.Flat(direction)), Rooms.Flat(to) / Math.Max(Rooms.Flat(to).Length(), 0.01f)) > Edge);
    }

    /// <summary>What to look at next: the closest place not yet seen, on their own side first. Null when there is none.</summary>
    /// <param name="isMine">Whether it is on the side of whoever asks.</param>
    public Vector3? Next(Vector3 from, Func<Vector3, bool> isMine)
    {
        Vector3? best = null;
        var least = float.MaxValue;
        for (var i = 0; i < _places.Length; i++)
        {
            var cost = Vector3.Distance(from, _places[i]) + (isMine(_places[i]) ? 0f : 20f);
            if (!_seen.Contains(i) && cost < least)
            {
                (best, least) = (_places[i], cost);
            }
        }

        return best;
    }

    /// <summary>After a fight inside: whoever was there has moved.</summary>
    public void Restart() => _seen.Clear();
}
