using EFT.Communications;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Shows who said what in the game's own notification area.</summary>
internal static class Subtitles
{
    private static readonly Color PlayerColor = new(0.75f, 0.85f, 1f);
    private static readonly Color ScavColor = new(1f, 0.9f, 0.65f);
    private static readonly Color MateColor = new(0.7f, 0.95f, 0.7f);

    private static float _nextOverheard;

    public static void Player(string text) => Dialogue("Tu: " + text, ENotificationIconType.Default, PlayerColor);

    public static void Scav(string name, string text) => Dialogue($"{name}: {text}", ENotificationIconType.Friend, ScavColor);

    /// <summary>What a character said by themselves in another language. In a fight they all shout: a few are enough.</summary>
    public static void Overheard(string? mate, string text)
    {
        if (Time.unscaledTime < _nextOverheard)
        {
            return;
        }

        _nextOverheard = Time.unscaledTime + 2.5f;
        // The name of someone unseen would give them away
        Dialogue($"{mate ?? "Qualcuno"}: {text}", ENotificationIconType.Default, mate == null ? ScavColor : MateColor);
    }

    public static void Note(string text) => Show(text, ENotificationIconType.Note, Color.white);

    public static void MateNews(string name, string text) => Show($"{name}: {text}", ENotificationIconType.Friend, MateColor);

    public static void Mate(string name, string text) => Dialogue($"{name}: {text}", ENotificationIconType.Friend, MateColor);

    public static void Problem(string text) => Show("Pobratym: " + text, ENotificationIconType.Alert, Color.white);

    private static void Dialogue(string text, ENotificationIconType icon, Color color)
    {
        if (PanelSettings.Subtitles)
        {
            Show(text, icon, color);
        }
        else
        {
            Plugin.Logger.LogInfo(text);
        }
    }

    private static void Show(string text, ENotificationIconType icon, Color color)
    {
        Plugin.Logger.LogInfo(text);
        NotificationManager.DisplayMessageNotification(
            text.Replace('<', '‹').Replace('>', '›'), ENotificationDurationType.Long, icon, new Il2CppSystem.Nullable<Color>(color), true);
    }
}
