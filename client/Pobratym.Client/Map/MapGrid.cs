using System.IO.Compression;

namespace Pobratym.Client.Map;

/// <summary>
/// The piece of ground that a drawing covers, with north up. Points on it are in metres: east from the left edge, north from the bottom one.
/// </summary>
/// <param name="NorthX">Where north is on this map, a direction on the ground of length 1: it isn't always along Z.</param>
public readonly record struct MapFrame(float OriginX, float OriginZ, float NorthX, float NorthZ, float Cell, int Columns, int Rows)
{
    public const int MostCells = 1400;

    public float Width => Columns * Cell;
    public float Height => Rows * Cell;

    /// <summary>The smallest frame around the points, with some room at the edges.</summary>
    public static MapFrame Around(IReadOnlyCollection<(float X, float Z)> points, float northX, float northZ)
    {
        var length = MathF.Sqrt(northX * northX + northZ * northZ);
        (northX, northZ) = length < 0.01f ? (0f, 1f) : (northX / length, northZ / length);
        var turned = points.Select(point => Turn(point.X, point.Z, northX, northZ)).ToArray();
        var (west, south) = (turned.Min(point => point.East), turned.Min(point => point.North));
        var (width, height) = (turned.Max(point => point.East) - west, turned.Max(point => point.North) - south);
        var room = 15f + Math.Min(45f, Math.Max(width, height) * 0.1f);
        (width, height) = (width + room * 2f, height + room * 2f);
        var cell = Math.Max(0.5f, Math.Max(width, height) / MostCells);
        return From(west - room, south - room, northX, northZ, cell, (int)MathF.Ceiling(width / cell), (int)MathF.Ceiling(height / cell));
    }

    /// <summary>A square of the same orientation around a point.</summary>
    public MapFrame Square(float x, float z, float side, float cell)
    {
        var (east, north) = Turn(x, z, NorthX, NorthZ);
        var cells = (int)MathF.Ceiling(side / cell);
        return From(east - side / 2f, north - side / 2f, NorthX, NorthZ, cell, cells, cells);
    }

    public (float East, float North) ToMap(float x, float z) => Turn(x - OriginX, z - OriginZ, NorthX, NorthZ);

    public (float X, float Z) ToWorld(float east, float north) => (OriginX + east * NorthZ + north * NorthX, OriginZ - east * NorthX + north * NorthZ);

    /// <summary>Clockwise from the top of the map, in degrees.</summary>
    public float Heading(float directionX, float directionZ)
    {
        var (east, north) = Turn(directionX, directionZ, NorthX, NorthZ);
        return MathF.Atan2(east, north) * 180f / MathF.PI;
    }

    // East is a quarter turn clockwise from north
    private static (float East, float North) Turn(float x, float z, float northX, float northZ) => (x * northZ - z * northX, x * northX + z * northZ);

    private static MapFrame From(float east, float north, float northX, float northZ, float cell, int columns, int rows) =>
        new(east * northZ + north * northX, north * northZ - east * northX, northX, northZ, cell, columns, rows);
}

/// <summary>What was measured in each cell, row by row from the south-west corner. No number where there is nothing.</summary>
public sealed class MapGrid(MapFrame frame)
{
    private const int Mark = 0x504D4732;

    public MapFrame Frame { get; } = frame;
    /// <summary>The highest thing that is there.</summary>
    public float[] Top { get; } = Empty(frame);
    public float[] Water { get; } = Empty(frame);
    /// <summary>What the highest thing is made of, as the game tells bullets, with <see cref="Terrain"/> or <see cref="Rough"/> added.</summary>
    public byte[] Surface { get; } = new byte[frame.Columns * frame.Rows];
    /// <summary>Seen from above, in metres on the map. Their leaves stop nothing, so no measure finds them.</summary>
    public List<Tree> Trees { get; init; } = [];

    /// <summary>The natural ground of the map.</summary>
    public const byte Terrain = 64;
    /// <summary>Only a rough shape is there, as in the scenery around the map.</summary>
    public const byte Rough = 128;

    /// <param name="Foot">The height it grows from.</param>
    public readonly record struct Tree(float East, float North, float Foot, float Radius);

    private static float[] Empty(MapFrame frame)
    {
        var cells = new float[frame.Columns * frame.Rows];
        Array.Fill(cells, float.NaN);
        return cells;
    }

    public void Save(Stream stream)
    {
        using var writer = new BinaryWriter(new GZipStream(stream, CompressionLevel.Fastest));
        writer.Write(Mark);
        foreach (var number in Numbers(Frame))
        {
            writer.Write(number);
        }

        foreach (var layer in new[] { Top, Water })
        {
            // A few centimetres are enough, and take half the room
            foreach (var height in layer)
            {
                writer.Write((Half)height);
            }
        }

        writer.Write(Surface);
        writer.Write(Trees.Count);
        foreach (var tree in Trees)
        {
            writer.Write(tree.East);
            writer.Write(tree.North);
            writer.Write(tree.Foot);
            writer.Write(tree.Radius);
        }
    }

    /// <summary>Null when the file is of another map, of another size or broken.</summary>
    public static MapGrid? Load(Stream stream, MapFrame wanted)
    {
        try
        {
            using var reader = new BinaryReader(new GZipStream(stream, CompressionMode.Decompress));
            if (reader.ReadInt32() != Mark || Numbers(wanted).Any(number => MathF.Abs(reader.ReadSingle() - number) > 0.01f))
            {
                return null;
            }

            var grid = new MapGrid(wanted);
            foreach (var layer in new[] { grid.Top, grid.Water })
            {
                for (var i = 0; i < layer.Length; i++)
                {
                    layer[i] = (float)reader.ReadHalf();
                }
            }

            reader.BaseStream.ReadExactly(grid.Surface);
            for (var left = reader.ReadInt32(); left > 0; left--)
            {
                grid.Trees.Add(new Tree(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
            }

            return grid;
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            return null;
        }
    }

    private static float[] Numbers(MapFrame frame) => [frame.OriginX, frame.OriginZ, frame.NorthX, frame.NorthZ, frame.Cell, frame.Columns, frame.Rows];
}
