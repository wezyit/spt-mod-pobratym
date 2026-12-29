using System.Numerics;

namespace Pobratym.Client.Lips;

/// <summary>A head as the game's own files describe it. No Unity type here, so it can be read away from the main thread.</summary>
public sealed class HeadMesh
{
    public required string Name { get; init; }
    public required Vector3[] Vertices { get; init; }
    public required Vector3[] Normals { get; init; }
    public required Vector4[] Tangents { get; init; }
    public required Vector2[] Uv { get; init; }
    public Vector2[]? Uv2 { get; init; }
    public required Vector4[] BoneWeights { get; init; }

    /// <summary>Four for each vertex.</summary>
    public required int[] BoneIndices { get; init; }

    /// <summary>Sixteen for each bone, row by row.</summary>
    public required float[][] BindPoses { get; init; }

    /// <summary>One list of triangles for each material.</summary>
    public required int[][] Triangles { get; init; }

    /// <summary>How far each vertex moves, for each shape that the mesh already has.</summary>
    public required Dictionary<string, Vector3[]> Shapes { get; init; }
}
