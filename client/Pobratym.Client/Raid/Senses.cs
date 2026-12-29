using EFT;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>
/// Keeps one broken bot from stopping all the others. A bot looks out of the muzzle of its weapon; when that weapon no longer
/// exists, as when a scav who surrendered has thrown it away and someone picks it up, the game fails while it makes the bots
/// look, at every frame, and none of them sees or moves again. In the raid of 0.20.0 it happened 21,376 times, until the end.
/// </summary>
internal sealed class Senses(GameWorld world)
{
    private readonly Dictionary<string, BotOwner> _bots = [];
    private float _nextLook;
    private float _nextNews;

    /// <summary>At every frame, before anything else.</summary>
    public void Tick()
    {
        try
        {
            if (Time.time >= _nextLook)
            {
                _nextLook = Time.time + 1f;
                var players = world.AllAlivePlayersList;
                for (var i = 0; i < players.Count; i++)
                {
                    // Kept after they die: a dead one can be the broken one
                    if (players[i]?.AIData?.BotOwner is { LookSensor: not null } bot)
                    {
                        _bots[bot.ProfileId] = bot;
                    }
                }
            }

            foreach (var (id, bot) in _bots)
            {
                if (bot.LookSensor is { } eyes && (!IsWhole(eyes._weaponRootTransform) || !IsWhole(eyes._ownerTransform)) && !Mend(bot, eyes))
                {
                    _bots.Remove(id);
                    return;
                }
            }
        }
        catch (Exception e)
        {
            if (Time.time >= _nextNews)
            {
                _nextNews = Time.time + 5f;
                Plugin.Logger.LogError(e);
            }
        }
    }

    /// <summary>From their body instead of from their weapon.</summary>
    public static void LookFromBody(BotOwner bot)
    {
        if (bot.LookSensor is { } eyes && BodyOf(bot) is { } body)
        {
            eyes._weaponRootTransform = body;
        }
    }

    /// <summary>Returns false when nothing is left to look from: then the game no longer asks them to.</summary>
    private static bool Mend(BotOwner bot, LookSensor eyes)
    {
        // The engine's own "null" also means destroyed
        if (bot != null && !bot.IsDead && IsWhole(eyes._ownerTransform) && BodyOf(bot) is { } body)
        {
            eyes._weaponRootTransform = body;
            Plugin.Logger.LogInfo($"Senses: the weapon {bot.Profile.Nickname} was looking from is gone, now they look from their body");
            return true;
        }

        eyes._taskManager?.UnregisterRegularTask(eyes.Cast<IAITaskUpdatable>());
        Plugin.Logger.LogInfo("Senses: someone who is no longer there was still looking, and has been taken off");
        return false;
    }

    private static BifacialTransform? BodyOf(BotOwner bot) => bot.GetPlayer is { } player
        ? new[] { player.PlayerBones?.Ribcage, player.PlayerBones?.Head, bot.Transform }.FirstOrDefault(IsWhole)
        : null;

    private static bool IsWhole(BifacialTransform? part) => part != null && (part.UseImitation || part.Original != null);
}
