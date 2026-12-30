namespace Pobratym.Team;

/// <summary>Taking some items out of an inventory without losing what others have put inside them.</summary>
public static class Reclaim
{
    /// <returns>What stays where it is, and what was inside something taken away, with all that it holds in turn.</returns>
    public static (List<T> Kept, List<T> Orphans) From<T>(IReadOnlyList<T> items, Func<T, string> idOf, Func<T, string?> parentOf, IReadOnlySet<string> taken)
    {
        var parents = new Dictionary<string, string?>();
        foreach (var item in items)
        {
            parents[idOf(item)] = parentOf(item);
        }

        var (kept, orphans) = (new List<T>(), new List<T>());
        foreach (var item in items.Where(item => !taken.Contains(idOf(item))))
        {
            var above = parentOf(item);
            // A broken file could go round in circles
            for (var steps = 0; above is not null && !taken.Contains(above) && steps < 50; steps++)
            {
                above = parents.GetValueOrDefault(above);
            }

            (above is not null && taken.Contains(above) ? orphans : kept).Add(item);
        }

        return (kept, orphans);
    }
}
