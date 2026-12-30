using EFT;
using HarmonyLib;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>
/// The player and the teammates can't be enemies of each other, whatever the game or another mod decides.
/// It stops the game in the three places where every reason ends up: when a bot takes note of an enemy, when it picks
/// one to deal with, and when it pulls the trigger. For all the other bots nothing changes.
/// It also keeps the game from judging again who the team's enemies are: see <see cref="BeforeReview"/>.
/// </summary>
internal static class Loyalty
{
    private static readonly HashSet<string> Mates = [];
    private static readonly Dictionary<string, int> Shots = [];
    private static readonly Dictionary<string, float> Attacks = [];
    private static Player? _player;

    /// <summary>Whether a teammate may not fire at whoever they are aiming at now: an order, a talk or a truce.</summary>
    public static Func<BotOwner, bool>? Forbids { get; set; }

    /// <summary>Whether someone who is not a friend must not be hit by mistake either: they are talking or in a truce.</summary>
    public static Func<BotOwner, bool>? Spares { get; set; }

    /// <summary>Who a teammate is firing at although they should not. The friends in between are safe all the same.</summary>
    public static Func<BotOwner, Player?>? SlipsAt { get; set; }

    private static bool _patched;
    private static float _nextNews;
    private static IntPtr _group;
    private static bool _reviewStopped;

    /// <summary>From now on only we decide who is a friend or an enemy of this group.</summary>
    public static void Guard(BotsGroup group) => _group = group.Pointer;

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
        Shots.Clear();
        Attacks.Clear();
        _player = null;
        Forbids = null;
        Spares = null;
        SlipsAt = null;
        _group = IntPtr.Zero;
        _reviewStopped = false;
    }

    /// <summary>Seconds since a stranger last pulled the trigger with the player or a teammate as target, near misses included.</summary>
    public static float SinceShotAtTeam(string profileId) => Attacks.TryGetValue(profileId, out var at) ? Time.time - at : float.MaxValue;

    public static int ShotsOf(string profileId) => Shots.GetValueOrDefault(profileId);

    /// <summary>Whether pulling the trigger now would aim at a friend, or through one.</summary>
    public static bool Endangers(BotOwner bot)
    {
        if (_player == null || bot.GetPlayer is not { } shooter || !Mates.Contains(bot.ProfileId))
        {
            return false;
        }

        var slip = SlipsAt?.Invoke(bot);
        var target = slip != null ? slip.Cast<IPlayer>() : bot.Memory?.GoalEnemy?.Person;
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
            if (other != null && other.ProfileId != bot.ProfileId && other.ProfileId != slip?.ProfileId && (IsFriend(other.ProfileId) || (other.AIData?.BotOwner is { } stranger && Spares?.Invoke(stranger) == true))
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
        Put(harmony, AccessTools.Method(typeof(BotGroupHostility), nameof(BotGroupHostility.UpdateHostilityStatusForAllPlayers)), nameof(BeforeReview));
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

    /// <summary>
    /// Again and again the game goes through everyone in the raid and decides anew what they are to each group, from the map's settings.
    /// Ground Zero has none for PMCs (the server's log says "can only edit existing. Skipping"), so there an enemy PMC became
    /// a stranger again moments after shooting at the player, and the teammates forgot them: raids of 0.16.1 and 0.17.0.
    /// </summary>
    private static bool BeforeReview(BotGroupHostility __instance)
    {
        try
        {
            if (_group == IntPtr.Zero || __instance.OwnedGroup is not { } group || group.Pointer != _group)
            {
                return true;
            }

            if (!_reviewStopped)
            {
                _reviewStopped = true;
                Plugin.Logger.LogInfo("Loyalty: the game no longer decides who the team's enemies are");
            }

            return false;
        }
        catch (Exception e)
        {
            Tell(e);
            return true;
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
                Tell(bot, "did not shoot: a friend, or someone in a truce, is in the way");
                __result = false;
                return false;
            }

            if (Mates.Count > 0 && Forbids != null && __instance._owner is { } told && Mates.Contains(told.ProfileId) && Forbids(told))
            {
                __result = false;
                return false;
            }

            if (Mates.Count > 0 && __instance._owner is { } shooter && Mates.Contains(shooter.ProfileId))
            {
                Shots[shooter.ProfileId] = ShotsOf(shooter.ProfileId) + 1;
            }
            else if (_player != null && __instance._owner is { } stranger && stranger.Memory?.GoalEnemy?.Person is { } victim && IsFriend(victim.ProfileId))
            {
                Attacks[stranger.ProfileId] = Time.time;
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
