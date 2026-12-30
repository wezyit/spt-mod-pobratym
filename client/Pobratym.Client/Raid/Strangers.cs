using EFT;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using JsonType;
using Pobratym.Team;

namespace Pobratym.Client.Raid;

/// <summary>
/// Takes out of a raid the people that the player switched off in the panel, at the moment when the game makes the raid.
/// The server does it too, but the game takes who comes from the map it read when it started, not from the copy it gets for the raid.
/// The teammates don't come from here: <see cref="Team.SquadSpawner"/> brings them in.
/// </summary>
internal static class Strangers
{
    private sealed record Before(LocationSettings.Location Map, Il2CppReferenceArray<BossLocationSpawn>? Bosses, Il2CppReferenceArray<WildSpawnWave>? Waves,
        Il2CppReferenceArray<MinMaxBots>? Limits, bool NewSpawn, bool OfflineNewSpawn, bool NewSpawnForPlayers);

    /// <summary>The game keeps the same map for the next raids, so it gets back what was taken out.</summary>
    private static Before? _before;

    private static string? _map;

    public static void Begin()
    {
        Put(typeof(LocalGame), nameof(LocalGame.Create), nameof(BeforeCreate));
        Put(typeof(BossSpawnScenario), nameof(BossSpawnScenario.Run), nameof(BeforeRun));
    }

    private static void Put(Type where, string method, string prefix)
    {
        try
        {
            new Harmony("pobratym.strangers").Patch(AccessTools.Method(where, method) ?? throw new MissingMethodException(where.Name, method),
                prefix: new HarmonyMethod(typeof(Strangers), prefix));
            Plugin.Logger.LogInfo($"Strangers: in place on {where.Name}.{method}");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Strangers: could not be put in place on {where.Name}.{method}: {e}");
        }
    }

    private static void BeforeCreate(LocationSettings.Location location)
    {
        try
        {
            GiveBack();
            _map = location?.Id;
            var wanted = PanelSettings.Spawns;
            if (location == null || wanted.LeavesAlone(location.Id))
            {
                return;
            }

            _before = new(location, location.BossLocationSpawn, location.waves, location.MinMaxBots, location.NewSpawn, location.OfflineNewSpawn, location.NewSpawnForPlayers);
            // In the log, how many there were tells where the game takes them from
            var (bosses, waves) = (location.BossLocationSpawn?.Length ?? 0, location.waves?.Length ?? 0);
            location.BossLocationSpawn = Keep(location.BossLocationSpawn, wave => wanted.Wants(Population.FolkOf(wave.BossName)));
            location.waves = Keep(location.waves, wave => wanted.Wants(Population.FolkOf(wave.WildSpawnType.ToString())));
            if (!wanted.Scavs)
            {
                (location.NewSpawn, location.OfflineNewSpawn, location.NewSpawnForPlayers) = (false, false, false);
                location.MinMaxBots = Keep(location.MinMaxBots, limit => Population.FolkOf(limit.WildSpawnType.ToString()) != Folk.Scav);
            }

            Plugin.Logger.LogInfo($"Strangers in {location.Id}: bosses {wanted.Bosses}, PMCs {wanted.Pmcs}, scavs {wanted.Scavs}, raiders and Rogues {wanted.Soldiers}. "
                + $"Groups kept: {location.BossLocationSpawn?.Length ?? 0} of {bosses}, waves {location.waves?.Length ?? 0} of {waves}, more scavs during the raid {location.OfflineNewSpawn}");
        }
        catch (Exception e)
        {
            // Better a raid with everyone than no raid
            Plugin.Logger.LogError(e);
        }
    }

    /// <summary>A last look when the game sends the groups in, in case it has added some by itself or took them from somewhere else.</summary>
    private static void BeforeRun(BossSpawnScenario __instance)
    {
        try
        {
            var wanted = PanelSettings.Spawns;
            if (wanted.LeavesAlone(_map ?? Comfort.Common.Singleton<GameWorld>.Instance?.LocationId) || __instance?.BossSpawnWaves is not { } waves)
            {
                return;
            }

            var kept = Keep(waves, wave => wanted.Wants(Population.FolkOf(wave.BossName)));
            Plugin.Logger.LogInfo($"Strangers: {waves.Length} groups about to enter, {waves.Length - kept.Length} of them not wanted and taken out");
            if (kept.Length != waves.Length)
            {
                __instance._BossSpawnWaves_k__BackingField = kept;
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    private static void GiveBack()
    {
        if (_before is not { } before)
        {
            return;
        }

        _before = null;
        var map = before.Map;
        (map.BossLocationSpawn, map.waves, map.MinMaxBots) = (before.Bosses!, before.Waves!, before.Limits!);
        (map.NewSpawn, map.OfflineNewSpawn, map.NewSpawnForPlayers) = (before.NewSpawn, before.OfflineNewSpawn, before.NewSpawnForPlayers);
    }

    private static Il2CppReferenceArray<T> Keep<T>(Il2CppReferenceArray<T>? all, Func<T, bool> wanted) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase =>
        all == null ? null! : new Il2CppReferenceArray<T>(all.Where(each => each != null && wanted(each)).ToArray());
}
