namespace Pobratym.Client.Talks;

public enum DemandStep
{
    Wait,
    /// <summary>The weapon is down: they have seen it.</summary>
    Met,
    /// <summary>The time is almost over, or the player is aiming at them: they say so once more before shooting.</summary>
    LastWarning,
    /// <summary>They have waited long enough.</summary>
    Expired,
}

/// <summary>"Lower your weapon first": how long they wait for it, and what counts.</summary>
public sealed class Demand(float now)
{
    public const float FirstWait = 14f, LastWait = 8f;
    /// <summary>Lowered for less than this is a gun on its way somewhere else.</summary>
    public const float Steady = 1.2f;
    private const float Grace = 4f;

    private float _start = now;
    private float _end = now + FirstWait;
    private float _last = now;
    private float _downSince = -1f;

    public bool Warned { get; private set; }

    public float Left => Math.Max(0f, _end - _last);

    /// <param name="down">The weapon is not a threat now.</param>
    /// <param name="aiming">The player is aiming right at one of them.</param>
    /// <param name="speaking">The player is speaking or waiting for an answer: the clock stops.</param>
    public DemandStep Tick(float now, bool down, bool aiming, bool speaking)
    {
        if (speaking)
        {
            _start += now - _last;
            _end += now - _last;
        }

        _last = now;
        if (down)
        {
            _downSince = _downSince < 0f ? now : _downSince;
            return now - _downSince >= Steady ? DemandStep.Met : DemandStep.Wait;
        }

        _downSince = -1f;
        if (!Warned && (now >= _end || (aiming && now - _start > Grace)))
        {
            Warned = true;
            _end = now + LastWait;
            return DemandStep.LastWarning;
        }

        return now >= _end ? DemandStep.Expired : DemandStep.Wait;
    }
}
