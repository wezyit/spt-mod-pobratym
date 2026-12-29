namespace Pobratym.Client.Map;

/// <summary>Turns the measured heights into a drawing: relief, water, paved ground, buildings. Four bytes for each cell, from the south-west corner.</summary>
public static class MapPainter
{
    private const float Tall = 2.2f;
    private const float Low = 0.5f;
    // Smaller than this, something tall is a tree or a pole
    private const float SmallestBuilding = 14f;

    private enum Kind : byte { Nothing, Soil, Paved, Water, Thing, Building, Tree }

    public static byte[] Paint(MapGrid grid)
    {
        var (columns, rows, cell) = (grid.Frame.Columns, grid.Frame.Rows, grid.Frame.Cell);
        var kinds = new Kind[columns * rows];
        var ground = Ground(grid);
        for (var i = 0; i < kinds.Length; i++)
        {
            var top = grid.Top[i];
            var above = top - ground[i];
            kinds[i] = float.IsNaN(top) ? Kind.Nothing
                : grid.Water[i] >= top - 0.05f ? Kind.Water
                : above > Tall ? Kind.Building
                : above > Low ? Kind.Thing
                // Roads are laid on the soil
                : !float.IsNaN(grid.Soil[i]) && above > 0.02f ? Kind.Paved
                : Kind.Soil;
        }

        SortOutTrees(kinds, columns, rows, (int)(SmallestBuilding / (cell * cell)));
        FillRoads(kinds, columns, rows);
        var picture = new byte[kinds.Length * 4];
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                var i = y * columns + x;
                var (red, green, blue) = Color(kinds, ground, grid, x, y);
                picture[i * 4] = (byte)Math.Clamp(red, 0f, 255f);
                picture[i * 4 + 1] = (byte)Math.Clamp(green, 0f, 255f);
                picture[i * 4 + 2] = (byte)Math.Clamp(blue, 0f, 255f);
                picture[i * 4 + 3] = 255;
            }
        }

        return picture;
    }

    /// <summary>For one floor: walls and what one can stand on. See-through where there is neither.</summary>
    /// <param name="floor">The height of the floor, no number where there is none.</param>
    public static byte[] PaintFloor(int columns, int rows, float[] floor, bool[] wall, float feet)
    {
        var picture = new byte[floor.Length * 4];
        for (var i = 0; i < floor.Length; i++)
        {
            // Lower steps are darker
            var shade = float.IsNaN(floor[i]) ? 0f : Math.Clamp(1f + (floor[i] - feet) * 0.16f, 0.5f, 1.3f);
            var (red, green, blue, alpha) = wall[i] ? (201f, 196f, 176f, 255f) : float.IsNaN(floor[i]) ? (12f, 12f, 11f, 150f) : (62f * shade, 60f * shade, 51f * shade, 255f);
            // The edges fade, so that it doesn't look like a square cut out of the map
            var (x, y) = (i % columns, i / columns);
            var edge = Math.Min(Math.Min(x, columns - 1 - x), Math.Min(y, rows - 1 - y));
            alpha *= Math.Min(1f, edge / 12f);
            picture[i * 4] = (byte)red;
            picture[i * 4 + 1] = (byte)green;
            picture[i * 4 + 2] = (byte)blue;
            picture[i * 4 + 3] = (byte)alpha;
        }

        return picture;
    }

    private static (float Red, float Green, float Blue) Color(Kind[] kinds, float[] ground, MapGrid grid, int x, int y)
    {
        var columns = grid.Frame.Columns;
        var rows = grid.Frame.Rows;
        var i = y * columns + x;
        var kind = kinds[i];
        if (kind == Kind.Nothing)
        {
            return (12f, 12f, 11f);
        }

        var building = kind == Kind.Building;
        if (building)
        {
            // A dark line around it, a light body with the shape of its roof
            var edge = x == 0 || y == 0 || x == columns - 1 || y == rows - 1
                || kinds[i - 1] != kind || kinds[i + 1] != kind || kinds[i - columns] != kind || kinds[i + columns] != kind;
            var roof = Math.Clamp(Light(grid.Top, columns, rows, grid.Frame.Cell, x, y), 0.75f, 1.2f);
            return edge ? (30f, 29f, 25f) : (188f * roof, 179f * roof, 146f * roof);
        }

        var light = Light(ground, columns, rows, grid.Frame.Cell, x, y);
        var (red, green, blue) = kind switch
        {
            Kind.Water => (58f, 82f, 94f),
            Kind.Paved => (134f, 129f, 112f),
            Kind.Thing => (128f, 119f, 92f),
            Kind.Tree => (56f, 68f, 43f),
            _ => (82f, 86f, 64f),
        };
        if (kind == Kind.Water)
        {
            return (red, green, blue);
        }

        // A line every 5 metres of height
        var here = MathF.Floor(ground[i] / 5f);
        if (kind == Kind.Soil && ((x > 0 && MathF.Floor(ground[i - 1] / 5f) != here) || (y > 0 && MathF.Floor(ground[i - columns] / 5f) != here)))
        {
            light *= 1.35f;
        }

        return (red * light, green * light, blue * light);
    }

    /// <summary>How lit a slope is, with the sun in the north-west as on every printed map.</summary>
    private static float Light(float[] heights, int columns, int rows, float cell, int x, int y)
    {
        float At(int column, int row)
        {
            var height = heights[Math.Clamp(row, 0, rows - 1) * columns + Math.Clamp(column, 0, columns - 1)];
            return float.IsNaN(height) ? heights[y * columns + x] : height;
        }

        var east = (At(x + 1, y) - At(x - 1, y)) / (2f * cell);
        var north = (At(x, y + 1) - At(x, y - 1)) / (2f * cell);
        var slope = (east - north) * 0.6f;
        return Math.Clamp(1f + slope / MathF.Sqrt(1f + east * east + north * north), 0.55f, 1.5f);
    }

    /// <summary>The height of the soil everywhere: where a map has none under its houses, what is left after taking away all that sticks out.</summary>
    private static float[] Ground(MapGrid grid)
    {
        var (columns, rows) = (grid.Frame.Columns, grid.Frame.Rows);
        var reach = Math.Max(1, (int)(22f / grid.Frame.Cell));
        var lowest = Slide(Slide(grid.Top, columns, rows, reach, true, false), columns, rows, reach, false, false);
        var opened = Slide(Slide(lowest, columns, rows, reach, true, true), columns, rows, reach, false, true);
        var ground = new float[opened.Length];
        for (var i = 0; i < ground.Length; i++)
        {
            // Soil far below the surface belongs to something else, such as the pit of a cellar
            ground[i] = grid.Soil[i] is var soil && !float.IsNaN(soil) && soil > opened[i] - 6f ? Math.Min(soil, grid.Top[i]) : opened[i];
        }

        return ground;
    }

    /// <summary>The lowest or highest value within reach, along rows or columns.</summary>
    private static float[] Slide(float[] values, int columns, int rows, int reach, bool alongRows, bool highest)
    {
        var result = new float[values.Length];
        var (lines, length, step, next) = alongRows ? (rows, columns, 1, columns) : (columns, rows, columns, 1);
        Parallel.For(0, lines, line =>
        {
            var start = line * next;
            // Positions that may still become the answer, best first
            var queue = new int[length];
            var (head, tail) = (0, 0);
            for (var i = 0; i < length + reach; i++)
            {
                if (i < length && values[start + i * step] is var value && !float.IsNaN(value))
                {
                    while (tail > head && (highest ? values[start + queue[tail - 1] * step] <= value : values[start + queue[tail - 1] * step] >= value))
                    {
                        tail--;
                    }

                    queue[tail++] = i;
                }

                var middle = i - reach;
                if (middle < 0)
                {
                    continue;
                }

                while (tail > head && queue[head] < middle - reach)
                {
                    head++;
                }

                result[start + middle * step] = tail > head ? values[start + queue[head] * step] : float.NaN;
            }
        });
        return result;
    }

    /// <summary>Soil pokes through the roads here and there: they are made whole, and stray specks go.</summary>
    private static void FillRoads(Kind[] kinds, int columns, int rows)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            var before = (Kind[])kinds.Clone();
            for (var i = columns + 1; i < kinds.Length - columns - 1; i++)
            {
                if (before[i] is not (Kind.Soil or Kind.Paved))
                {
                    continue;
                }

                var around = 0;
                for (var row = -columns; row <= columns; row += columns)
                {
                    for (var column = -1; column <= 1; column++)
                    {
                        around += (row != 0 || column != 0) && before[i + row + column] == Kind.Paved ? 1 : 0;
                    }
                }

                kinds[i] = around >= 4 ? Kind.Paved : around <= 1 ? Kind.Soil : before[i];
            }
        }
    }

    private static void SortOutTrees(Kind[] kinds, int columns, int rows, int smallest)
    {
        var seen = new bool[kinds.Length];
        var patch = new List<int>();
        for (var first = 0; first < kinds.Length; first++)
        {
            if (seen[first] || kinds[first] != Kind.Building)
            {
                continue;
            }

            patch.Clear();
            patch.Add(first);
            seen[first] = true;
            for (var at = 0; at < patch.Count; at++)
            {
                var (x, y) = (patch[at] % columns, patch[at] / columns);
                foreach (var (nextX, nextY) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    var next = nextY * columns + nextX;
                    if (nextX >= 0 && nextY >= 0 && nextX < columns && nextY < rows && !seen[next] && kinds[next] == Kind.Building)
                    {
                        seen[next] = true;
                        patch.Add(next);
                    }
                }
            }

            if (patch.Count < smallest)
            {
                patch.ForEach(cell => kinds[cell] = Kind.Tree);
            }
        }
    }
}
