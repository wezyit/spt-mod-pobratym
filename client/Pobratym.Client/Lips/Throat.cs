using System.Numerics;

namespace Pobratym.Client.Lips;

/// <summary>Most scav heads are hollow: without something behind the lips, an open mouth would show the world behind them.</summary>
public static class Throat
{
    private const int Corners = 12;
    private const float Radius = 0.027f;
    private const float BehindLips = 0.03f;

    // In every head the lips meet here, and the face looks towards negative Y
    private static readonly Vector3 Lips = new(0f, 0f, 1.643f);

    /// <summary>The same head with a disc behind the lips, as one more part so that it can have its own material.</summary>
    public static HeadMesh Add(HeadMesh head)
    {
        var nearLips = Enumerable.Range(0, head.Vertices.Length)
            .Where(v => MathF.Abs(head.Vertices[v].X) < 0.008f && MathF.Abs(head.Vertices[v].Z - Lips.Z) < 0.012f && head.Vertices[v].Y < 0f).ToArray();
        if (nearLips.Length == 0)
        {
            return head;
        }

        var front = nearLips.MinBy(v => head.Vertices[v].Y);
        var center = Lips with { Y = head.Vertices[front].Y + BehindLips, Z = Lips.Z - 0.008f };
        var first = head.Vertices.Length;
        var disc = Enumerable.Range(0, Corners).Select(c => MathF.Tau * c / Corners)
            .Select(a => center + Radius * new Vector3(MathF.Cos(a), 0f, MathF.Sin(a))).ToArray();

        // Both sides, so it doesn't matter which one Unity takes as the front
        var triangles = Enumerable.Range(1, Corners - 2)
            .SelectMany(c => new[] { first, first + c, first + c + 1, first, first + c + 1, first + c }).ToArray();

        return new HeadMesh
        {
            Name = head.Name,
            Vertices = [.. head.Vertices, .. disc],
            Normals = [.. head.Normals, .. Enumerable.Repeat(-Vector3.UnitY, Corners)],
            Tangents = [.. head.Tangents, .. Enumerable.Repeat(new Vector4(1f, 0f, 0f, 1f), Corners)],
            Uv = [.. head.Uv, .. Enumerable.Repeat(head.Uv[front], Corners)],
            Uv2 = head.Uv2 == null ? null : [.. head.Uv2, .. Enumerable.Repeat(head.Uv2[front], Corners)],
            // It follows the bone of the lips
            BoneWeights = [.. head.BoneWeights, .. Enumerable.Repeat(head.BoneWeights[front], Corners)],
            BoneIndices = [.. head.BoneIndices, .. Enumerable.Repeat(head.BoneIndices[(front * 4)..(front * 4 + 4)], Corners).SelectMany(i => i)],
            BindPoses = head.BindPoses,
            Triangles = [.. head.Triangles, triangles],
            Shapes = [],
        };
    }
}
