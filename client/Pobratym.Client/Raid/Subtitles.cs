using EFT.Communications;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Shows who said what in the game's own notification area.</summary>
internal static class Subtitles
{
    private static readonly Color PlayerColor = new(0.75f, 0.85f, 1f);
    private static readonly Color ScavColor = new(1f, 0.9f, 0.65f);

    public static void Player(string text) => Show("Tu: " + text, ENotificationIconType.Default, PlayerColor);

    public static void Scav(string name, string text) => Show($"{name}: {text}", ENotificationIconType.Friend, ScavColor);

    public static void Problem(string text) => Show("Pobratym: " + text, ENotificationIconType.Alert, Color.white);

    private static void Show(string text, ENotificationIconType icon, Color color)
    {
        Plugin.Logger.LogInfo(text);
        NotificationManager.DisplayMessageNotification(
            text.Replace('<', '‹').Replace('>', '›'), ENotificationDurationType.Long, icon, new Il2CppSystem.Nullable<Color>(color), true);
    }
}
