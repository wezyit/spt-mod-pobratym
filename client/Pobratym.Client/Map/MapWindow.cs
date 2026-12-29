namespace Pobratym.Client.Map;

/// <summary>Which part of the map is seen through a window on the screen, and where each point falls. Screen measures start from the top left corner.</summary>
public sealed class MapWindow
{
    public const float Closest = 14f;

    /// <summary>In metres on the map.</summary>
    public (float East, float North) Middle { get; private set; }
    /// <summary>Screen units for each metre.</summary>
    public float Scale { get; private set; } = 1f;
    public float Width { get; private set; }
    public float Height { get; private set; }

    public void Fit(float width, float height, float mapWidth, float mapHeight)
    {
        (Width, Height) = (width, height);
        Scale = Math.Min(width / mapWidth, height / mapHeight);
        Middle = (mapWidth / 2f, mapHeight / 2f);
    }

    public void Resize(float width, float height, float metresAcross) => (Width, Height, Scale) = (width, height, width / metresAcross);

    public void LookAt(float east, float north) => Middle = (east, north);

    public (float X, float Y) ToScreen(float east, float north) => (Width / 2f + (east - Middle.East) * Scale, Height / 2f - (north - Middle.North) * Scale);

    public (float East, float North) ToMap(float x, float y) => (Middle.East + (x - Width / 2f) / Scale, Middle.North - (y - Height / 2f) / Scale);

    public void Drag(float x, float y) => Middle = (Middle.East - x / Scale, Middle.North + y / Scale);

    /// <summary>What is under the pointer stays under it.</summary>
    public void Zoom(float steps, float x, float y, float mapWidth, float mapHeight)
    {
        var (east, north) = ToMap(x, y);
        var farthest = Math.Min(Width / mapWidth, Height / mapHeight) * 0.8f;
        Scale = Math.Clamp(Scale * MathF.Pow(1.25f, steps), Math.Min(farthest, Closest), Closest);
        var (movedEast, movedNorth) = ToMap(x, y);
        Middle = (Middle.East + east - movedEast, Middle.North + north - movedNorth);
    }

    public bool Holds(float x, float y, float room = 0f) => x >= -room && y >= -room && x <= Width + room && y <= Height + room;
}
