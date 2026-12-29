namespace Pobratym.Client.Talks;

/// <summary>
/// "Non sparare", said aloud to a stranger: the teammates who heard it don't fire first at that group. It ends as soon as one of
/// them fires at the team or the player fires, and with the encounter. The order given by radio is another thing: that one is for the whole raid.
/// </summary>
public sealed class NoFirstShot
{
    /// <summary>Seconds after the last word, or after the end of a talk or a truce, in which it is still the same encounter.</summary>
    public const float Encounter = 90f;
    /// <summary>For whoever was already firing: the time to hear and stop.</summary>
    public const float TimeToHear = 1f;

    private sealed record Pact(HashSet<string> Mates, float Since, float Until);

    private readonly Dictionary<int, Pact> _pacts = [];

    /// <param name="sinceAttack">Seconds since that group last fired at the team.</param>
    public void Ask(int group, IEnumerable<string> mates, float now, float sinceAttack) =>
        _pacts[group] = new Pact([.. mates], now + (sinceAttack < 2f ? TimeToHear : 0f), now + Encounter);

    public bool Binds(int group, string mate) => _pacts.TryGetValue(group, out var pact) && pact.Mates.Contains(mate);

    public bool Has(int group) => _pacts.ContainsKey(group);

    /// <summary>They are still talking, or at truce.</summary>
    public void GoesOn(int group, float now)
    {
        if (_pacts.TryGetValue(group, out var pact))
        {
            _pacts[group] = pact with { Until = now + Encounter };
        }
    }

    /// <summary>True when it ends here: they have fired after they were asked not to.</summary>
    public bool Attacked(int group, float at) => _pacts.TryGetValue(group, out var pact) && at > pact.Since && _pacts.Remove(group);

    /// <summary>The player fires, or says to fire. True when there was something to end.</summary>
    public bool End()
    {
        var any = _pacts.Count > 0;
        _pacts.Clear();
        return any;
    }

    public void Forget(float now)
    {
        foreach (var group in _pacts.Where(one => now > one.Value.Until).Select(one => one.Key).ToArray())
        {
            _pacts.Remove(group);
        }
    }
}
