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

/// <summary>"Lower your weapon first", or "leave that here": how long they wait for it, and what counts.</summary>
/// <param name="notice">Seconds before a weapon that is down counts: whoever hasn't even noticed them yet has agreed to nothing.</param>
/// <param name="wait">Seconds before the last warning.</param>
public sealed class Demand(float now, float notice = 0f, float wait = Demand.FirstWait)
{
    public const float FirstWait = 14f, LastWait = 8f;
    /// <summary>Taking off a backpack, or finding a weapon in the inventory, takes longer than lowering one.</summary>
    public const float ToLeaveSomething = 30f;
    /// <summary>Lowered for less than this is a gun on its way somewhere else.</summary>
    public const float Steady = 1.2f;
    private const float Grace = 4f;
    /// <summary>After the last warning, aiming at them this long is an answer.</summary>
    public const float Threat = 3f;

    private float _start = now;
    private float _end = now + wait;
    private float _last = now;
    private float _downSince = -1f;
    private float _aimingSince = -1f;

    public bool Warned { get; private set; }

    public float Left => Math.Max(0f, _end - _last);

    /// <param name="down">What they asked for is done now.</param>
    /// <param name="aiming">The player is aiming right at one of them.</param>
    /// <param name="speaking">The player is speaking or waiting for an answer: the clock stops.</param>
    public DemandStep Tick(float now, bool down, bool aiming, bool speaking)
    {
        if (speaking)
        {
            _start += now - _last;
            _end += now - _last;
            _aimingSince = -1f;
        }

        _last = now;
        if (down && now - _start >= notice)
        {
            _downSince = _downSince < 0f ? now : _downSince;
            return now - _downSince >= Steady ? DemandStep.Met : DemandStep.Wait;
        }

        _downSince = -1f;
        if (!Warned && (now >= _end || (aiming && now - _start > Grace)))
        {
            Warned = true;
            _end = now + LastWait;
            _aimingSince = -1f;
            return DemandStep.LastWarning;
        }

        _aimingSince = !aiming || speaking ? -1f : _aimingSince < 0f ? now : _aimingSince;
        var threatens = Warned && _aimingSince >= 0f && now - _aimingSince >= Threat;
        return now >= _end || threatens ? DemandStep.Expired : DemandStep.Wait;
    }
}
