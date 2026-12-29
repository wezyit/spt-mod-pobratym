namespace Pobratym.Client.Map;

/// <summary>
/// Turns the measures into a drawing that reads at a glance: grey roads, pale pavements, green and brown ground, blue water, brick-red
/// buildings with their shadow. Four bytes for each cell, from the south-west corner.
/// </summary>
public static class MapPainter
{
    private const float Tall = 2.5f;
    private const float Low = 0.6f;
    // Square metres. Smaller than this, something tall is a pole or a trunk
    private const float SmallestBuilding = 14f;
    // Square metres. A street or a square, not a terrace
    private const float LargeGround = 3000f;
    // Lorries, buses and containers are smaller than this, and of metal
    private const float LargestVehicle = 70f;
    // Metres of ground that a shadow covers at most: that of a skyscraper would hide its street
    private const float LongestShadow = 7f;

    private enum Kind : byte { Outside, Road, Pavement, Grass, Forest, Soil, Gravel, Snow, Water, Thing, Building }

    /// <summary>What the colours mean, for whoever reads the map.</summary>
    public static (string Name, (float Red, float Green, float Blue) Color)[] Legend { get; } =
    [
        ("Edifici", Tint(Kind.Building)), ("Strade", Tint(Kind.Road)), ("Alberi", Leaves), ("Marciapiedi, piazze", Tint(Kind.Pavement)),
        ("Acqua", Tint(Kind.Water)), ("Terra", Tint(Kind.Soil)), ("Erba", Tint(Kind.Grass)), ("Oggetti, muretti", Tint(Kind.Thing)),
    ];

    private static (float Red, float Green, float Blue) Leaves => (58f, 104f, 48f);

    private static (float Red, float Green, float Blue) Tint(Kind kind) => kind switch
    {
        Kind.Building => (186f, 110f, 86f),
        Kind.Thing => (74f, 66f, 62f),
        Kind.Road => (104f, 108f, 116f),
        Kind.Pavement => (203f, 197f, 182f),
        Kind.Grass => (122f, 156f, 82f),
        Kind.Forest => (112f, 132f, 78f),
        Kind.Soil => (170f, 143f, 98f),
        Kind.Gravel => (188f, 170f, 132f),
        Kind.Snow => (226f, 232f, 238f),
        Kind.Water => (58f, 128f, 184f),
        _ => (20f, 20f, 19f),
    };

    private static (float Red, float Green, float Blue) Shade((float Red, float Green, float Blue) color, float light) => (color.Red * light, color.Green * light, color.Blue * light);

    public static byte[] Paint(MapGrid grid)
    {
        var (columns, rows, cell) = (grid.Frame.Columns, grid.Frame.Rows, grid.Frame.Cell);
        var (ground, isGround) = Ground(grid);
        var kinds = new Kind[columns * rows];
        for (var i = 0; i < kinds.Length; i++)
        {
            var above = grid.Top[i] - ground[i];
            var rough = (grid.Surface[i] & MapGrid.Rough) != 0;
            kinds[i] = float.IsNaN(above) || (rough && above < Low) ? Kind.Outside
                : grid.Water[i] >= grid.Top[i] - 0.05f || IsWater(grid.Surface[i]) ? Kind.Water
                : isGround[i] || above < Low ? Made(grid.Surface[i])
                : above > Tall ? Kind.Building
                : Kind.Thing;
        }

        SortOutBuildings(kinds, grid, ground);
        Smooth(kinds, columns, rows);
        var picture = new byte[kinds.Length * 4];
        Parallel.For(0, rows, y =>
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
        });
        PlantTrees(picture, kinds, grid);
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

    private static bool IsWater(byte surface) => (surface & 63) is 25 or 26 or 33;

    /// <summary>The numbers are those of the game's MaterialType.</summary>
    private static bool IsOpenGround(byte surface) => (surface & MapGrid.Rough) == 0
        && ((surface & MapGrid.Terrain) != 0 || (surface & 63) is 1 or 13 or 14 or 15 or 18 or 19 or 22 or 23 or 25 or 26 or 33 or 38);

    private static Kind Made(byte surface) => (surface & 63) switch
    {
        1 => Kind.Road,
        13 or 14 => Kind.Grass,
        23 => Kind.Forest,
        18 or 22 => Kind.Soil,
        15 or 19 => Kind.Gravel,
        38 => Kind.Snow,
        _ => (surface & MapGrid.Terrain) != 0 ? Kind.Grass : Kind.Pavement,
    };

    private static (float Red, float Green, float Blue) Color(Kind[] kinds, float[] ground, MapGrid grid, int x, int y)
    {
        var (columns, rows, cell) = (grid.Frame.Columns, grid.Frame.Rows, grid.Frame.Cell);
        var i = y * columns + x;
        var kind = kinds[i];
        if (kind == Kind.Outside)
        {
            // Thin stripes, so that it reads as a place where one can't go
            return (x + y) % 12 < 2 ? (31f, 31f, 29f) : (20f, 20f, 19f);
        }

        if (kind is Kind.Building or Kind.Thing)
        {
            var edge = x == 0 || y == 0 || x == columns - 1 || y == rows - 1
                || kinds[i - 1] != kind || kinds[i + 1] != kind || kinds[i - columns] != kind || kinds[i + columns] != kind;
            var roof = Math.Clamp(Light(grid.Top, columns, rows, cell, x, y), 0.72f, 1.22f);
            return kind == Kind.Thing ? Shade(Tint(kind), roof)
                : edge ? (74f, 30f, 20f)
                : Shade(Tint(kind), roof);
        }

        var (red, green, blue) = Tint(kind);
        // A line every 5 metres of height, on natural ground only
        var light = kind == Kind.Water ? 1f : Math.Clamp(Light(ground, columns, rows, cell, x, y), 0.7f, 1.2f);
        var here = MathF.Floor(ground[i] / 5f);
        if ((grid.Surface[i] & MapGrid.Terrain) != 0 && kind != Kind.Water
            && ((x > 0 && MathF.Floor(ground[i - 1] / 5f) != here) || (y > 0 && MathF.Floor(ground[i - columns] / 5f) != here)))
        {
            light *= 0.84f;
        }

        light *= IsShaded(kinds, grid, x, y) ? 0.66f : 1f;
        return (red * light, green * light, blue * light);
    }

    /// <summary>In the shadow of a building, with the sun in the north-west as on every printed map.</summary>
    private static bool IsShaded(Kind[] kinds, MapGrid grid, int x, int y)
    {
        var (columns, rows, cell) = (grid.Frame.Columns, grid.Frame.Rows, grid.Frame.Cell);
        var own = grid.Top[y * columns + x];
        for (var step = 1; step * cell * 1.41f < LongestShadow && x - step >= 0 && y + step < rows; step++)
        {
            var other = (y + step) * columns + x - step;
            if (kinds[other] is Kind.Building or Kind.Thing && grid.Top[other] - own > step * cell * 1.41f)
            {
                return true;
            }
        }

        return false;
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

    /// <summary>
    /// The height of the ground everywhere, also under what stands on it, and which cells are ground. One can walk from a cell of ground
    /// to the next, so it is spread from what is surely ground, such as asphalt or soil, as long as there is no step.
    /// </summary>
    private static (float[] Height, bool[] IsGround) Ground(MapGrid grid)
    {
        var (columns, rows, top) = (grid.Frame.Columns, grid.Frame.Rows, grid.Top);
        var step = Math.Max(0.4f, grid.Frame.Cell * 0.9f);
        var isGround = new bool[top.Length];
        var height = new float[top.Length];
        Array.Fill(height, float.NaN);
        var seen = new bool[top.Length];
        var small = new List<int[]>();
        var patch = new List<int>();
        for (var first = 0; first < top.Length; first++)
        {
            if (seen[first] || float.IsNaN(top[first]) || !IsOpenGround(grid.Surface[first]))
            {
                continue;
            }

            Spread(patch, seen, first, columns, rows, (from, to) => MathF.Abs(top[from] - top[to]) <= step && ((grid.Surface[from] ^ grid.Surface[to]) & MapGrid.Rough) == 0);
            // A garden on a roof: most of its edge drops down
            var (edge, drops, natural) = (0, 0, 0);
            foreach (var at in patch)
            {
                natural += (grid.Surface[at] & MapGrid.Terrain) != 0 ? 1 : 0;
                foreach (var next in Around(at, columns, rows))
                {
                    if (!float.IsNaN(top[next]) && MathF.Abs(top[at] - top[next]) > step)
                    {
                        edge++;
                        drops += top[at] - top[next] > 1.5f ? 1 : 0;
                    }
                }
            }

            if (natural * 3 > patch.Count)
            {
                Take(patch);
            }
            else if (drops * 2 <= edge)
            {
                if (patch.Count * grid.Frame.Cell * grid.Frame.Cell > LargeGround)
                {
                    Take(patch);
                }
                else
                {
                    small.Add(patch.ToArray());
                }
            }
        }

        // A terrace has walls around it, not drops: small pieces must also be near the height of the large ones
        FillIn(height, columns, rows);
        foreach (var piece in small.Where(piece => float.IsNaN(height[piece[0]]) || piece.Average(at => top[at] - height[at]) < 3f))
        {
            Take(piece);
        }

        if (!isGround.Contains(true))
        {
            // A map that doesn't say what it is made of
            var lowest = top.Where(value => !float.IsNaN(value)).DefaultIfEmpty(0f).Order().ToArray();
            Array.Fill(height, lowest[lowest.Length / 4]);
            return (height, isGround);
        }

        for (var i = 0; i < height.Length; i++)
        {
            height[i] = isGround[i] ? height[i] : float.NaN;
        }

        FillIn(height, columns, rows);
        return (height, isGround);

        void Take(IEnumerable<int> cells)
        {
            foreach (var at in cells)
            {
                isGround[at] = true;
                height[at] = top[at];
            }
        }
    }

    /// <summary>Where there is no number, that of the nearest cell that has one.</summary>
    private static void FillIn(float[] height, int columns, int rows)
    {
        var queue = new Queue<int>(Enumerable.Range(0, height.Length).Where(i => !float.IsNaN(height[i])));
        while (queue.TryDequeue(out var at))
        {
            foreach (var next in Around(at, columns, rows))
            {
                if (float.IsNaN(height[next]))
                {
                    height[next] = height[at];
                    queue.Enqueue(next);
                }
            }
        }
    }

    private static IEnumerable<int> Around(int at, int columns, int rows)
    {
        var (x, y) = (at % columns, at / columns);
        if (x > 0)
        {
            yield return at - 1;
        }

        if (x < columns - 1)
        {
            yield return at + 1;
        }

        if (y > 0)
        {
            yield return at - columns;
        }

        if (y < rows - 1)
        {
            yield return at + columns;
        }
    }

    private static void Spread(List<int> patch, bool[] seen, int first, int columns, int rows, Func<int, int, bool> goesOn)
    {
        patch.Clear();
        patch.Add(first);
        seen[first] = true;
        for (var done = 0; done < patch.Count; done++)
        {
            foreach (var next in Around(patch[done], columns, rows))
            {
                if (!seen[next] && goesOn(patch[done], next))
                {
                    seen[next] = true;
                    patch.Add(next);
                }
            }
        }
    }

    private static void SortOutBuildings(Kind[] kinds, MapGrid grid, float[] ground)
    {
        var (columns, rows, cell) = (grid.Frame.Columns, grid.Frame.Rows, grid.Frame.Cell);
        var seen = new bool[kinds.Length];
        var patch = new List<int>();
        for (var first = 0; first < kinds.Length; first++)
        {
            if (seen[first] || kinds[first] != Kind.Building)
            {
                continue;
            }

            Spread(patch, seen, first, columns, rows, (_, to) => kinds[to] == Kind.Building);
            var area = patch.Count * cell * cell;
            var metal = patch.Count(at => (grid.Surface[at] & 63) is 7 or 10 or 11 or 16 or 17 or 20 or 29 or 30 or 37);
            var isVehicle = area < LargestVehicle && metal * 2 > patch.Count && patch.Average(at => grid.Top[at] - ground[at]) < 5f;
            if (area < SmallestBuilding || isVehicle)
            {
                patch.ForEach(at => kinds[at] = Kind.Thing);
            }
        }
    }

    /// <summary>Stray cells of ground take the kind that most of those around them have.</summary>
    private static void Smooth(Kind[] kinds, int columns, int rows)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            var before = (Kind[])kinds.Clone();
            Parallel.For(1, rows - 1, y =>
            {
                Span<int> votes = stackalloc int[(int)Kind.Building + 1];
                for (var i = y * columns + 1; i < (y + 1) * columns - 1; i++)
                {
                    votes.Clear();
                    for (var row = -columns; row <= columns; row += columns)
                    {
                        for (var column = -1; column <= 1; column++)
                        {
                            votes[(int)before[i + row + column]]++;
                        }
                    }

                    if (votes[(int)before[i]] > 3)
                    {
                        continue;
                    }

                    var most = 0;
                    for (var kind = 1; kind < votes.Length; kind++)
                    {
                        most = votes[kind] > votes[most] ? kind : most;
                    }

                    kinds[i] = votes[most] >= 5 ? (Kind)most : before[i];
                }
            });
        }
    }

    private static void PlantTrees(byte[] picture, Kind[] kinds, MapGrid grid)
    {
        var (columns, rows, cell) = (grid.Frame.Columns, grid.Frame.Rows, grid.Frame.Cell);
        var leaves = Leaves;
        foreach (var tree in grid.Trees)
        {
            var (middleX, middleY) = (tree.East / cell - 0.5f, tree.North / cell - 0.5f);
            var radius = Math.Clamp(tree.Radius, 0.8f, 6f) / cell;
            var (column, row) = ((int)MathF.Round(middleX), (int)MathF.Round(middleY));
            // Not those that stand in a building
            if (column < 0 || row < 0 || column >= columns || row >= rows || grid.Top[row * columns + column] > tree.Foot + 6f)
            {
                continue;
            }

            for (var y = Math.Max(0, (int)(middleY - radius - 1f)); y <= Math.Min(rows - 1, middleY + radius + 1f); y++)
            {
                for (var x = Math.Max(0, (int)(middleX - radius - 1f)); x <= Math.Min(columns - 1, middleX + radius + 1f); x++)
                {
                    var i = y * columns + x;
                    var (right, up) = (x - middleX, y - middleY);
                    var distance = MathF.Sqrt(right * right + up * up);
                    var cover = Math.Clamp(radius - distance + 0.5f, 0f, 1f) * 0.9f;
                    if (cover <= 0f || kinds[i] == Kind.Building)
                    {
                        continue;
                    }

                    // Lit on the side of the sun, dark at the edge so that each one is seen in a wood
                    var light = (1f + (up - right) / (radius + 1f) * 0.22f) * (distance > radius - 1f ? 0.72f : 1f);
                    picture[i * 4] = (byte)(picture[i * 4] * (1f - cover) + leaves.Red * light * cover);
                    picture[i * 4 + 1] = (byte)(picture[i * 4 + 1] * (1f - cover) + leaves.Green * light * cover);
                    picture[i * 4 + 2] = (byte)(picture[i * 4 + 2] * (1f - cover) + leaves.Blue * light * cover);
                }
            }
        }
    }
}
