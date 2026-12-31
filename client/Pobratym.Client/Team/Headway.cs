using System.Numerics;

namespace Pobratym.Client.Team;

/// <summary>What to do about someone who should be walking and gets nowhere.</summary>
public enum WayOut
{
    None,
    /// <summary>Forget the way they were on, and look for another straight to the player.</summary>
    AnotherWay,
    /// <summary>Another way didn't help either: get their legs going again, from the closest place one can walk from.</summary>
    Unstick,
    /// <summary>No way works: put them close to the player, where the player doesn't see it.</summary>
    BringBack,
    /// <summary>The same, even if the player is looking at the place where they are now: better than leaving them behind.</summary>
    BringBackAnyway,
}

/// <summary>Notices who is stuck on the way. No game object here, so it can be tested.</summary>
public sealed class Headway
{
    private const float Patience = 3f;
    private const float Shake = 6f;
    private const float GiveUp = 12f;
    private const float NoMatterWhat = 21f;
    private Vector3 _anchor;
    private float _since = float.MinValue;
    private float _asked = float.MinValue;
    private float _nextTry;

    /// <summary>They have stopped on purpose.</summary>
    public void Rest() => _since = float.MinValue;

    /// <summary>
    /// A new order. Whoever was free starts from scratch, but not whoever was stuck: in the raid of 0.31.0 the player called Vuk
    /// again and again, and each time the count began anew.
    /// </summary>
    public void NewOrder(float now)
    {
        if (_since == float.MinValue || now - _since < Patience || now - _asked > 1.5f)
        {
            Rest();
        }
    }

    /// <summary>To be asked at every step of a walk.</summary>
    public WayOut Judge(Vector3 position, float now)
    {
        // Not asked for a while: they were not walking
        if (_since == float.MinValue || now - _asked > 1.5f || Vector3.Distance(position, _anchor) > 1.5f)
        {
            (_anchor, _since, _nextTry) = (position, now, now + Patience);
        }

        _asked = now;
        if (now < _nextTry)
        {
            return WayOut.None;
        }

        _nextTry = now + Patience;
        return (now - _since) switch
        {
            >= NoMatterWhat => WayOut.BringBackAnyway,
            >= GiveUp => WayOut.BringBack,
            >= Shake => WayOut.Unstick,
            _ => WayOut.AnotherWay,
        };
    }
}
