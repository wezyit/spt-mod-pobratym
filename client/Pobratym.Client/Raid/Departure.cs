using EFT;
using HarmonyLib;

namespace Pobratym.Client.Raid;

/// <summary>The moment the player's raid ends, and how: a little later the game has already taken the teammates away.</summary>
internal static class Departure
{
    private static bool _placed;

    public static Action<ExitStatus>? Ended { get; set; }

    public static void Begin()
    {
        if (_placed)
        {
            return;
        }

        _placed = true;
        try
        {
            new Harmony("pobratym.departure").Patch(
                AccessTools.Method(typeof(LocalGame), nameof(LocalGame.Stop), [typeof(string), typeof(ExitStatus), typeof(string), typeof(float)]) ?? throw new MissingMethodException(nameof(LocalGame.Stop)),
                prefix: new HarmonyMethod(typeof(Departure), nameof(BeforeStop)));
            Plugin.Logger.LogInfo("Departure: in place");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Departure: could not be put in place, nobody will be counted at the exit: {e}");
        }
    }

    private static void BeforeStop(ExitStatus exitStatus)
    {
        try
        {
            Ended?.Invoke(exitStatus);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }
}
