namespace Pobratym.Client.Talks;

/// <summary>What the teammates may notice about the player.</summary>
public enum Need { None, Wounds, Ammo }

/// <summary>
/// When a teammate says that the player is hurt or almost out of rounds: once for each time it happens, and rarely.
/// No game object here, so it can be tested.
/// </summary>
public sealed class Attention
{
    /// <summary>Seconds between two remarks, and between two about the same thing.</summary>
    public const float AnyNeed = 120f, SameNeed = 300f;
    /// <summary>How long it must last: someone who is reloading or already bandaging needs no advice.</summary>
    public const float Lasting = 5f;

    private readonly Dictionary<Need, float> _since = [];
    private readonly Dictionary<Need, float> _told = [];
    // Said once, until the player is well again
    private readonly HashSet<Need> _known = [];
    private float _last = float.MinValue;

    /// <param name="canSpeak">False in a fight, while someone is talking, or when nobody can. What lasts is said later.</param>
    /// <returns>What to say now. It counts as said.</returns>
    public Need Look(Loadout player, bool canSpeak, float now)
    {
        Follow(Need.Wounds, IsHurt(player), player.HeavyBleeding != true && player.Health > 0.7f, now);
        Follow(Need.Ammo, IsShort(player), player.SpareRounds > 0, now);
        if (!canSpeak || now < _last + AnyNeed)
        {
            return Need.None;
        }

        foreach (var need in new[] { Need.Wounds, Need.Ammo })
        {
            if (_since.TryGetValue(need, out var since) && now >= since + Lasting && !_known.Contains(need)
                && (!_told.TryGetValue(need, out var told) || now >= told + SameNeed))
            {
                _known.Add(need);
                _told[need] = _last = now;
                return need;
            }
        }

        return Need.None;
    }

    private static bool IsHurt(Loadout player) => player.HeavyBleeding == true || player.Health < 0.5f;

    /// <summary>A pistol drawn with a rifle on the back says nothing about the rifle.</summary>
    private static bool IsShort(Loadout player) =>
        player is { SpareRounds: 0, Rounds: { } rounds, MagazineSize: > 0 and { } size } && rounds * 3 <= size
        && !(player.InHands == Arm.Pistol && player.SlungWeapon != null);

    private void Follow(Need need, bool there, bool over, float now)
    {
        if (!there)
        {
            _since.Remove(need);
        }
        else
        {
            _since.TryAdd(need, now);
        }

        if (over)
        {
            _known.Remove(need);
        }
    }
}

/// <summary>What they say then. Null for the languages that have none: a phrase of the game does.</summary>
public static class AttentionLines
{
    public static string? Bringing(string language) => Pick(language,
        ["Hai pochi colpi. Aspetta, ti porto un caricatore.", "Sei quasi a secco. Ne ho uno buono per la tua arma, arrivo."],
        ["You're low on rounds. Wait, I'll bring you a magazine.", "You're almost dry. I've got one that fits, coming."]);

    public static string? Given(string language) => Pick(language,
        ["Ecco, è lì a terra. Raccoglilo.", "Te l'ho lasciato ai piedi. Fallo durare."],
        ["There, it's on the ground. Pick it up.", "Left it at your feet. Make it last."]);

    public static string? LowAmmo(string language) => Pick(language,
        ["Hai pochi colpi. Contali.", "Sei quasi a secco, stai attento."],
        ["You're low on rounds. Count them.", "You're almost dry, careful."]);

    public static string? Treating(string language) => Pick(language,
        ["Sei ferito. Stai fermo, arrivo.", "Sei messo male. Non muoverti, ci penso io."],
        ["You're hurt. Stay still, I'm coming.", "You're in bad shape. Don't move, I've got it."]);

    public static string? Hurt(string language) => Pick(language,
        ["Sei ferito. Curati, prima di andare avanti.", "Non stai bene. Fermati e curati."],
        ["You're hurt. Patch yourself up before we go on.", "You don't look good. Stop and patch up."]);

    private static string? Pick(string language, string[] italian, string[] english)
    {
        var lines = language.ToLowerInvariant() switch { "it" => italian, "en" => english, _ => [] };
        return lines.Length == 0 ? null : lines[Random.Shared.Next(lines.Length)];
    }
}
