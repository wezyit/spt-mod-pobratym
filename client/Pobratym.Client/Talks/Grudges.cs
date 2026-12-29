namespace Pobratym.Client.Talks;

/// <summary>A raid in which the player shot a teammate, as the server remembers it.</summary>
/// <param name="Part">The game's name for the part of the body, such as "LeftLeg".</param>
/// <param name="Teased">How many times the team has brought it up by itself.</param>
public sealed record Grudge(string Raid, int Days, string Map, int Hits, bool Killed, string Part, int Teased = 0);

/// <summary>Someone in the raid and what they have against the player, the latest first.</summary>
public sealed record Victim(string Id, string Name, IReadOnlyList<Grudge> Grudges);

/// <summary>When and how the teammates remind the player of having shot them. No game object here, so it can be tested.</summary>
public static class GrudgeBook
{
    /// <summary>The same raid is brought up on their own initiative at most this many times. The AI still knows of it.</summary>
    public const int Enough = 4;

    /// <summary>The first time for sure, then only now and then: a joke told in every raid is no joke.</summary>
    public static double ChanceToTease(int teased) => teased switch { 0 => 1, < Enough => 0.4, _ => 0 };

    /// <summary>What to tease about in this raid, or null. The least worn joke first, then the worst deed.</summary>
    public static (Victim Victim, Grudge Grudge)? Pick(IEnumerable<Victim> victims, double dice) => victims
        .SelectMany(victim => victim.Grudges.Select(grudge => ((Victim Victim, Grudge Grudge)?)(victim, grudge)))
        .Where(one => dice < ChanceToTease(one!.Value.Grudge.Teased))
        .OrderBy(one => one!.Value.Grudge.Teased).ThenByDescending(one => one!.Value.Grudge.Killed).ThenBy(one => one!.Value.Grudge.Days)
        .FirstOrDefault();

    /// <summary>For the AI, in English, as seen by <paramref name="me"/>.</summary>
    public static string[] Facts(IEnumerable<Victim> victims, string me) =>
        [.. victims.SelectMany(victim => victim.Grudges.Take(2).Select(grudge => Fact(victim.Name == me ? "you" : victim.Name, grudge)))];

    public static string Fact(string victim, Grudge grudge) =>
        $"{When(grudge)}{(grudge.Map.Length > 0 ? $" on {grudge.Map}" : "")} the player, who is on your side, shot {victim} {Times(grudge.Hits)}{Where(grudge.Part)}{(grudge.Killed ? $" and killed {(victim == "you" ? "you" : "them")}. Somehow {(victim == "you" ? "you" : "they")} got patched up" : "")}.";

    private static string When(Grudge grudge) => grudge.Days switch
    {
        < 0 => "Earlier in this same raid",
        0 => "In a raid earlier today",
        1 => "In a raid yesterday",
        _ => $"In a raid {grudge.Days} days ago",
    };

    private static string Times(int hits) => hits switch { <= 1 => "once", 2 => "twice", _ => $"{hits} times" };

    private static string Where(string part) => part switch
    {
        "Head" => ", in the head",
        "Chest" => ", in the chest",
        "Stomach" => ", in the belly",
        "LeftArm" or "RightArm" => ", in the arm",
        "LeftLeg" or "RightLeg" => ", in the leg",
        _ => "",
    };
}

/// <summary>What they say without the AI. Null for the languages that have none.</summary>
public static class GrudgeLines
{
    /// <summary>As the bullet arrives.</summary>
    public static string? Hit(string language) => Pick(language,
        ["Ahia! Sono io, coglione!", "Ehi! Mi hai sparato!", "Ma che cazzo fai? Sono dei tuoi!", "Fermo! Sto con te, cazzo!"],
        ["Ow! It's me, you idiot!", "Hey! You shot me!", "What the hell? I'm on your side!", "Stop! I'm with you, damn it!"]);

    /// <summary>From someone who has seen the player kill one of them.</summary>
    public static string? Killed(string victim, string language) => Pick(language,
        [$"Hai ammazzato {victim}! Ma sei scemo?", $"Quello era {victim}, cazzo! Era dei nostri!"],
        [$"You killed {victim}! Are you out of your mind?", $"That was {victim}, damn it! One of ours!"]);

    /// <param name="mine">The one who speaks is the one who was shot.</param>
    public static string? Tease(string victim, bool mine, bool killed, string language) => (mine, killed) switch
    {
        (true, true) => Pick(language,
            ["Oggi magari non ammazzarmi, eh?", "L'ultima volta mi hai ucciso tu. Bella squadra.", "Sto dietro di te. Davanti ci sono già morto."],
            ["Maybe don't kill me today, huh?", "Last time it was you who killed me. Some team.", "I'll stay behind you. I already died in front."]),
        (true, false) => Pick(language,
            ["Il nemico è quello davanti. Io sono l'altro.", "Mi fa ancora male dove mi hai sparato, sai?", "Oggi mira a loro, non a me."],
            ["The enemy is the one in front. I'm the other one.", "Still hurts where you shot me, you know?", "Aim at them today, not at me."]),
        (false, true) => Pick(language,
            [$"{victim}, stai lontano dal suo mirino, stavolta.", $"Chi ammazzi oggi? {victim} l'hai già fatto."],
            [$"{victim}, keep out of those sights this time.", $"Who are you killing today? You've already done {victim}."]),
        _ => Pick(language,
            [$"{victim}, mettiti un bersaglio sulla schiena, così fa prima.", $"Occhio, {victim}: è armato e sta con noi."],
            [$"{victim}, paint a target on your back, saves time.", $"Careful, {victim}: armed, and on our side."]),
    };

    private static string? Pick(string language, string[] italian, string[] english)
    {
        var lines = language.ToLowerInvariant() switch { "it" => italian, "en" => english, _ => [] };
        return lines.Length == 0 ? null : lines[Random.Shared.Next(lines.Length)];
    }
}
