namespace Pobratym.Client.Overlay;

/// <summary>
/// The mod's emblem, drawn from the same shapes as pobratym-emblem.svg: that way it is sharp at any size and there is no picture
/// to ship or to read. No game object here, so it can be tested.
/// </summary>
public static class Emblem
{
    /// <summary>Measures of the drawing: height for each unit of width.</summary>
    public const float Ratio = 136f / 120f;

    private const int Fine = 4;
    private const int Shield = 0x34332B;
    private const int Edge = 0x080807;
    private const int Khaki = 0xB8A374;
    private const int Bone = 0xC9C4B0;

    private static readonly float[] Outline = [60, 4, 112, 18, 112, 74, 60, 132, 8, 74, 8, 18];

    private static readonly (float[] Points, int Color)[] Middle =
    [
        ([38, 10, 50, 6, 62, 10, 58, 30, 50, 34, 42, 30], Bone),
        ([50, 40, 52.5f, 44, 52.5f, 74, 50, 78, 47.5f, 74, 47.5f, 44], Bone),
        ([44.5f, 84, 47.5f, 84, 47.5f, 98, 44.5f, 98], Khaki),
        ([48.5f, 82, 51.5f, 82, 51.5f, 104, 48.5f, 104], Khaki),
        ([52.5f, 84, 55.5f, 84, 55.5f, 98, 52.5f, 98], Khaki),
    ];

    /// <summary>Half of the face: the other half is its mirror.</summary>
    private static readonly (float[] Points, int Color)[] Side =
    [
        ([34, 12, 20, 20, 14, 40, 24, 44, 38, 34], Bone),
        ([12, 44, 22, 48, 24, 70, 16, 64], Bone),
        ([26, 44, 40, 37, 46, 40, 46, 52], Bone),
        ([28, 62, 45, 66, 45, 78, 38, 82, 28, 72], Bone),
        ([29, 77, 41, 85, 41, 101, 33, 95], Bone),
        ([26, 48, 45, 56, 45, 62, 30, 58], Khaki),
    ];

    /// <summary>Red, green, blue and opacity of every point, from the top row down.</summary>
    public static byte[] Draw(int width, int height)
    {
        var (wide, high) = (width * Fine, height * Fine);
        // -1 where there is nothing
        var fine = new int[wide * high];
        Array.Fill(fine, -1);
        Fill(Outline, Shield);
        Stroke(Outline, 3f, Edge);
        Stroke(Moved(Outline, 4.8f, 5.4f), 1.5f * 0.92f, Khaki);
        foreach (var (points, color) in Middle)
        {
            Fill(Moved(points, 14f, 13f), color);
        }

        foreach (var (points, color) in Side)
        {
            Fill(Moved(points, 14f, 13f), color);
            Fill(Moved([.. points.Select((value, i) => i % 2 == 0 ? 100f - value : value)], 14f, 13f), color);
        }

        var result = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                int red = 0, green = 0, blue = 0, count = 0;
                for (var i = 0; i < Fine * Fine; i++)
                {
                    var color = fine[(y * Fine + i / Fine) * wide + x * Fine + i % Fine];
                    if (color >= 0)
                    {
                        (red, green, blue, count) = (red + (color >> 16), green + (color >> 8 & 255), blue + (color & 255), count + 1);
                    }
                }

                var at = (y * width + x) * 4;
                if (count > 0)
                {
                    (result[at], result[at + 1], result[at + 2]) = ((byte)(red / count), (byte)(green / count), (byte)(blue / count));
                    result[at + 3] = (byte)(count * 255 / (Fine * Fine));
                }
            }
        }

        return result;

        void Fill(float[] shape, int color) => Paint(shape, 0f, color, (x, y) => IsInside(shape, x, y));

        void Stroke(float[] shape, float thick, int color) => Paint(shape, thick, color, (x, y) => Distance(shape, x, y) <= thick / 2f);

        void Paint(float[] shape, float margin, int color, Func<float, float, bool> covers)
        {
            var (scaleX, scaleY) = (120f / wide, 136f / high);
            var xs = shape.Where((_, i) => i % 2 == 0).ToArray();
            var ys = shape.Where((_, i) => i % 2 == 1).ToArray();
            for (var y = Math.Max(0, (int)((ys.Min() - margin) / scaleY)); y < Math.Min(high, (ys.Max() + margin) / scaleY); y++)
            {
                for (var x = Math.Max(0, (int)((xs.Min() - margin) / scaleX)); x < Math.Min(wide, (xs.Max() + margin) / scaleX); x++)
                {
                    if (covers((x + 0.5f) * scaleX, (y + 0.5f) * scaleY))
                    {
                        fine[y * wide + x] = color;
                    }
                }
            }
        }
    }

    private static float[] Moved(float[] shape, float x, float y) => [.. shape.Select((value, i) => value * 0.92f + (i % 2 == 0 ? x : y))];

    private static bool IsInside(float[] shape, float x, float y)
    {
        var inside = false;
        for (int i = 0, j = shape.Length - 2; i < shape.Length; j = i, i += 2)
        {
            if (shape[i + 1] > y != shape[j + 1] > y && x < (shape[j] - shape[i]) * (y - shape[i + 1]) / (shape[j + 1] - shape[i + 1]) + shape[i])
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static float Distance(float[] shape, float x, float y)
    {
        var best = float.MaxValue;
        for (int i = 0, j = shape.Length - 2; i < shape.Length; j = i, i += 2)
        {
            var (dx, dy) = (shape[i] - shape[j], shape[i + 1] - shape[j + 1]);
            var along = Math.Clamp(((x - shape[j]) * dx + (y - shape[j + 1]) * dy) / (dx * dx + dy * dy), 0f, 1f);
            best = Math.Min(best, MathF.Sqrt(MathF.Pow(x - shape[j] - along * dx, 2) + MathF.Pow(y - shape[j + 1] - along * dy, 2)));
        }

        return best;
    }
}
