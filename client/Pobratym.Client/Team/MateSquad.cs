using EFT;
using Pobratym.Client.Raid;
using Pobratym.Client.Talks;
using UnityEngine;
using UnityEngine.AI;
using Subtitles = Pobratym.Client.Raid.Subtitles;

namespace Pobratym.Client.Team;

/// <summary>The player's teammates in this raid: who they are, who they shoot at, and what they were told.</summary>
internal sealed class MateSquad
{
    private const string Reason = "Pobratym";
    private readonly GameWorld _world;
    private readonly Player _player;
    private readonly Action<Mate, Order> _done;
    private readonly List<Mate> _mates = [];
    private readonly HashSet<int> _spared = [];
    private readonly Dictionary<string, float> _reported = [];
    private SquadSpawner? _spawner;
    private MateInfo[] _infos = [];
    private float _nextTick;
    private bool _stopped;

    /// <summary>A scav has a squad of their own.</summary>
    private bool IsScavRaid => _player.Side == EPlayerSide.Savage;

    public MateSquad(GameWorld world, Player player, ServerLink server, Action<Mate, Order> done)
    {
        _world = world;
        _player = player;
        _done = done;
        if (Plugin.Settings.Teammates.Value)
        {
            Begin(server);
        }
    }

    /// <summary>Teammates who can hear an order, the closest first. They have a radio, so distance doesn't matter.</summary>
    public IReadOnlyList<Mate> Listening => _mates.Where(mate => mate.IsAwake).OrderBy(mate => mate.FromPlayer).ToArray();

    public bool AnyoneListening => _mates.Any(mate => mate.IsAwake);

    /// <summary>Null for whoever isn't an awake teammate.</summary>
    public Mate? Find(string profileId) => _mates.FirstOrDefault(mate => mate.IsAwake && mate.Bot.ProfileId == profileId);

    public void Stop()
    {
        _stopped = true;
        _spawner?.Stop();
    }

    public void Tick(IEnumerable<ScavGroup> scavs)
    {
        try
        {
            _spawner?.Tick();
        }
        catch (Exception e)
        {
            // It has given up by itself; whoever arrived stays
            Plugin.Logger.LogError(e);
            Subtitles.Problem("I compagni non sono riusciti a entrare in raid. I dettagli sono nel log.");
        }

        if (_mates.Count == 0 || Time.time < _nextTick)
        {
            return;
        }

        _nextTick = Time.time + 0.3f;
        foreach (var mate in _mates.ToArray())
        {
            if (mate.IsGone)
            {
                _mates.Remove(mate);
                Subtitles.MateNews(mate.Info.Name, "caduto in combattimento");
                continue;
            }

            try
            {
                if (mate.Tick() is var done && done != Order.None)
                {
                    _done(mate, done);
                }
            }
            catch (Exception e)
            {
                // The game's brain keeps them alive without us
                Plugin.Logger.LogError($"{mate.Info.Name} no longer takes orders: {e}");
                _mates.Remove(mate);
            }
        }

        if (_spawner?.Group is { MembersCount: > 0 } group)
        {
            // Whoever is with someone who has been hit defends them
            if (_mates.Any(mate => mate.IsAwake && mate.WasHitWhileHolding))
            {
                _mates.ForEach(mate => mate.ReleaseFire());
            }

            StayFriends(group);
            RespectTruces(group, scavs);
            if (IsScavRaid)
            {
                LeaveScavsAlone(group);
            }

            DefendEachOther(group);
        }
    }

    /// <summary>Gives the ones who refuse. Only an order to hold fire or to shut up can be refused, by the hot-headed.</summary>
    public IReadOnlyList<Mate> Obey(Order order, IEnumerable<Mate> mates)
    {
        var point = order == Order.Go ? PointLookedAt() : default;
        return mates.Where(mate => !mate.Obey(order, point)).ToArray();
    }

    public static void SetHostility(BotsGroup group, Player who, BotHostilityStatus status) =>
        group.BotGroupHostility.UpdatePlayerHostilityCollection(who.Cast<IPlayer>(), new HostilityEvaluationResult(status, Reason));

    private async void Begin(ServerLink server)
    {
        try
        {
            var team = await server.TeamAsync(IsScavRaid, TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            MainThread.Run(() =>
            {
                if (_stopped)
                {
                    return;
                }

                if (!team.Ok)
                {
                    Subtitles.Problem(team.Error ?? "I compagni non sono disponibili.");
                }
                else if (team.Mates is { Length: > 0 } mates)
                {
                    _infos = mates;
                    _spawner = new SquadSpawner(_player, Arrived);
                }
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    private void Arrived(BotOwner bot)
    {
        var info = _infos.FirstOrDefault(info => info.Id == bot.ProfileId)
            ?? new MateInfo(bot.ProfileId, bot.Profile.Info.Nickname, "Assault", "Balanced", "im_nicola", "it", 50);
        _mates.Add(new Mate(bot, info, _mates.Count, _player));
        Plugin.Logger.LogInfo($"{info.Name} is in the raid");
    }

    // ---- Friends and enemies ----

    /// <summary>The game may turn them against the player again, for example after a stray bullet.</summary>
    private void StayFriends(BotsGroup group)
    {
        var hostility = group.BotGroupHostility;
        if (hostility.Allies?.ContainsKey(_player.Cast<IPlayer>()) == true && !group.IsEnemy(_player.Cast<IPlayer>()))
        {
            return;
        }

        if (hostility.InnerHostilityData?.EnemiesByHit is { } hits)
        {
            hits.Remove(_player.Id);
            hits.Remove(_player.RaidId);
        }

        SetHostility(group, _player, BotHostilityStatus.Ally);
        Forget(_player);
    }

    /// <summary>Scavs who made peace with the player are safe from the teammates too, and the other way round.</summary>
    private void RespectTruces(BotsGroup group, IEnumerable<ScavGroup> scavs)
    {
        foreach (var scav in scavs)
        {
            if (scav.Group.MembersCount == 0)
            {
                continue;
            }

            if (scav.HoldsFire)
            {
                _spared.Add(scav.Group.Id);
                foreach (var member in scav.Members)
                {
                    if (group.IsEnemy(member.GetPlayer.Cast<IPlayer>()))
                    {
                        SetHostility(group, member.GetPlayer, BotHostilityStatus.Neutral);
                        Forget(member.GetPlayer);
                    }
                }

                foreach (var mate in _mates)
                {
                    var player = mate.Bot.GetPlayer;
                    if (scav.Group.IsEnemy(player.Cast<IPlayer>()))
                    {
                        SetHostility(scav.Group, player, BotHostilityStatus.Neutral);
                        foreach (var member in scav.Members)
                        {
                            Forget(member, player);
                        }
                    }
                }
            }
            else if (_spared.Remove(scav.Group.Id) && scav.Group.IsEnemy(_player.Cast<IPlayer>()))
            {
                foreach (var member in scav.Members)
                {
                    SetHostility(group, member.GetPlayer, BotHostilityStatus.Enemy);
                }

                foreach (var mate in _mates)
                {
                    SetHostility(scav.Group, mate.Bot.GetPlayer, BotHostilityStatus.Enemy);
                }
            }
        }
    }

    /// <summary>
    /// In a raid as a scav the others are not enemies, as long as they have nothing against the player or the team.
    /// Whoever attacks is another matter: <see cref="DefendEachOther"/>.
    /// </summary>
    private void LeaveScavsAlone(BotsGroup group)
    {
        var players = _world.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotsGroup is not { } theirs || theirs.Id == group.Id
                || Characters.KindOf(bot.Profile.Info.Settings.Role.ToString()) != Kind.Scav || !group.IsEnemy(bot.GetPlayer.Cast<IPlayer>())
                || theirs.IsEnemy(_player.Cast<IPlayer>()) || _mates.Any(mate => theirs.IsEnemy(mate.Bot.GetPlayer.Cast<IPlayer>())))
            {
                continue;
            }

            SetHostility(group, bot.GetPlayer, BotHostilityStatus.Neutral);
            Forget(bot.GetPlayer);
        }
    }

    /// <summary>Whoever is after the player or one of them is everyone's enemy, even if nobody else has seen them.</summary>
    private void DefendEachOther(BotsGroup group)
    {
        var friends = _mates.Select(mate => mate.Bot.ProfileId).Append(_player.ProfileId).ToHashSet();
        var players = _world.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active || friends.Contains(bot.ProfileId)
                || bot.BotsGroup == null || _spared.Contains(bot.BotsGroup.Id)
                || bot.Memory?.GoalEnemy is not { IsVisible: true, Person: { } target } || !friends.Contains(target.ProfileId)
                || Time.time < _reported.GetValueOrDefault(bot.ProfileId))
            {
                continue;
            }

            _reported[bot.ProfileId] = Time.time + 3f;
            var reporter = _mates.Where(mate => mate.IsAwake).MinBy(mate => Vector3.Distance(mate.Bot.Position, bot.Position));
            if (reporter == null)
            {
                return;
            }

            var enemy = bot.GetPlayer.Cast<IPlayer>();
            if (!group.IsEnemy(enemy))
            {
                SetHostility(group, bot.GetPlayer, BotHostilityStatus.Enemy);
            }

            group.ReportAboutEnemy(enemy, EEnemyPartVisibleType.Sence, reporter.Bot);
        }
    }

    private void Forget(Player who)
    {
        foreach (var mate in _mates.Where(mate => mate.IsAwake))
        {
            Forget(mate.Bot, who);
        }
    }

    private static void Forget(BotOwner bot, Player who)
    {
        if (bot.Memory == null)
        {
            return;
        }

        if (bot.Memory.GoalEnemy?.Person?.ProfileId == who.ProfileId)
        {
            bot.Memory.GoalEnemy = null;
            bot.ShootData?.EndShoot();
        }

        bot.Memory.DeleteInfoAboutEnemy(who.Cast<IPlayer>());
    }

    /// <summary>The place on the ground that the player is looking at.</summary>
    private Vector3 PointLookedAt()
    {
        var eyes = _player.PlayerBones.Head.Original.position;
        var solid = LayerMask.GetMask("Terrain", "HighPolyCollider", "LowPolyCollider");
        var point = Physics.Raycast(eyes + _player.LookDirection * 0.5f, _player.LookDirection, out var seen, 150f, solid)
            // A little before the wall they are looking at
            ? seen.point - _player.LookDirection * 0.5f
            : _player.Position + _player.LookDirection * 40f;
        return NavMesh.SamplePosition(point, out var ground, 6f, NavMesh.AllAreas) ? ground.position : point;
    }
}
