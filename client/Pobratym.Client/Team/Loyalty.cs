using EFT;
using HarmonyLib;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>
/// The player and the teammates can't be enemies of each other, whatever the game or another mod decides.
/// It stops the game in the three places where every reason ends up: when a bot takes note of an enemy, when it picks
/// one to deal with, and when it pulls the trigger. For all the other bots nothing changes.
/// </summary>
internal static class Loyalty
{
    private static readonly HashSet<string> Mates = [];
    private static Player? _player;
    private static bool _patched;
    private static float _nextNews;

    public static void Begin(Player player, IEnumerable<string> mates)
    {
        End();
        _player = player;
        Mates.UnionWith(mates);
        Patch();
    }

    public static void End()
    {
        Mates.Clear();
        _player = null;
    }

    /// <summary>Whether pulling the trigger now would aim at a friend, or through one.</summary>
    public static bool Endangers(BotOwner bot)
    {
        if (_player == null || bot.GetPlayer is not { } shooter || !Mates.Contains(bot.ProfileId))
        {
            return false;
        }

        var target = bot.Memory?.GoalEnemy?.Person;
        if (target != null && IsFriend(target.ProfileId))
        {
            return true;
        }

        var muzzle = shooter.PlayerBones.WeaponRoot.position;
        var reach = target == null ? 60f : Vector3.Distance(muzzle, target.Position);
        var direction = shooter.LookDirection;
        var players = Comfort.Common.Singleton<GameWorld>.Instance.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var other = players[i];
            if (other != null && other.ProfileId != bot.ProfileId && IsFriend(other.ProfileId)
                && LineOfFire.Crosses(Plain(muzzle), Plain(direction), reach, Plain(other.Position)))
            {
                return true;
            }
        }

        return false;
    }

    private static System.Numerics.Vector3 Plain(Vector3 v) => new(v.x, v.y, v.z);

    private static bool IsFriend(string profileId) => profileId == _player?.ProfileId || Mates.Contains(profileId);

    private static bool AreFriends(BotOwner? bot, IPlayer? other) =>
        Mates.Count > 0 && bot != null && other != null && Mates.Contains(bot.ProfileId) && IsFriend(other.ProfileId);

    private static void Patch()
    {
        if (_patched)
        {
            return;
        }

        _patched = true;
        var harmony = new Harmony("pobratym.loyalty");
        Put(harmony, AccessTools.Method(typeof(BotMemory), nameof(BotMemory.AddEnemyInfo)), nameof(BeforeAddEnemy));
        Put(harmony, AccessTools.PropertySetter(typeof(BotMemory), nameof(BotMemory.GoalEnemy)), nameof(BeforeGoalEnemy));
        Put(harmony, AccessTools.Method(typeof(ShootData), nameof(ShootData.Shoot)), nameof(BeforeShoot));
    }

    /// <summary>Without one of these the rest still works: <see cref="MateSquad"/> goes on correcting at every frame.</summary>
    private static void Put(Harmony harmony, System.Reflection.MethodBase? method, string prefix)
    {
        try
        {
            harmony.Patch(method ?? throw new MissingMethodException(prefix), prefix: new HarmonyMethod(typeof(Loyalty), prefix));
            Plugin.Logger.LogInfo($"Loyalty: {prefix} in place");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Loyalty: {prefix} could not be put in place: {e}");
        }
    }

    private static bool BeforeAddEnemy(BotMemory __instance, IPlayer enemy)
    {
        try
        {
            if (AreFriends(__instance._owner, enemy))
            {
                Tell(__instance._owner, "was about to take note of a friend as an enemy");
                return false;
            }
        }
        catch (Exception e)
        {
            Tell(e);
        }

        return true;
    }

    private static bool BeforeGoalEnemy(BotMemory __instance, EnemyInfo value)
    {
        try
        {
            if (value != null && AreFriends(__instance._owner, value.Person))
            {
                Tell(__instance._owner, "was about to go after a friend");
                return false;
            }
        }
        catch (Exception e)
        {
            Tell(e);
        }

        return true;
    }

    private static bool BeforeShoot(ShootData __instance, ref bool __result)
    {
        try
        {
            if (Mates.Count > 0 && __instance._owner is { } bot && Endangers(bot))
            {
                Tell(bot, "did not shoot: a friend is in the way");
                __result = false;
                return false;
            }
        }
        catch (Exception e)
        {
            Tell(e);
        }

        return true;
    }

    private static void Tell(BotOwner bot, string what)
    {
        if (Time.time >= _nextNews)
        {
            _nextNews = Time.time + 2f;
            Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} {what}");
        }
    }

    private static void Tell(Exception e)
    {
        if (Time.time >= _nextNews)
        {
            _nextNews = Time.time + 2f;
            Plugin.Logger.LogError(e);
        }
    }
}
