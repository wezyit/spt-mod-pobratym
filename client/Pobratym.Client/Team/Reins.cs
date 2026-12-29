using EFT;
using HarmonyLib;

namespace Pobratym.Client.Team;

/// <summary>
/// Holds back the game's own brain of a teammate while they carry out an order of the player. Otherwise that brain, which
/// knows nothing of orders, takes them on patrol or to search a body in the middle of a "follow me".
/// Only the choice of what to do next is stopped: legs, eyes, ears and health go on. It is only for when our layer can't be in that brain: see <see cref="Minds"/>.
/// </summary>
internal static class Reins
{
    private static readonly Dictionary<IntPtr, Mate> Held = [];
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

    public static void Clear() => Held.Clear();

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
