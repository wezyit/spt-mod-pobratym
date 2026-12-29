namespace Pobratym.Team;

/// <summary>How much a teammate can take. The measure is a typical boss of the game, from the game's own numbers.</summary>
public static class Toughness
{
    /// <summary>In percent of a typical boss. Zero is an ordinary PMC or scav.</summary>
    public const int Ordinary = 0, Boss = 100, Most = 200;

    /// <summary>The bosses of the maps, as the server calls them. Not the ones of the events, nor the snipers nobody meets up close.</summary>
    public static readonly string[] Bosses =
        ["bossbully", "bosskilla", "bosstagilla", "bosskojaniy", "bossgluhar", "bosssanitar", "bossknight", "bossboar", "bosskolontay", "bosspartisan"];

    /// <summary>For each part of the body the middle value of the bosses, so that a single giant doesn't count more than the others.</summary>
    public static Dictionary<string, double> Typical(IEnumerable<IReadOnlyDictionary<string, double>> bosses) => bosses
        .SelectMany(boss => boss).GroupBy(part => part.Key).ToDictionary(part => part.Key, part =>
        {
            var values = part.Select(one => one.Value).Order().ToArray();
            var middle = values.Length / 2;
            return values.Length % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
        });

    /// <summary>Never less than what they have by themselves.</summary>
    public static double Points(double own, double boss, int percent) => percent <= Ordinary ? own : Math.Max(own, Math.Round(boss * percent / 100));
}
