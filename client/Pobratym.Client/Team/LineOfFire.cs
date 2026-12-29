using System.Numerics;

namespace Pobratym.Client.Team;

/// <summary>Whether a shot could hit a friend. No game object here, so it can be tested.</summary>
public static class LineOfFire
{
    /// <summary>Metres from the line of the shot: a body, and a little for the spread of the weapon.</summary>
    private const float Width = 0.45f;

    private static readonly float[] Heights = [0.3f, 0.7f, 1.1f, 1.5f];

    /// <summary>The friend's position is that of their feet. Beyond the target a friend is out of the way.</summary>
    public static bool Crosses(Vector3 muzzle, Vector3 direction, float targetDistance, Vector3 friend)
    {
        if (direction.LengthSquared() < 0.0001f)
        {
            return false;
        }

        direction = Vector3.Normalize(direction);
        foreach (var height in Heights)
        {
            var offset = friend + new Vector3(0f, height, 0f) - muzzle;
            var along = Vector3.Dot(offset, direction);
            if (along > 0f && along < targetDistance && (offset - direction * along).Length() < Width)
            {
                return true;
            }
        }

        return false;
    }
}
