using EFT;
using HarmonyLib;
using Pobratym.Client.Team;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>
/// Whoever talks with the player looks at them. The game's brain chooses where a bot looks again at every step, so it isn't
/// enough to say it now and then: they stood with their backs turned. The direction is given right before the game uses it.
/// </summary>
internal static class Gaze
{
    private static readonly Dictionary<IntPtr, (BotOwner Bot, float Until)> Turned = [];
    private static Player? _player;
    private static bool _patched;
    private static bool _told;

    public static void Begin(Player player)
    {
        End();
        _player = player;
        if (_patched)
        {
            return;
        }

        _patched = true;
        try
        {
            new Harmony("pobratym.gaze").Patch(
                AccessTools.Method(typeof(BotSteering), nameof(BotSteering.ManualFixedUpdate)) ?? throw new MissingMethodException(nameof(BotSteering.ManualFixedUpdate)),
                prefix: new HarmonyMethod(typeof(Gaze), nameof(BeforeSteering)));
            Plugin.Logger.LogInfo("Gaze: in place");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Gaze: could not be put in place, who talks may look elsewhere: {e}");
        }
    }

    public static void End()
    {
        Turned.Clear();
        _player = null;
        _told = false;
    }

    /// <summary>They look at the player for that long, unless they see an enemy.</summary>
    public static void Face(BotOwner bot, float seconds)
    {
        if (_player == null || bot == null || bot.IsDead || bot.Steering is not { } steering)
        {
            return;
        }

        var until = Time.time + seconds;
        if (!Turned.TryGetValue(steering.Pointer, out var known) || known.Until < until)
        {
            Turned[steering.Pointer] = (bot, until);
        }

        steering.LookToPoint(Eyes());
    }

    public static void Drop(BotOwner bot)
    {
        if (bot != null && bot.Steering is { } steering)
        {
            Turned.Remove(steering.Pointer);
        }
    }

    private static Vector3 Eyes() => _player!.Position + Vector3.up * 1.5f;

    /// <summary>For every bot at every step: for the others it only looks in a table.</summary>
    private static void BeforeSteering(BotSteering __instance)
    {
        if (Turned.Count == 0 || !Turned.TryGetValue(__instance.Pointer, out var turned))
        {
            return;
        }

        try
        {
            if (_player == null || Time.time >= turned.Until)
            {
                Turned.Remove(__instance.Pointer);
            }
            else if (turned.Bot.Memory?.GoalEnemy is not { IsVisible: true })
            {
                __instance.LookToPoint(Eyes());
                if (!_told)
                {
                    _told = true;
                    Plugin.Logger.LogInfo($"Gaze: {turned.Bot.Profile.Info.Nickname} turns to the player");
                }
            }
        }
        catch (Exception e)
        {
            Turned.Remove(__instance.Pointer);
            Minds.Tell(e);
        }
    }
}
