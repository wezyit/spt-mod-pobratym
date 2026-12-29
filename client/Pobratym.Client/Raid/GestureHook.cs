using EFT;
using HarmonyLib;
using Pobratym.Client.Team;

namespace Pobratym.Client.Raid;

/// <summary>
/// The player's gestures, read where the game makes them. Its own event for bots has never reported one in four raids,
/// so it can't be the only way. The same gesture may arrive more than once: <see cref="RaidSession.Show"/> takes the first.
/// </summary>
internal static class GestureHook
{
    private static bool _patched;

    /// <summary>The gesture, and where it was seen.</summary>
    public static Action<EInteraction, string>? Seen { get; set; }

    public static void Begin()
    {
        if (_patched)
        {
            return;
        }

        _patched = true;
        var harmony = new Harmony("pobratym.gestures");
        Put(harmony, typeof(Player), nameof(Player.ShowGesture), nameof(BeforeGesture));
        Put(harmony, typeof(Player), nameof(Player.SetInteractInHands), nameof(BeforeHands));
        Put(harmony, typeof(GamePlayerOwner), nameof(GamePlayerOwner.PlayPhraseOrGesture), nameof(BeforeMenu));
    }

    private static void Put(Harmony harmony, Type type, string method, string prefix)
    {
        try
        {
            harmony.Patch(AccessTools.Method(type, method) ?? throw new MissingMethodException(method), prefix: new HarmonyMethod(typeof(GestureHook), prefix));
            Plugin.Logger.LogInfo($"Gestures: {method} in place");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Gestures: {method} could not be put in place: {e}");
        }
    }

    private static void BeforeGesture(Player __instance, EInteraction __0) => Tell(__instance, __0, "gesture");

    private static void BeforeHands(Player __instance, EInteraction __0) => Tell(__instance, __0, "hands");

    /// <summary>Only for the log: it tells whether the player has chosen something from the game's menu at all.</summary>
    private static void BeforeMenu(int __0)
    {
        if (Seen != null)
        {
            Plugin.Logger.LogInfo($"The player chooses number {__0} from the game's menu of phrases and gestures");
        }
    }

    private static void Tell(Player who, EInteraction gesture, string where)
    {
        try
        {
            if (Seen is { } seen && who != null && who.IsYourPlayer)
            {
                seen(gesture, where);
            }
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }
    }
}
