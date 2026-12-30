namespace Pobratym.Client.Team;

/// <summary>Where a teammate is when the player leaves the raid.</summary>
/// <param name="Flat">Metres from the player on the ground: the floor they are on doesn't count.</param>
/// <param name="Absent">They never got into the raid.</param>
public readonly record struct Leaving(string Name, float Flat, bool Dead, bool Absent = false);

/// <summary>Who gets out with the player. No game object here, so it can be tested.</summary>
public static class Muster
{
    /// <summary>Metres on the ground within which a teammate leaves with the player.</summary>
    public const float Radius = 50f;

    public static bool GetsOut(Leaving one) => !one.Dead && !one.Absent && one.Flat <= Radius;

    public static (string Title, string Text) Tell(IReadOnlyCollection<Leaving> team, string language)
    {
        var english = language != "it";
        var count = team.Count(GetsOut) + 1;
        var title = count == 1 ? english ? "YOU GOT OUT ALONE" : "NESSUN COMPAGNO È USCITO CON TE"
            : english ? $"{count} OF YOU GOT OUT" : $"SIETE USCITI IN {Number(count)}";
        var behind = team.Where(one => !one.Dead && !one.Absent && !GetsOut(one)).Select(one => one.Name).ToArray();
        var dead = team.Where(one => one.Dead).Select(one => one.Name).ToArray();
        var absent = team.Where(one => one.Absent).Select(one => one.Name).ToArray();
        var parts = new List<string>();
        if (behind.Length > 0)
        {
            parts.Add((english ? "Left behind: " : "Indietro: ") + string.Join(", ", behind) + ".");
        }

        if (dead.Length > 0)
        {
            parts.Add((english ? "Fallen: " : "Caduti: ") + string.Join(", ", dead) + ".");
        }

        if (absent.Length > 0)
        {
            parts.Add((english ? "Never arrived: " : "Mai arrivati: ") + string.Join(", ", absent) + ".");
        }

        return (title, parts.Count > 0 ? string.Join(" ", parts) : english ? "The whole team is out." : "La squadra è al completo.");
    }

    private static string Number(int count) => count switch { 2 => "DUE", 3 => "TRE", 4 => "QUATTRO", 5 => "CINQUE", _ => count.ToString() };
}
