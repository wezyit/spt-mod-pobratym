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
    private static readonly Dictionary<IntPtr, Look> Turned = [];
    private static Player? _player;
    private static bool _patched;
    private static bool _warned;
    private static float _reached;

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
                // ManualFixedUpdate, used until 0.20, is empty in the game and is never reached. This one does the turning
                AccessTools.Method(typeof(BotSteering), nameof(BotSteering.Steering)) ?? throw new MissingMethodException(nameof(BotSteering.Steering)),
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
        _warned = false;
        _reached = float.NegativeInfinity;
    }

    /// <summary>They look at the player for that long, unless they see an enemy.</summary>
    /// <param name="at">At someone else instead.</param>
    public static void Face(BotOwner bot, float seconds, Player? at = null)
    {
        if (_player == null || bot == null || bot.IsDead || bot.Steering is not { } steering)
        {
            return;
        }

        var until = Time.time + seconds;
        if (!Turned.TryGetValue(steering.Pointer, out var known))
        {
            Turned[steering.Pointer] = known = new Look(bot, Time.time);
        }

        known.Until = Math.Max(known.Until, until);
        known.At = at ?? _player;
        if (!_warned && Time.time - known.Since > 2f && Time.time - _reached > 2f)
        {
            _warned = true;
            Plugin.Logger.LogWarning("Gaze: the game never asks before turning them, so who talks may look elsewhere");
        }

        steering.LookToPoint(Eyes(known.At));
    }

    /// <summary>The same for a prisoner, whose brain is off: nobody else does the turning.</summary>
    public static void Turn(BotOwner bot, Player? at = null)
    {
        Face(bot, 0.5f, at);
        if (_player != null && bot.Steering is { } steering)
        {
            steering.Steering();
        }
    }

    public static void Drop(BotOwner bot)
    {
        if (bot != null && bot.Steering is { } steering)
        {
            Turned.Remove(steering.Pointer);
        }
    }

    private sealed class Look(BotOwner bot, float since)
    {
        public BotOwner Bot => bot;
        public float Since => since;
        public float Until { get; set; }
        public bool Told { get; set; }
        public Player? At { get; set; }
    }

    private static Vector3 Eyes(Player? who) => (who != null ? who : _player!).Position + Vector3.up * 1.5f;

    /// <summary>For every bot at every step: for the others it only looks in a table.</summary>
    private static void BeforeSteering(BotSteering __instance)
    {
        if (Turned.Count == 0 || !Turned.TryGetValue(__instance.Pointer, out var turned))
        {
            return;
        }

        _reached = Time.time;
        try
        {
            if (_player == null || Time.time >= turned.Until)
            {
                Turned.Remove(__instance.Pointer);
            }
            else if (turned.Bot.Memory?.GoalEnemy is not { IsVisible: true })
            {
                __instance.LookToPoint(Eyes(turned.At));
                if (!turned.Told && turned.At?.ProfileId == _player.ProfileId && Time.time - turned.Since > 1.5f)
                {
                    turned.Told = true;
                    var off = Vector3.Angle(Vector3.ProjectOnPlane(turned.Bot.GetPlayer.LookDirection, Vector3.up), Vector3.ProjectOnPlane(_player.Position - turned.Bot.Position, Vector3.up));
                    Plugin.Logger.LogInfo($"Gaze: {turned.Bot.Profile.Info.Nickname} has turned to the player, {off:0} degrees off");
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
