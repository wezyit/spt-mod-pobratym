using EFT;
using Pobratym.Client.Raid;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>Who falls, by whose hand, and who of the team saw it.</summary>
internal sealed partial class MateSquad
{
    /// <summary>Seconds after having an enemy in sight during which a teammate has seen them fall, even behind something.</summary>
    private const float JustSeen = 1f;

    private readonly Dictionary<string, Living> _living = [];

    /// <summary>A stranger who was alive at the last look.</summary>
    private sealed class Living(Player body)
    {
        public Player Body => body;
        /// <summary>In a truce, or a prisoner, at the last look.</summary>
        public bool Spared { get; set; }
        /// <summary>By teammate: when they last had them in sight as an enemy.</summary>
        public Dictionary<string, float> SeenAt { get; } = [];
    }

    /// <summary>
    /// An enemy killed by the player or by a teammate: their profile, the teammate who did it (null for the player), and the
    /// teammates who saw it, the closest to the player first.
    /// </summary>
    public Action<string, Mate?, IReadOnlyList<Mate>>? Downed { get; set; }

    /// <summary>
    /// Whether the team knows of an enemy who is still alive: in sight or lost less than a minute ago, or who fired at the team.
    /// </summary>
    public bool InTrouble => _mates.Any(mate => mate.IsAwake && (mate.Fighting || mate.Bot.Memory.GoalEnemy is { Person: { } } enemy
            && (enemy.IsVisible || (enemy.HaveSeenPersonal && Time.time - enemy.PersonalLastSeenTime < 60f))))
        || Strangers().Any(bot => !IsSpared(bot) && _attackers.TryGetValue(bot.ProfileId, out var at) && Time.time - at < 60f);

    private void WatchTheFallen()
    {
        foreach (var (id, one) in _living.ToArray())
        {
            if (one.Body != null && one.Body.HealthController is { IsAlive: true })
            {
                continue;
            }

            _living.Remove(id);
            if (one.Body != null && !one.Spared)
            {
                TellWhoFell(id, one);
            }
        }

        foreach (var bot in Strangers())
        {
            if (!_living.TryGetValue(bot.ProfileId, out var one))
            {
                one = _living[bot.ProfileId] = new Living(bot.GetPlayer);
            }

            one.Spared = IsSpared(bot);
        }

        foreach (var mate in _mates)
        {
            if (mate.IsAwake && mate.Bot.Memory.GoalEnemy is { IsVisible: true, Person: { } person } && _living.TryGetValue(person.ProfileId, out var one))
            {
                one.SeenAt[mate.Bot.ProfileId] = Time.time;
            }
        }
    }

    private void TellWhoFell(string id, Living one)
    {
        // Bled to death, or killed by others: nobody of the team has anything to announce about the latter
        if (one.Body.LastAggressor is not { } killer || !IsFriend(killer.ProfileId))
        {
            return;
        }

        var body = one.Body.Cast<IPlayer>();
        var witnesses = Listening.Where(mate => (one.SeenAt.TryGetValue(mate.Bot.ProfileId, out var at) && Time.time - at < JustSeen) || Eyes.Sees(mate, body)).ToArray();
        Plugin.Logger.LogInfo($"{one.Body.Profile.Nickname} falls, by {killer.Profile.Nickname}. "
            + (witnesses.Length == 0 ? "No teammate saw it" : $"Seen by {string.Join(", ", witnesses.Select(mate => mate.Info.Name))}"));
        Downed?.Invoke(id, Find(killer.ProfileId), witnesses);
    }
}
