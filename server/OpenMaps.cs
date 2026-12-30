using Pobratym.Team;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Pobratym;

/// <summary>
/// Opens the maps that the game's story keeps closed. It changes only what the running server tells the game about each map:
/// the profile isn't touched, so the story and the quests go on as before, and closing them again leaves nothing behind.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class OpenMaps(LocationTable locations)
{
    /// <summary>Not a raid like the others: it is the end of the story.</summary>
    private const string StoryEnd = "terminal";
    /// <summary>A real map that the game lets in only on foot, from Shoreline, so it isn't in the list where a raid is chosen.</summary>
    private const string OnlyOnFoot = "Labyrinth";

    private sealed record Locks(bool Enabled, bool ByQuest, bool Hidden, IEnumerable<string> Keys, IEnumerable<string> KeysPvE);

    private readonly List<(LocationBase Map, Locks Locks)> _before = [];
    private MapAccess? _now;

    /// <summary>What it did, for the log. Null when nothing had to change.</summary>
    public string? Apply(MapAccess wanted)
    {
        if (wanted == (_now ?? MapAccess.AsInGame))
        {
            return null;
        }

        // Always from the game's own values, so the order in which the choices are made doesn't matter
        foreach (var (map, locks) in _before)
        {
            (map.Enabled, map.LockedByQuest, map.HiddenWhenLockedByQuest, map.AccessKeys, map.AccessKeysPvE) = locks;
        }

        _before.Clear();
        _now = wanted;
        if (wanted == MapAccess.AsInGame)
        {
            return "Mappe: come nel gioco, si aprono con la storia.";
        }

        foreach (var map in locations.GetDictionary().Values.Select(location => location.Base).OfType<LocationBase>())
        {
            var closed = map.LockedByQuest || map.Id == OnlyOnFoot;
            if ((!closed && !(map.Enabled && map.AccessKeys.Any())) || map.Id.StartsWith(StoryEnd, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _before.Add((map, new(map.Enabled, map.LockedByQuest, map.HiddenWhenLockedByQuest, map.AccessKeys, map.AccessKeysPvE)));
            (map.LockedByQuest, map.HiddenWhenLockedByQuest) = (false, false);
            map.Enabled |= map.Id == OnlyOnFoot;
            if (wanted == MapAccess.Open)
            {
                (map.AccessKeys, map.AccessKeysPvE) = ([], []);
            }
        }

        var items = wanted == MapAccess.Open ? "senza oggetti d'ingresso" : "con gli oggetti d'ingresso del gioco";
        return $"Mappe aperte, {items}: {string.Join(", ", _before.Select(each => each.Map.Id).Order())}.";
    }
}
