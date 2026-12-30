using System.Reflection;
using HarmonyLib;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Services.InRaid;

namespace Pobratym;

/// <summary>
/// Takes out of a raid the people that the player doesn't want to meet. It works on the copy of the map that the server makes
/// for each raid, after the waves added by the server and by other mods: the map itself stays as it is, so whoever is
/// switched on again comes back with the game's own rules. The teammates don't come from here: the plugin brings them in.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class RaidPopulation(ISptLogger<RaidPopulation> logger)
{
    /// <summary>The first raid of a new character and the end of the story, which need the people they were written for.</summary>
    private static readonly string[] Story = ["sandbox_start", "terminal"];

    private static RaidPopulation? _active;

    public void Start()
    {
        _active = this;
        new RaidPatch().Enable();
    }

    /// <summary>What it did, for the log. Null when nothing had to change.</summary>
    public static string? Apply(LocationBase map, Population wanted)
    {
        if (wanted == new Population() || Story.Any(name => map.Id.StartsWith(name, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        // The guards go with their boss, whoever they are
        var gone = map.BossLocationSpawn.RemoveAll(wave => !wanted.Wants(Population.FolkOf(wave.BossName)))
            + map.Waves.RemoveAll(wave => !wanted.Wants(Population.FolkOf(wave.WildSpawnType.ToString())));
        if (!wanted.Scavs)
        {
            // The scavs that the game adds by itself as the raid goes on. The laboratory has none of these, so the game is used to it
            (map.NewSpawn, map.OfflineNewSpawn, map.NewSpawnForPlayers) = (false, false, false);
            map.MinMaxBots.RemoveAll(limit => Population.FolkOf(limit.WildSpawnType) == Folk.Scav);
        }

        var names = new (bool On, string Name)[] { (wanted.Bosses, "boss"), (wanted.Pmcs, "PMC nemici"), (wanted.Scavs, "scav"), (wanted.Soldiers, "raider e Rogue") };
        return $"{map.Id}: senza {string.Join(", ", names.Where(each => !each.On).Select(each => each.Name))} ({gone} gruppi tolti, ne restano {map.BossLocationSpawn.Count + map.Waves.Count}).";
    }

    private void Prepare(LocationBase map)
    {
        try
        {
            if (Apply(map, SquadProfiles.Difficulty.Current.Spawns) is { } done)
            {
                logger.Info($"[Pobratym] Chi c'è in raid, {done}");
            }
        }
        catch (Exception e)
        {
            // Better a raid with everyone than no raid
            logger.Error($"[Pobratym] Chi c'è in raid: {e.Message}", e);
        }
    }

    private sealed class RaidPatch : AbstractPatch
    {
        protected override MethodBase? GetTargetMethod() => AccessTools.Method(typeof(LocationLifecycleService), nameof(LocationLifecycleService.GenerateLocationAndLoot));

        [PatchPostfix]
        private static void After(LocationBase __result) => _active?.Prepare(__result);
    }
}
