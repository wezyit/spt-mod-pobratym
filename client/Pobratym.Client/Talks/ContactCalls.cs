namespace Pobratym.Client.Talks;

/// <summary>
/// When a teammate may shout that they see an enemy: only for a real one, and not again and again for the same.
/// The game shouts at every new sight, also for someone who is no longer an enemy.
/// </summary>
public sealed class ContactCalls
{
    /// <summary>Seconds before the same enemy is worth another shout, and before any shout after the last one.</summary>
    public const float SameEnemy = 30f, AnyEnemy = 8f;

    private readonly Dictionary<string, float> _called = [];
    private float _next;

    public static bool IsContact(string trigger) => trigger is "OnFirstContact" or "OnRepeatedContact" or "InTheFront";

    /// <summary>The enemy is null when they are looking at nobody, or at a friend.</summary>
    public bool Allows(string? enemy, float now)
    {
        if (enemy == null || now < _next || (_called.TryGetValue(enemy, out var last) && now < last + SameEnemy))
        {
            return false;
        }

        _called[enemy] = now;
        _next = now + AnyEnemy;
        return true;
    }
}
