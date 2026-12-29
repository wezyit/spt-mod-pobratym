using UnityEngine;

namespace Pobratym.Client;

/// <summary>The settings that the player changes in the control panel. The server passes them on, also during a raid.</summary>
internal static class PanelSettings
{
    private const float Pause = 5f;
    private static readonly ServerLink Server = new();
    private static RaidSettings _latest = new("K", "J", true);
    private static float _next;
    private static bool _asking;

    public static KeyCode RadioKey { get; private set; } = KeyCode.K;
    public static KeyCode TalkKey { get; private set; } = KeyCode.J;
    public static bool MuteGameVoices => _latest.MuteGameVoices;

    public static void Tick()
    {
        if (_asking || Time.unscaledTime < _next)
        {
            return;
        }

        _asking = true;
        Ask();
    }

    private static async void Ask()
    {
        var settings = await Server.SettingsAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
        MainThread.Run(() =>
        {
            _asking = false;
            _next = Time.unscaledTime + Pause;
            // No answer: keep the last ones
            if (settings == null || settings == _latest)
            {
                return;
            }

            _latest = settings;
            RadioKey = Read(settings.RadioKey);
            TalkKey = Read(settings.TalkKey);
            Plugin.Logger.LogInfo($"Keys from the panel: radio {RadioKey}, aloud {TalkKey}; game voices {(MuteGameVoices ? "replaced" : "kept")}");
        });
    }

    private static KeyCode Read(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return KeyCode.None;
        }

        if (Enum.TryParse<KeyCode>(name.Trim(), true, out var key) && Enum.IsDefined(key))
        {
            return key;
        }

        Plugin.Logger.LogWarning($"Unknown key in the panel settings: {name}");
        return KeyCode.None;
    }
}
