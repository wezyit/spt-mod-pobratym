namespace Pobratym.Client.Team;

/// <summary>Whether the player is looking at someone. No game object here, so it can be tested.</summary>
public static class Sight
{
    /// <param name="angle">Degrees between where the player looks and that person.</param>
    /// <param name="distance">Metres to them. Up close a person fills more of the view, so the angle is wider.</param>
    public static bool LooksAt(float angle, float distance, float farthest) =>
        distance <= farthest && angle < 10f + 15f * Math.Clamp(1f - distance / 15f, 0f, 1f);
}
