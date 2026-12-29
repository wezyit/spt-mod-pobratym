namespace Pobratym.Client.Team;

/// <summary>Whether the player is on another floor, or on the stairs to it. No game object here, so it can be tested.</summary>
public static class Levels
{
    /// <summary>Metres of height from which it may be another floor; for whoever is already on the way there, until nearly level.</summary>
    public static bool MayBeApart(float height, bool already) => Math.Abs(height) > (already ? 0.8f : 1.5f);

    /// <summary>
    /// Straight through a floor the player is a few metres away, which is not being close. A slope is gentler than stairs, and
    /// the way along it is as long as it looks.
    /// </summary>
    /// <param name="way">Metres on foot; infinite when no way is known.</param>
    public static bool IsApart(float height, float flat, float way, bool already)
    {
        if (!MayBeApart(height, already))
        {
            return false;
        }

        var straight = MathF.Sqrt(height * height + flat * flat);
        return already || Math.Abs(height) > flat * 0.45f || way > straight * 1.3f + 2f;
    }
}
