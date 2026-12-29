namespace Pobratym.Client.Map;

public enum MapIcon { Player, Mate, Exit, Passage, Trader }

/// <summary>Small shapes in white with a dark edge, to be tinted. Drawn here so that nothing depends on the game's letters or pictures.</summary>
public static class MapIcons
{
    public const int Size = 48;

    /// <summary>Brightness and opacity for each point, from the bottom row.</summary>
    public static (byte Light, byte Alpha)[] Draw(MapIcon icon)
    {
        var points = new (byte, byte)[Size * Size];
        for (var i = 0; i < points.Length; i++)
        {
            var x = (i % Size + 0.5f) / Size * 2f - 1f;
            var y = (i / Size + 0.5f) / Size * 2f - 1f;
            // How far inside the shape, less than nothing when outside
            var inside = icon switch
            {
                // An arrow with a notch at its back
                MapIcon.Player => MathF.Min(0.9f - y - MathF.Abs(x) * 2.6f, y + 0.8f - (0.55f - MathF.Abs(x)) * 0.7f) * 0.38f,
                MapIcon.Mate => 0.7f - MathF.Sqrt(x * x + y * y),
                MapIcon.Exit => (0.9f - MathF.Abs(x) - MathF.Abs(y)) * 0.7f,
                MapIcon.Passage => MathF.Min(0.85f - x - MathF.Abs(y), MathF.Min(x + 0.7f, 0.85f)) * 0.7f,
                _ => 0.68f - MathF.Max(MathF.Abs(x), MathF.Abs(y)),
            };
            var alpha = Math.Clamp(inside * Size / 2f + 0.5f, 0f, 1f);
            var light = Math.Clamp((inside - 0.13f) * Size / 2f + 0.5f, 0f, 1f);
            points[i] = ((byte)(light * 255f), (byte)(alpha * 255f));
        }

        return points;
    }
}

/// <summary>Leaves out the names that would cover others: the first ones win.</summary>
public sealed class NameRoom
{
    private readonly List<(float X, float Y, float Width, float Height)> _taken = [];

    public void Clear() => _taken.Clear();

    public bool Take(float x, float y, float width, float height)
    {
        if (_taken.Any(other => x < other.X + other.Width && other.X < x + width && y < other.Y + other.Height && other.Y < y + height))
        {
            return false;
        }

        _taken.Add((x, y, width, height));
        return true;
    }
}
