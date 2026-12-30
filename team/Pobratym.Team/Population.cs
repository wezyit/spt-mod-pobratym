namespace Pobratym.Team;

public enum Folk
{
    /// <summary>Whoever isn't in the player's hands: zombies and other guests of the events, the tutorial, the BTR's gunner.</summary>
    Other,
    /// <summary>With their guards, and the cultists.</summary>
    Boss,
    Pmc,
    /// <summary>The snipers on the roofs too.</summary>
    Scav,
    /// <summary>Raiders, Rogues, Black Division and the machine gunners: trained people who guard a place without a boss.</summary>
    Soldier,
}

/// <summary>Who the player wants to meet in raid. Whoever is on follows the game's own rules: chances, numbers, places and times.</summary>
public sealed record Population
{
    public bool Bosses { get; init; } = true;
    public bool Pmcs { get; init; } = true;
    public bool Scavs { get; init; } = true;
    public bool Soldiers { get; init; } = true;

    /// <summary>The first raid of a new character and the end of the story, which need the people they were written for.</summary>
    private static readonly string[] Story = ["sandbox_start", "terminal"];

    /// <param name="map">The name the game gives to the map, such as factory4_day.</param>
    public bool LeavesAlone(string? map) => this == new Population() || map is null || Story.Any(name => map.StartsWith(name, StringComparison.OrdinalIgnoreCase));

    public bool Wants(Folk folk) => folk switch
    {
        Folk.Boss => Bosses,
        Folk.Pmc => Pmcs,
        Folk.Scav => Scavs,
        Folk.Soldier => Soldiers,
        _ => true,
    };

    /// <param name="role">The name the game gives to a kind of bot, such as bossKilla.</param>
    public static Folk FolkOf(string? role)
    {
        role ??= "";
        bool Starts(params string[] names) => names.Any(name => role.StartsWith(name, StringComparison.OrdinalIgnoreCase));

        // Their leaders are called bosses too, but they are one of many squads of Black Division
        if (role.Contains("BlackDiv", StringComparison.OrdinalIgnoreCase) || Starts("pmcBot", "exUsec", "blackDivision", "vsRF", "sentry", "arenaFighter"))
        {
            return Folk.Soldier;
        }

        // The game writes a cultist's name as "sectact" once
        if (Starts("boss", "follower", "sectant", "sectact", "tagillaHelper") || role.Contains("Zryachiy", StringComparison.OrdinalIgnoreCase))
        {
            return Folk.Boss;
        }

        return Starts("pmcBEAR", "pmcUSEC") ? Folk.Pmc
            : Starts("assaultTutorial") ? Folk.Other
            : Starts("assault", "marksman", "cursedAssault", "crazyAssault") ? Folk.Scav
            : Folk.Other;
    }
}
