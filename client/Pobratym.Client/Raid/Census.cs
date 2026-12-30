using EFT;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>
/// Writes in the log, once a minute, who is in the raid besides the team and how far the nearest of each kind is.
/// Without it nobody can tell an empty raid from a large map where the player met no one.
/// </summary>
internal sealed class Census(GameWorld world, Func<string, bool> isMate)
{
    private readonly HashSet<string> _seen = [];
    // The first groups come in over the first seconds
    private float _next = Time.time + 30f;

    public void Tick()
    {
        if (Time.time < _next)
        {
            return;
        }

        _next = Time.time + 60f;
        try
        {
            if (world.MainPlayer is not { } player || player == null)
            {
                return;
            }

            var kinds = new SortedDictionary<string, (int Count, float Nearest)>(StringComparer.Ordinal);
            var players = world.AllAlivePlayersList;
            for (var i = 0; i < players.Count; i++)
            {
                if (players[i] is not { } other || other == null || other.AIData?.BotOwner is not { } bot || isMate(bot.ProfileId))
                {
                    continue;
                }

                _seen.Add(bot.ProfileId);
                var role = bot.Profile.Info.Settings.Role.ToString();
                var away = Vector3.Distance(other.Position, player.Position);
                var (count, nearest) = kinds.GetValueOrDefault(role, (0, float.MaxValue));
                kinds[role] = (count + 1, Mathf.Min(nearest, away));
            }

            Plugin.Logger.LogInfo($"In the raid besides the team, now {kinds.Values.Sum(kind => kind.Count)}, {_seen.Count} different ones so far: "
                + (kinds.Count == 0 ? "nobody" : string.Join(", ", kinds.Select(kind => $"{kind.Key} {kind.Value.Count} (nearest {kind.Value.Nearest:0} m)"))));
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }
}
