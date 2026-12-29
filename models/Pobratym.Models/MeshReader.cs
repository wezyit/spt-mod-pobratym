using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AssetsTools.NET;

namespace Pobratym.Models;

/// <summary>Unpacks a Unity mesh and appends its numbers to the model's data.</summary>
internal sealed class MeshReader(MemoryStream data)
{
    // Unity's order of the vertex channels
    private const int Position = 0, Normal = 1, Tangent = 2, Uv = 4, Weights = 12, Joints = 13;

    /// <summary>Null for an empty mesh, or one packed in the way that only Unity's importer writes.</summary>
    public Shape? Read(AssetTypeValueField mesh, Func<AssetTypeValueField, byte[]> stream)
    {
        var vertices = mesh["m_VertexData"];
        var count = vertices["m_VertexCount"].AsInt;
        if (count == 0 || mesh["m_MeshCompression"].AsInt != 0)
        {
            return null;
        }

        var bytes = vertices["m_DataSize"].AsByteArray;
        if (bytes.Length == 0)
        {
            bytes = stream(mesh["m_StreamData"]);
        }

        // The high half of the dimension only says how many numbers there were before padding
        var channels = vertices["m_Channels.Array"].Children
            .Select(c => (Stream: c["stream"].AsInt, Offset: c["offset"].AsInt, Format: c["format"].AsInt, Size: c["dimension"].AsInt & 0xF)).ToArray();
        var strides = new int[channels.Where(c => c.Size > 0).Max(c => c.Stream) + 1];
        foreach (var c in channels.Where(c => c.Size > 0))
        {
            strides[c.Stream] = Math.Max(strides[c.Stream], (c.Offset + c.Size * Width(c.Format) + 3) & ~3);
        }

        var starts = new int[strides.Length];
        for (var s = 1; s < starts.Length; s++)
        {
            starts[s] = (starts[s - 1] + strides[s - 1] * count + 15) & ~15;
        }

        float[]? Channel(int index, int size)
        {
            if (index >= channels.Length || channels[index].Size == 0)
            {
                return null;
            }

            var channel = channels[index];
            var width = Width(channel.Format);
            var values = new float[count * size];
            for (var v = 0; v < count; v++)
            {
                var at = starts[channel.Stream] + v * strides[channel.Stream] + channel.Offset;
                for (var d = 0; d < Math.Min(size, channel.Size); d++)
                {
                    values[v * size + d] = Value(bytes.AsSpan(at + d * width), channel.Format);
                }
            }

            return values;
        }

        var position = Channel(Position, 3)!;
        var normal = Channel(Normal, 3);
        var tangent = Channel(Tangent, 4);
        Mirror(position, 3);
        Mirror(normal, 3);
        Mirror(tangent, 4);
        // Mirroring the space also swaps the side of the third axis
        for (var i = 3; i < tangent?.Length; i += 4)
        {
            tangent[i] = -tangent[i];
        }

        var weights = Channel(Weights, 4);
        var joints = Channel(Joints, 4);
        if (joints is not null && weights is null)
        {
            weights = new float[count * 4];
            for (var i = 0; i < weights.Length; i += 4)
            {
                weights[i] = 1;
            }
        }

        var poses = mesh["m_BindPose.Array"].Children.Select(Pose).ToArray();
        var wide = mesh["m_IndexFormat"].AsInt == 1;
        var indices = new List<int>();
        var groups = mesh["m_SubMeshes.Array"].Children.Select(part =>
        {
            var start = indices.Count;
            // 0: triangles, which is all that items use
            if (part["topology"].AsInt == 0)
            {
                AddTriangles(indices, part, mesh["m_IndexBuffer.Array"].AsByteArray, wide);
            }

            return new Slice(start, indices.Count - start);
        }).ToArray();
        var large = count > ushort.MaxValue;
        return new Shape(mesh["m_Name"].AsString, count, Write(position)!.Value, Write(normal), Write(tangent), Write(Channel(Uv, 2)), Write(weights),
            joints is null ? null : Append(MemoryMarshal.AsBytes(Array.ConvertAll(joints, j => (ushort)j).AsSpan())),
            large ? Append(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(indices))) : Append(MemoryMarshal.AsBytes(indices.Select(i => (ushort)i).ToArray().AsSpan())),
            large, indices.Count, groups, poses.Length == 0 ? null : poses);
    }

    private static void AddTriangles(List<int> indices, AssetTypeValueField part, byte[] bytes, bool wide)
    {
        var first = part["firstByte"].AsInt;
        var shift = part["baseVertex"].AsInt;
        int At(int i) => shift + (wide
            ? BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(first + i * 4))
            : BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(first + i * 2)));
        for (var i = 0; i + 2 < part["indexCount"].AsInt; i += 3)
        {
            // In a mirrored space the other side is the front
            indices.Add(At(i));
            indices.Add(At(i + 2));
            indices.Add(At(i + 1));
        }
    }

    /// <summary>By columns, as three.js stores matrices, and mirrored on X.</summary>
    private static float[] Pose(AssetTypeValueField m)
    {
        var result = new float[16];
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                var value = m[$"e{row}{column}"].AsFloat;
                result[column * 4 + row] = row == 0 != (column == 0) ? -value : value;
            }
        }

        return result;
    }

    private static void Mirror(float[]? values, int size)
    {
        for (var i = 0; i < values?.Length; i += size)
        {
            values[i] = -values[i];
        }
    }

    private int? Write(float[]? values) => values is null ? null : Append(MemoryMarshal.AsBytes(values.AsSpan()));

    private int Append(ReadOnlySpan<byte> bytes)
    {
        var at = (int)data.Length;
        data.Write(bytes);
        while (data.Length % 4 != 0)
        {
            data.WriteByte(0);
        }

        return at;
    }

    // Unity's vertex formats: 0 float, 1 half, 2-3 bytes from 0 or -1 to 1, 4-5 the same on 16 bits, then whole numbers
    private static int Width(int format) => format switch { 0 or 10 or 11 => 4, 1 or 4 or 5 or 8 or 9 => 2, _ => 1 };

    private static float Value(ReadOnlySpan<byte> at, int format) => format switch
    {
        0 => BinaryPrimitives.ReadSingleLittleEndian(at),
        1 => (float)BinaryPrimitives.ReadHalfLittleEndian(at),
        2 => at[0] / 255f,
        3 => Math.Max((sbyte)at[0] / 127f, -1),
        4 => BinaryPrimitives.ReadUInt16LittleEndian(at) / 65535f,
        5 => Math.Max(BinaryPrimitives.ReadInt16LittleEndian(at) / 32767f, -1),
        6 => at[0],
        7 => (sbyte)at[0],
        8 => BinaryPrimitives.ReadUInt16LittleEndian(at),
        9 => BinaryPrimitives.ReadInt16LittleEndian(at),
        10 => BinaryPrimitives.ReadUInt32LittleEndian(at),
        11 => BinaryPrimitives.ReadInt32LittleEndian(at),
        _ => throw new InvalidDataException($"Formato dei vertici sconosciuto: {format}"),
    };
}
