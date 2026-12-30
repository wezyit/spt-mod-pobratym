namespace Pobratym.Client.Talks;

/// <summary>What a teammate says about the enemies who fell.</summary>
/// <param name="Count">How many fell since the last call.</param>
/// <param name="Speaker">Who says it, one of those who saw it.</param>
/// <param name="Own">They brought down at least one of them; otherwise they confirm somebody else's.</param>
public readonly record struct KillCall(string Speaker, int Count, bool Own);

/// <summary>
/// One voice for each enemy who falls, from whoever really saw it: the one who fired or, when it was the player or another
/// one who must keep quiet, somebody who confirms it. Those who fall close together are told in one sentence.
/// </summary>
public sealed class KillCalls
{
    /// <summary>Seconds to wait for another one to fall, between two calls, and after which a kill is old news.</summary>
    public const float Gather = 0.6f, Pause = 3f, Stale = 6f;

    /// <summary>Seconds of quiet before someone says that they see no other enemy, and between two of those.</summary>
    public const float Quiet = 7f, ClearPause = 40f;

    /// <summary>Seconds after the last kill beyond which saying it makes no sense any more.</summary>
    public const float ClearStale = 25f;

    private readonly List<(string? Killer, string[] Witnesses, float At)> _fallen = [];
    private float _next = float.MinValue;
    private float _lastKill = float.MinValue;
    private float _lastTrouble = float.MinValue;
    private float _nextClear = float.MinValue;
    private bool _owesClear;

    /// <param name="killer">The teammate who did it; null for the player.</param>
    /// <param name="witnesses">The teammates who saw it, the closest to the player first. Nobody speaks of what nobody saw.</param>
    public void Fell(string? killer, IEnumerable<string> witnesses, float now)
    {
        var saw = witnesses.ToArray();
        if (saw.Length == 0)
        {
            return;
        }

        _lastKill = now;
        _owesClear = true;
        _fallen.Add((killer, saw, now));
    }

    /// <param name="free">Nobody is talking with the player or about to.</param>
    /// <param name="able">The teammates who are alive and weren't told to be quiet.</param>
    public KillCall? Next(bool free, IReadOnlyCollection<string> able, float now)
    {
        _fallen.RemoveAll(one => now - one.At > Stale);
        if (!free || _fallen.Count == 0 || now < _next || now - _fallen[^1].At < Gather && now - _fallen[0].At < 2 * Gather)
        {
            return null;
        }

        // The last one who fired first, then whoever saw the last one fall
        var speaker = _fallen.AsEnumerable().Reverse().Where(one => one.Killer != null && one.Witnesses.Contains(one.Killer)).Select(one => one.Killer!)
            .Concat(_fallen.AsEnumerable().Reverse().SelectMany(one => one.Witnesses)).FirstOrDefault(able.Contains);
        if (speaker == null)
        {
            _fallen.Clear();
            return null;
        }

        // They only count those they saw
        var seen = _fallen.Where(one => one.Witnesses.Contains(speaker)).ToArray();
        _fallen.Clear();
        _next = now + Pause;
        return new KillCall(speaker, seen.Length, seen.Any(one => one.Killer == speaker));
    }

    /// <summary>Whether it is time to say, once for each fight, that no other enemy is in sight.</summary>
    /// <param name="trouble">An enemy the team knows of is alive, or somebody is fighting.</param>
    public bool IsClear(bool free, bool trouble, float now)
    {
        if (trouble)
        {
            _lastTrouble = now;
        }

        if (!_owesClear || now - _lastKill > ClearStale)
        {
            _owesClear = false;
            return false;
        }

        if (!free || trouble || now < _nextClear || now - Math.Max(_lastKill, _lastTrouble) < Quiet)
        {
            return false;
        }

        _owesClear = false;
        _nextClear = now + ClearPause;
        return true;
    }

    /// <summary>The game's own cries for the same thing, which would be a second voice.</summary>
    public static bool IsKillCry(string trigger) => trigger is "OnEnemyDown" or "EnemyDown" or "ScavDown" or "KnifeKill";

    /// <summary>Every sentence it may say in that language: few and always the same, so each is recorded only once. Empty for a language without lines.</summary>
    public static string[] Lines(int count, bool own, string language) => (Math.Clamp(count, 1, 4), language.ToLowerInvariant()) switch
    {
        (1, "it") => own ? ["Uno a terra!", "Bersaglio abbattuto!", "L'ho steso!"] : ["Confermo, è a terra!", "È andato giù!", "Bersaglio a terra, confermato!"],
        (2, "it") => ["Due a terra!", "Giù tutti e due!"],
        (3, "it") => ["Tre a terra!"],
        (4, "it") => ["Ne abbiamo stesi un bel po'!"],
        (1, "en") => own ? ["One down!", "Target down!", "Dropped him!"] : ["Confirmed, he's down!", "He's down!", "Target down, confirmed!"],
        (2, "en") => ["Two down!", "Both down!"],
        (3, "en") => ["Three down!"],
        (4, "en") => ["We dropped a bunch of them!"],
        _ => [],
    };

    /// <summary>True as far as they know: they only speak of what they see.</summary>
    public static string[] ClearLines(string language) => language.ToLowerInvariant() switch
    {
        "it" => ["Area libera, per ora.", "Non ne vedo altri. Libero."],
        "en" => ["Area clear, for now.", "I don't see any more. Clear."],
        _ => [],
    };
}
