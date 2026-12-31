using EFT;
using HarmonyLib;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>
/// Holds back the game's own brain of a teammate while they carry out an order of the player. Otherwise that brain, which
/// knows nothing of orders, takes them on patrol or to search a body in the middle of a "follow me".
/// Only the choice of what to do next is stopped: legs, eyes, ears and health go on. It is only for when our layer can't be in that brain: see <see cref="Minds"/>.
/// </summary>
internal static class Reins
{
    private static readonly Dictionary<IntPtr, Mate> Held = [];
    /// <summary>Strangers who are talking with the player, and until when.</summary>
    private static readonly Dictionary<IntPtr, float> Paused = [];
    private static bool _patched;

    public static void Begin()
    {
        if (_patched)
        {
            return;
        }

        _patched = true;
        var harmony = new Harmony("pobratym.reins");
        // The first calls the second, but the game's compiler may have put one inside the other
        Put(harmony, nameof(AICoreAgent<BotLogicDecision>.Update));
        Put(harmony, nameof(AICoreAgent<BotLogicDecision>.UpdateCore));
    }

    /// <summary>To be repeated: the game may give a bot a new brain.</summary>
    public static void Hold(Mate mate)
    {
        if (mate.Bot.Brain?.Agent is { } agent && agent.Pointer != IntPtr.Zero && Held.GetValueOrDefault(agent.Pointer) != mate)
        {
            Drop(mate);
            Held[agent.Pointer] = mate;
        }
    }

    public static void Drop(Mate mate)
    {
        foreach (var (brain, _) in Held.Where(held => held.Value == mate).ToArray())
        {
            Held.Remove(brain);
        }
    }

    public static void Clear()
    {
        Held.Clear();
        Paused.Clear();
    }

    /// <summary>For a moment, for someone who is not a teammate: it ends by itself.</summary>
    public static void Pause(BotOwner bot, float seconds)
    {
        if (bot.Brain?.Agent is { } agent && agent.Pointer != IntPtr.Zero)
        {
            Begin();
            Paused[agent.Pointer] = Time.time + seconds;
        }
    }

    public static void Resume(BotOwner bot)
    {
        if (bot.Brain?.Agent is { } agent)
        {
            Paused.Remove(agent.Pointer);
        }
    }

    private static void Put(Harmony harmony, string method)
    {
        try
        {
            harmony.Patch(AccessTools.Method(typeof(AICoreAgent<BotLogicDecision>), method) ?? throw new MissingMethodException(method),
                prefix: new HarmonyMethod(typeof(Reins), nameof(BeforeThinking)));
            Plugin.Logger.LogInfo($"Reins: {method} in place");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Reins: {method} could not be put in place, the game may lead teammates elsewhere: {e}");
        }
    }

    /// <summary>For every bot at every update, so it does nothing more than look in a table for the others.</summary>
    private static bool BeforeThinking(AICoreAgent<BotLogicDecision> __instance)
    {
        if (Paused.Count > 0 && Paused.TryGetValue(__instance.Pointer, out var until))
        {
            if (Time.time < until)
            {
                return false;
            }

            Paused.Remove(__instance.Pointer);
        }

        if (Held.Count == 0 || !Held.TryGetValue(__instance.Pointer, out var mate))
        {
            return true;
        }

        try
        {
            return !mate.HoldBrain();
        }
        catch (Exception e)
        {
            Minds.Tell(e);
            return true;
        }
    }
}
