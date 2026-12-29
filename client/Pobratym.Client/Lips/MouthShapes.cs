using System.Numerics;

namespace Pobratym.Client.Lips;

/// <summary>How far each vertex and normal of a head moves to make one sound.</summary>
public sealed record MouthShape(Vector3[] Moves, Vector3[] NormalMoves);

/// <summary>
/// Scav heads can't open their mouth, but the game holds a test head that can. All heads sit in the same place and have about
/// the same size, so each vertex of a scav head can follow the nearest ones of the test head.
/// </summary>
public static class MouthShapes
{
    public const string TestHead = "bear_head_0_blendshape";

    /// <summary>The shapes that <see cref="MouthTrack"/> uses, in its order.</summary>
    public static readonly string[] Names = ["phoneme_A", "phoneme_E", "phoneme_O"];

    private const int Neighbours = 12;
    private const float FullWithin = 0.012f;
    private const float NothingBeyond = 0.022f;
    private const float Spike = 0.003f;

    public static MouthShape[] Transfer(HeadMesh from, HeadMesh to)
    {
        var fromNormals = SmoothNormals(from.Vertices, from.Triangles);
        var weld = Weld(to.Vertices);
        var toNormals = SmoothNormals(to.Vertices, to.Triangles, weld);
        var links = Links(to.Triangles, weld);
        var sources = Names.Select(name => from.Shapes[name]).ToArray();
        var follow = Follow(from.Vertices, fromNormals, to.Vertices, toNormals, sources);

        return sources.Select(source =>
        {
            var moves = new Vector3[links.Length];
            for (var v = 0; v < to.Vertices.Length; v++)
            {
                var move = Vector3.Zero;
                foreach (var (vertex, weight) in follow[v])
                {
                    move += source[vertex] * weight;
                }

                moves[weld[v]] = move;
            }

            var smooth = Smooth(moves, links);
            var perVertex = Array.ConvertAll(weld, w => smooth[w]);
            var moved = to.Vertices.Select((v, i) => v + perVertex[i]).ToArray();
            var movedNormals = SmoothNormals(moved, to.Triangles, weld);
            return new MouthShape(perVertex, movedNormals.Select((n, i) => n - toNormals[i]).ToArray());
        }).ToArray();
    }

    /// <summary>For each vertex, which ones of the test head it follows and how much.</summary>
    private static (int Vertex, float Weight)[][] Follow(Vector3[] from, Vector3[] fromNormals, Vector3[] to, Vector3[] toNormals, Vector3[][] sources)
    {
        // Far from everything that moves there is nothing to look for
        var moving = Enumerable.Range(0, from.Length).Where(v => sources.Any(s => s[v].LengthSquared() > 1e-10f)).Select(v => from[v]).ToArray();
        var low = moving.Aggregate(Vector3.Min) - new Vector3(0.05f);
        var high = moving.Aggregate(Vector3.Max) + new Vector3(0.05f);

        var result = new (int, float)[to.Length][];
        Span<float> distances = stackalloc float[Neighbours];
        Span<int> nearest = stackalloc int[Neighbours];
        for (var v = 0; v < to.Length; v++)
        {
            result[v] = [];
            if (Vector3.Min(to[v], low) != low || Vector3.Max(to[v], high) != high)
            {
                continue;
            }

            distances.Fill(float.MaxValue);
            for (var s = 0; s < from.Length; s++)
            {
                var distance = Vector3.DistanceSquared(from[s], to[v]);
                if (distance >= distances[^1])
                {
                    continue;
                }

                var at = Neighbours - 1;
                for (; at > 0 && distances[at - 1] > distance; at--)
                {
                    distances[at] = distances[at - 1];
                    nearest[at] = nearest[at - 1];
                }

                distances[at] = distance;
                nearest[at] = s;
            }

            var fade = Math.Clamp((NothingBeyond - MathF.Sqrt(distances[0])) / (NothingBeyond - FullWithin), 0f, 1f);
            if (fade == 0f)
            {
                continue;
            }

            // The lips touch: the direction they face tells the upper one from the lower one
            var weights = new float[Neighbours];
            for (var k = 0; k < Neighbours; k++)
            {
                var facing = Math.Clamp(Vector3.Dot(fromNormals[nearest[k]], toNormals[v]), 0f, 1f);
                var away = MathF.Sqrt(distances[k]) + 5e-4f;
                weights[k] = (facing * facing + 1e-4f) / (away * away);
            }

            var total = weights.Sum();
            var follow = new (int, float)[Neighbours];
            for (var k = 0; k < Neighbours; k++)
            {
                follow[k] = (nearest[k], weights[k] / total * fade);
            }

            result[v] = follow;
        }

        return result;
    }

    private static Vector3[] Smooth(Vector3[] moves, int[][] links)
    {
        // First the spikes: whoever disagrees with all its neighbours takes their median
        for (var pass = 0; pass < 3; pass++)
        {
            var before = moves;
            moves = before.Select((move, i) =>
            {
                if (links[i].Length == 0)
                {
                    return move;
                }

                var median = new Vector3(
                    Median(links[i], n => before[n].X), Median(links[i], n => before[n].Y), Median(links[i], n => before[n].Z));
                return Vector3.Distance(move, median) > Spike ? median : move;
            }).ToArray();
        }

        for (var pass = 0; pass < 2; pass++)
        {
            var before = moves;
            moves = before.Select((move, i) => links[i].Length == 0
                ? move
                : 0.5f * move + 0.5f / links[i].Length * links[i].Aggregate(Vector3.Zero, (sum, n) => sum + before[n])).ToArray();
        }

        return moves;
    }

    private static float Median(int[] items, Func<int, float> value)
    {
        var sorted = Array.ConvertAll(items, i => value(i));
        Array.Sort(sorted);
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2f;
    }

    /// <summary>Unity splits a vertex where the texture has a seam: here the copies count as one, or the skin would tear.</summary>
    private static int[] Weld(Vector3[] vertices)
    {
        var known = new Dictionary<(int, int, int), int>();
        return Array.ConvertAll(vertices, v =>
        {
            var key = ((int)MathF.Round(v.X * 1e5f), (int)MathF.Round(v.Y * 1e5f), (int)MathF.Round(v.Z * 1e5f));
            if (!known.TryGetValue(key, out var id))
            {
                known[key] = id = known.Count;
            }

            return id;
        });
    }

    private static int[][] Links(int[][] triangles, int[] weld)
    {
        var links = Enumerable.Range(0, weld.Max() + 1).Select(_ => new SortedSet<int>()).ToArray();
        foreach (var part in triangles)
        {
            for (var t = 0; t < part.Length; t += 3)
            {
                for (var side = 0; side < 3; side++)
                {
                    var (a, b) = (weld[part[t + side]], weld[part[t + (side + 1) % 3]]);
                    if (a != b)
                    {
                        links[a].Add(b);
                        links[b].Add(a);
                    }
                }
            }
        }

        return links.Select(l => l.ToArray()).ToArray();
    }

    private static Vector3[] SmoothNormals(Vector3[] vertices, int[][] triangles, int[]? weld = null)
    {
        weld ??= Weld(vertices);
        var sums = new Vector3[weld.Max() + 1];
        foreach (var part in triangles)
        {
            for (var t = 0; t < part.Length; t += 3)
            {
                var (a, b, c) = (vertices[part[t]], vertices[part[t + 1]], vertices[part[t + 2]]);
                var normal = Vector3.Cross(b - a, c - a);
                sums[weld[part[t]]] += normal;
                sums[weld[part[t + 1]]] += normal;
                sums[weld[part[t + 2]]] += normal;
            }
        }

        return Array.ConvertAll(weld, w => sums[w].LengthSquared() > 0f ? Vector3.Normalize(sums[w]) : Vector3.Zero);
    }
}
