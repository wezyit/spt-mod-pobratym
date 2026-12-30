using Pobratym.Team;

namespace Pobratym.Panel;

/// <summary>The teammates' health as the player reads it, in percent of a typical boss.</summary>
public static class ToughnessSteps
{
    private static readonly Dictionary<int, string> Usual = new()
    {
        [Toughness.Ordinary] = "Come un PMC",
        [75] = "A metà tra PMC e boss",
        [Toughness.Boss] = "Come un boss",
        [150] = "Più di un boss",
        [Toughness.Most] = "Il doppio di un boss",
    };

    /// <summary>Also with a value that someone wrote by hand, or chose in an older version.</summary>
    public static IEnumerable<KeyValuePair<int, string>> With(int now) =>
        Usual.Append(new(now, $"{now}% di un boss")).DistinctBy(step => step.Key).OrderBy(step => step.Key);
}
