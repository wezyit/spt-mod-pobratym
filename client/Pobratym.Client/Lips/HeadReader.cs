using System.Buffers.Binary;
using System.Numerics;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Pobratym.Client.Lips;

/// <summary>
/// Reads head meshes from the game's files on the player's disk: at runtime Unity refuses, because they are marked as not readable.
/// </summary>
public static class HeadReader
{
    // Unity's order of the vertex channels
    private const int Position = 0, Normal = 1, Tangent = 2, Uv0 = 4, Uv1 = 5, Weights = 12, Indices = 13;

    public static List<HeadMesh> Read(string bundlePath)
    {
        var manager = new AssetsManager();
        try
        {
            using var file = new FileStream(bundlePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bundle = manager.LoadBundleFile(file, bundlePath);
            var heads = new List<HeadMesh>();
            for (var i = 0; i < bundle.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
            {
                if (!bundle.file.IsAssetsFile(i))
                {
                    continue;
                }

                var assets = manager.LoadAssetsFileFromBundle(bundle, i);
                foreach (var info in assets.file.GetAssetsOfType(AssetClassID.Mesh))
                {
                    if (ReadMesh(manager.GetBaseField(assets, info)) is { } head)
                    {
                        heads.Add(head);
                    }
                }
            }

            return heads;
        }
        finally
        {
            manager.UnloadAll();
        }
    }

    /// <summary>Null when the mesh isn't stored the plain way that heads are.</summary>
    private static HeadMesh? ReadMesh(AssetTypeValueField mesh)
    {
        var data = mesh["m_VertexData"];
        var count = data["m_VertexCount"].AsInt;
        var bytes = data["m_DataSize"].AsByteArray;
        if (count == 0 || bytes.Length == 0 || mesh["m_MeshCompression"].AsInt != 0)
        {
            return null;
        }

        var channels = data["m_Channels.Array"].Children
            .Select(c => new Channel(c["stream"].AsInt, c["offset"].AsInt, c["format"].AsInt, c["dimension"].AsInt & 0xF)).ToArray();
        var starts = StreamStarts(channels, count, out var strides);

        float[] Channel(int index, int size)
        {
            var values = new float[count * size];
            var channel = channels[index];
            var width = SizeOf(channel.Format);
            for (var v = 0; v < count; v++)
            {
                var at = starts[channel.Stream] + v * strides[channel.Stream] + channel.Offset;
                for (var d = 0; d < Math.Min(size, channel.Dimension); d++)
                {
                    values[v * size + d] = ReadValue(bytes.AsSpan(at + d * width), channel.Format);
                }
            }

            return values;
        }

        if (new[] { Position, Normal, Tangent, Uv0, Weights, Indices }.Any(c => c >= channels.Length || channels[c].Dimension == 0))
        {
            return null;
        }

        var indexBytes = mesh["m_IndexBuffer.Array"].AsByteArray;
        var wide = mesh["m_IndexFormat"].AsInt == 1;
        return new HeadMesh
        {
            Name = mesh["m_Name"].AsString,
            Vertices = Vectors3(Channel(Position, 3)),
            Normals = Vectors3(Channel(Normal, 3)),
            Tangents = Vectors4(Channel(Tangent, 4)),
            Uv = Vectors2(Channel(Uv0, 2)),
            Uv2 = channels[Uv1].Dimension == 0 ? null : Vectors2(Channel(Uv1, 2)),
            BoneWeights = Vectors4(Channel(Weights, 4)),
            BoneIndices = Array.ConvertAll(Channel(Indices, 4), v => (int)v),
            BindPoses = mesh["m_BindPose.Array"].Children.Select(m => m.Children.Select(e => e.AsFloat).ToArray()).ToArray(),
            Triangles = mesh["m_SubMeshes.Array"].Children.Select(s => ReadTriangles(s, indexBytes, wide)).ToArray(),
            Shapes = ReadShapes(mesh["m_Shapes"], count),
        };
    }

    private static int[] ReadTriangles(AssetTypeValueField part, byte[] bytes, bool wide)
    {
        var first = part["firstByte"].AsInt;
        var baseVertex = part["baseVertex"].AsInt;
        var triangles = new int[part["indexCount"].AsInt];
        for (var i = 0; i < triangles.Length; i++)
        {
            triangles[i] = baseVertex + (wide
                ? BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(first + i * 4))
                : BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(first + i * 2)));
        }

        return triangles;
    }

    private static Dictionary<string, Vector3[]> ReadShapes(AssetTypeValueField shapes, int count)
    {
        var moves = shapes["vertices.Array"].Children;
        var frames = shapes["shapes.Array"].Children;
        var result = new Dictionary<string, Vector3[]>();
        foreach (var channel in shapes["channels.Array"].Children)
        {
            // The last frame is the full movement
            var frame = frames[channel["frameIndex"].AsInt + channel["frameCount"].AsInt - 1];
            var first = frame["firstVertex"].AsInt;
            var deltas = new Vector3[count];
            for (var i = first; i < first + frame["vertexCount"].AsInt; i++)
            {
                var move = moves[i]["vertex"];
                deltas[moves[i]["index"].AsInt] = new Vector3(move["x"].AsFloat, move["y"].AsFloat, move["z"].AsFloat);
            }

            result[channel["name"].AsString] = deltas;
        }

        return result;
    }

    /// <summary>The streams follow one another, each starting at a multiple of 16 bytes.</summary>
    private static int[] StreamStarts(Channel[] channels, int count, out int[] strides)
    {
        var used = channels.Where(c => c.Dimension > 0).ToArray();
        strides = new int[used.Max(c => c.Stream) + 1];
        var starts = new int[strides.Length];
        var at = 0;
        for (var s = 0; s < strides.Length; s++)
        {
            strides[s] = used.Where(c => c.Stream == s).Select(c => c.Offset + (c.Dimension * SizeOf(c.Format) + 3) / 4 * 4).DefaultIfEmpty().Max();
            starts[s] = at;
            at = (at + strides[s] * count + 15) / 16 * 16;
        }

        return starts;
    }

    private static int SizeOf(int format) => format switch
    {
        0 or 10 or 11 => 4,
        1 or 4 or 5 or 8 or 9 => 2,
        2 or 3 or 6 or 7 => 1,
        _ => throw new NotSupportedException($"Vertex format {format}"),
    };

    private static float ReadValue(ReadOnlySpan<byte> at, int format) => format switch
    {
        0 => BinaryPrimitives.ReadSingleLittleEndian(at),
        1 => (float)BinaryPrimitives.ReadHalfLittleEndian(at),
        2 => at[0] / 255f,
        3 => Math.Max((sbyte)at[0] / 127f, -1f),
        4 => BinaryPrimitives.ReadUInt16LittleEndian(at) / 65535f,
        5 => Math.Max(BinaryPrimitives.ReadInt16LittleEndian(at) / 32767f, -1f),
        6 => at[0],
        7 => (sbyte)at[0],
        8 => BinaryPrimitives.ReadUInt16LittleEndian(at),
        9 => BinaryPrimitives.ReadInt16LittleEndian(at),
        10 => BinaryPrimitives.ReadUInt32LittleEndian(at),
        _ => BinaryPrimitives.ReadInt32LittleEndian(at),
    };

    private static Vector2[] Vectors2(float[] v) => Enumerable.Range(0, v.Length / 2).Select(i => new Vector2(v[i * 2], v[i * 2 + 1])).ToArray();

    private static Vector3[] Vectors3(float[] v) => Enumerable.Range(0, v.Length / 3).Select(i => new Vector3(v[i * 3], v[i * 3 + 1], v[i * 3 + 2])).ToArray();

    private static Vector4[] Vectors4(float[] v) => Enumerable.Range(0, v.Length / 4).Select(i => new Vector4(v.AsSpan(i * 4, 4))).ToArray();

    private readonly record struct Channel(int Stream, int Offset, int Format, int Dimension);
}
