using EFT;
using EFT.InputSystem;
using HarmonyLib;
using UnityEngine;

namespace Pobratym.Client.Map;

/// <summary>
/// M opens the map, and is also the game's own key for the tape recorder. The recorder stays still when its command comes from the key of
/// the map; whoever gives it another key in the game's settings can use both.
/// </summary>
internal static class GameKey
{
    private static bool _patched;
    private static bool _told;

    public static void Begin()
    {
        if (_patched)
        {
            return;
        }

        _patched = true;
        try
        {
            new Harmony("pobratym.map").Patch(
                AccessTools.Method(typeof(RecorderInputTranslator), nameof(RecorderInputTranslator.TranslateCommand)) ?? throw new MissingMethodException(nameof(RecorderInputTranslator.TranslateCommand)),
                prefix: new HarmonyMethod(typeof(GameKey), nameof(BeforeCommand)));
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The key of the map may also open the tape recorder: {e}");
        }
    }

    private static bool BeforeCommand(ECommand command, ref InputNode.ETranslateResult __result)
    {
        var key = PanelSettings.MapKey;
        if (command != ECommand.Recorder || !PanelSettings.Enabled || key == KeyCode.None || !(Input.GetKey(key) || Input.GetKeyUp(key)))
        {
            return true;
        }

        if (!_told)
        {
            _told = true;
            Plugin.Logger.LogInfo($"{key} is for the map: the game's tape recorder doesn't get it");
        }

        __result = InputNode.ETranslateResult.Ignore;
        return false;
    }
}
