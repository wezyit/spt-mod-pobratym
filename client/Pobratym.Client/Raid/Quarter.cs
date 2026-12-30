using EFT;
using HarmonyLib;
using Pobratym.Client.Team;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>
/// Who a group of bots spares for now, though the game says they are enemies: a scav who has surrendered to a PMC.
/// Nothing is changed in what the game thinks of them. It is only stopped where a bot takes note of an enemy, chooses one and fires,
/// so when it is over the game goes on by itself.
/// </summary>
internal static class Quarter
{
    private static readonly HashSet<(IntPtr Group, string Person)> Spared = [];
    private static bool _patched;
    private static bool _broken;
    private static float _nextNews;

    /// <returns>False when the game doesn't allow it: then nobody must surrender.</returns>
    public static bool Prepare()
    {
        if (_patched || _broken)
        {
            return _patched;
        }

        try
        {
            var harmony = new Harmony("pobratym.quarter");
            harmony.Patch(AccessTools.Method(typeof(BotMemory), nameof(BotMemory.AddEnemyInfo)), prefix: new HarmonyMethod(typeof(Quarter), nameof(BeforeAddEnemy)));
            harmony.Patch(AccessTools.PropertySetter(typeof(BotMemory), nameof(BotMemory.GoalEnemy)), prefix: new HarmonyMethod(typeof(Quarter), nameof(BeforeGoalEnemy)));
            _patched = true;
        }
        catch (Exception e)
        {
            _broken = true;
            Plugin.Logger.LogError($"Quarter: could not be put in place, scavs won't surrender to other PMCs: {e}");
        }

        return _patched;
    }

    /// <summary>The two groups forget each other.</summary>
    public static void Give(BotsGroup one, BotsGroup other)
    {
        Spare(one, other);
        Spare(other, one);
    }

    public static void End(BotsGroup one, BotsGroup other)
    {
        foreach (var bot in Of(other))
        {
            Spared.Remove((one.Pointer, bot.ProfileId));
        }

        foreach (var bot in Of(one))
        {
            Spared.Remove((other.Pointer, bot.ProfileId));
        }
    }

    public static void Clear() => Spared.Clear();

    private static void Spare(BotsGroup group, BotsGroup people)
    {
        foreach (var person in Of(people))
        {
            Spared.Add((group.Pointer, person.ProfileId));
            foreach (var bot in Of(group))
            {
                MateSquad.Forget(bot, person.GetPlayer);
            }
        }
    }

    private static List<BotOwner> Of(BotsGroup group)
    {
        var members = new List<BotOwner>();
        for (var i = 0; i < group.MembersCount; i++)
        {
            if (group.Member(i)?.TryCast<BotOwner>() is { IsDead: false } bot)
            {
                members.Add(bot);
            }
        }

        return members;
    }

    private static bool Spares(BotMemory memory, IPlayer? enemy) =>
        enemy != null && memory._owner?.BotsGroup is { } group && Spared.Contains((group.Pointer, enemy.ProfileId));

    /// <summary>For every bot, often: with nobody spared it costs one comparison.</summary>
    private static bool BeforeAddEnemy(BotMemory __instance, IPlayer enemy)
    {
        try
        {
            return Spared.Count == 0 || !Spares(__instance, enemy);
        }
        catch (Exception e)
        {
            Tell(e);
            return true;
        }
    }

    private static bool BeforeGoalEnemy(BotMemory __instance, EnemyInfo value)
    {
        try
        {
            return Spared.Count == 0 || value == null || !Spares(__instance, value.Person);
        }
        catch (Exception e)
        {
            Tell(e);
            return true;
        }
    }

    private static void Tell(Exception e)
    {
        if (Time.time >= _nextNews)
        {
            _nextNews = Time.time + 5f;
            Plugin.Logger.LogError(e);
        }
    }
}
