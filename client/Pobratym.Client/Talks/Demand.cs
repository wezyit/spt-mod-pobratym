namespace Pobratym.Client.Talks;

public enum DemandStep
{
    Wait,
    /// <summary>The weapon is down: they have seen it.</summary>
    Met,
    /// <summary>The player keeps aiming at them: whoever is patient says so before the last warning.</summary>
    Reminder,
    /// <summary>The time is almost over, or the player is aiming at them: they say so once more before shooting.</summary>
    LastWarning,
    /// <summary>They have waited long enough.</summary>
    Expired,
}

/// <summary>How much of it they put up with. The usual one is what they have from the usual aggressiveness up.</summary>
/// <param name="Wait">Seconds before the last warning.</param>
/// <param name="Grace">Seconds, from the order, in which aiming at them is forgiven.</param>
/// <param name="Glance">Aiming at them for less than this doesn't count.</param>
/// <param name="Reminders">How many times they say not to aim at them before the last warning.</param>
/// <param name="LastWait">Seconds after the last warning.</param>
/// <param name="Threat">After the last warning, aiming at them this long is an answer.</param>
public readonly record struct Patience(float Wait, float Grace, float Glance, int Reminders, float LastWait, float Threat)
{
    /// <summary>Between two warnings to someone who doesn't stop aiming.</summary>
    public const float Pause = 6f;
    /// <summary>The aggressiveness of the easy level, and below: nobody is more patient than this.</summary>
    private const int Calmest = 15;

    public static readonly Patience Usual = new(14f, 4f, 0f, 0, 8f, 3f);

    /// <summary>From the setting and not from the name of the level, so that it holds for whoever makes their own rules too.</summary>
    /// <param name="aggressiveness">From 0 to 100.</param>
    public static Patience Of(int aggressiveness)
    {
        var ease = Math.Clamp((Odds.UsualAggressiveness - aggressiveness) / (float)(Odds.UsualAggressiveness - Calmest), 0f, 1f);
        return new(Usual.Wait + 14f * ease, Usual.Grace + 4f * ease, 1.5f * ease, (int)MathF.Round(2f * ease), Usual.LastWait + 4f * ease, Usual.Threat + 4f * ease);
    }

    /// <summary>Taking off a backpack, or finding a weapon in the inventory, takes longer than lowering one.</summary>
    public Patience ToLeaveSomething => this with { Wait = Math.Max(Wait, Demand.ToLeaveSomething) };
}

/// <summary>"Lower your weapon first", or "leave that here": how long they wait for it, and what counts.</summary>
/// <param name="notice">Seconds before a weapon that is down counts: whoever hasn't even noticed them yet has agreed to nothing.</param>
public sealed class Demand(float now, Patience patience, float notice = 0f)
{
    public const float ToLeaveSomething = 30f;
    /// <summary>Lowered for less than this is a gun on its way somewhere else.</summary>
    public const float Steady = 1.2f;

    private float _start = now;
    private float _end = now + patience.Wait;
    /// <summary>Until then, aiming at them has no consequences.</summary>
    private float _forgiven = now + patience.Grace;
    private int _reminders = patience.Reminders;
    private float _last = now;
    private float _downSince = -1f;
    private float _aimingSince = -1f;

    public bool Warned { get; private set; }

    /// <summary>They have only just asked.</summary>
    public bool IsNew => !Warned && _end - _last > patience.Wait - 0.2f;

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
            _forgiven += now - _last;
            _aimingSince = -1f;
        }

        _last = now;
        if (down && now - _start >= notice)
        {
            _downSince = _downSince < 0f ? now : _downSince;
            return now - _downSince >= Steady ? DemandStep.Met : DemandStep.Wait;
        }

        _downSince = -1f;
        _aimingSince = !aiming || speaking ? -1f : _aimingSince < 0f ? now : _aimingSince;
        var insists = aiming && now > _forgiven && (patience.Glance <= 0f || (_aimingSince >= 0f && now - _aimingSince >= patience.Glance));
        if (!Warned && insists && _reminders > 0 && now < _end)
        {
            _reminders--;
            _forgiven = now + Patience.Pause;
            return DemandStep.Reminder;
        }

        if (!Warned && (now >= _end || insists))
        {
            Warned = true;
            _end = now + patience.LastWait;
            _aimingSince = -1f;
            return DemandStep.LastWarning;
        }

        var threatens = Warned && _aimingSince >= 0f && now - _aimingSince >= patience.Threat;
        return now >= _end || threatens ? DemandStep.Expired : DemandStep.Wait;
    }
}
