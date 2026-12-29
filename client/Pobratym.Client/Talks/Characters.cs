namespace Pobratym.Client.Talks;

/// <summary>How hard someone is to talk to, from the easiest.</summary>
public enum Kind
{
    Scav,
    Pmc,
    /// <summary>A boss's guard, a raider, a rogue, a cultist: someone who fights for a cause or for pay.</summary>
    Guard,
    Boss,
}

/// <summary>Where someone comes from: it decides their voice and what they speak when they aren't speaking to the player.</summary>
public enum Origin
{
    Russian,
    Ukrainian,
    American,
}

/// <summary>Who can be spoken to, from the name of the game's WildSpawnType.</summary>
public static class Characters
{
    // Names that would follow the rules below, but don't talk or belong to special events
    private static readonly HashSet<string> Silent =
        ["bossTest", "followerTest", "bossTagillaAgro", "bossKillaAgro", "bossBoarSniper", "peacefullZryachiyEvent", "ravangeZryachiyEvent", "assaultTutorial"];

    /// <summary>A boss, or one of the guards who live and die for one.</summary>
    public static bool IsBossCrew(string role) => role.StartsWith("boss", StringComparison.Ordinal) || role.StartsWith("follower", StringComparison.Ordinal);

    private static readonly Dictionary<string, string> Portraits = new()
    {
        ["bossBully"] = "Reshala, the boss of Customs: a greedy, smug gangster who thinks everyone has a price.",
        ["bossKilla"] = "Killa, the boss of Interchange: a brutal loner in a tracksuit who loves the fight itself.",
        ["bossTagilla"] = "Tagilla, the boss of Factory: Killa's brother, a crazed welder with a sledgehammer who laughs while he hunts.",
        ["bossKojaniy"] = "Shturman, the boss of Woods: a cold, patient hunter who runs the sawmill.",
        ["bossGluhar"] = "Glukhar, the boss of Reserve: a hard military man who speaks in orders.",
        ["bossSanitar"] = "Sanitar, the boss of Shoreline: a doctor, calm and polite in a chilling way.",
        ["bossKnight"] = "Knight, leader of the Goons: a cynical ex-USEC commander.",
        ["followerBigPipe"] = "Big Pipe, one of the Goons: a jovial ex-USEC grenadier who loves explosions.",
        ["followerBirdEye"] = "Birdeye, one of the Goons: an ex-USEC sniper of very few words.",
        ["bossZryachiy"] = "Zryachiy, the sniper who guards the lighthouse: devout, solemn, guided by voices.",
        ["bossBoar"] = "Kaban, the boss of Streets: a huge, ill-tempered crime lord who owns the car dealership.",
        ["bossKolontay"] = "Kolontay, a corrupt ex-police boss: sarcastic, he treats everyone as a suspect.",
        ["bossPartisan"] = "Partisan, an old guerrilla fighter: suspicious, bitter, proud of his traps.",
        ["sectantPriest"] = "a cultist priest: you whisper, about omens, night and sacrifice.",
        ["sectantWarrior"] = "a cultist: you whisper, about omens and the night.",
        ["exUsec"] = "a rogue, an ex-USEC who holds the lighthouse area and answers to nobody.",
        ["pmcBot"] = "a raider, a disciplined mercenary who guards this place.",
    };

    /// <summary>Null for whoever doesn't speak: the infected, machines, characters of special events.</summary>
    public static Kind? KindOf(string role)
    {
        if (Silent.Contains(role))
        {
            return null;
        }

        return role switch
        {
            "assault" or "assaultGroup" or "marksman" or "cursedAssault" or "crazyAssaultEvent" or "civilian" => Kind.Scav,
            "pmcBEAR" or "pmcUSEC" => Kind.Pmc,
            "pmcBot" or "exUsec" or "exUsecFree" or "arenaFighter" or "blackDivision" or "vsRF" or "vsRFSniper" or "vsRFFight"
                or "sectantWarrior" or "sectantPriest" => Kind.Guard,
            _ when role.StartsWith("boss", StringComparison.Ordinal) => Kind.Boss,
            _ when role.StartsWith("follower", StringComparison.Ordinal) => Kind.Guard,
            _ => null,
        };
    }

    /// <summary>Which character the voice should play. All the scavs sound alike, so that their shouts can be prepared once.</summary>
    public static string VoiceRole(string role) => KindOf(role) == Kind.Scav ? "assault" : role;

    /// <summary>Whether they shout as soldiers do. The others are scavs, gangsters and cultists.</summary>
    /// <param name="character">As in <see cref="VoiceRole"/>, or "mate" for a teammate.</param>
    public static bool IsSoldier(string character) =>
        character is "mate" or "pmcBEAR" or "pmcUSEC" or "pmcBot" or "exUsec" or "exUsecFree" or "arenaFighter" or "blackDivision" or "vsRF" or "vsRFSniper" or "vsRFFight"
            or "bossKnight" or "followerBigPipe" or "followerBirdEye" || character.Contains("Gluhar", StringComparison.Ordinal);

    /// <param name="person">A number that is always the same for the same person.</param>
    public static Origin OriginOf(string role, int person) =>
        role switch
        {
            "bossKnight" or "followerBigPipe" or "followerBirdEye" or "exUsec" or "exUsecFree" or "blackDivision" => Origin.American,
            // USEC hires on both sides of the ocean
            "pmcUSEC" => person % 3 == 0 ? Origin.Ukrainian : Origin.American,
            _ => Origin.Russian,
        };

    /// <summary>The first line of the AI's instructions.</summary>
    public static string Introduce(string name, string role) =>
        Portraits.TryGetValue(role, out var portrait)
            ? $"You are {(char.IsLower(portrait[0]) ? name + ", " : "")}{portrait}"
            : KindOf(role) switch
            {
                Kind.Pmc => $"You are {name}, a {(role == "pmcBEAR" ? "BEAR operator, Russian military" : "USEC operator, a western contractor")} in Tarkov: professional, tense, terse.",
                Kind.Guard => $"You are {name}, a bodyguard of a local boss in Tarkov: loyal, threatening, not very bright.",
                Kind.Boss => $"You are {name}, a feared boss in Tarkov, used to being obeyed.",
                _ => $"You are {name}, a scav in Tarkov: a poor, wary local with a gun, who speaks in short, rough sentences.",
            };
}
