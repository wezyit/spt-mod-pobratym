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
    // One for all: four people don't have to shout for the same enemy
    private readonly ContactCalls _contacts = new();
    private SquadSpawner? _spawner;
    private MateInfo[] _infos = [];
    private float _nextTick;
    private float _nextNews;
    private bool _stopped;
    private float _attackedUntil;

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
        Loyalty.End();
        Minds.Clear();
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

        // At every frame: an instant as enemies is enough for them to aim at the player
        if (_mates.Count > 0 && _spawner?.Group is { MembersCount: > 0 } friends)
        {
            try
            {
                StayFriends(friends);
            }
            catch (Exception e) when (Time.time >= _nextNews)
            {
                _nextNews = Time.time + 5f;
                Plugin.Logger.LogError(e);
            }
            catch
            {
                // Already in the log a moment ago
            }
        }

        if (_mates.Count == 0 || Time.time < _nextTick)
        {
            return;
        }

        _nextTick = Time.time + 0.3f;
        BrainLayer.Tick();
        if (_player.HandsController?.TryCast<Player.FirearmController>() is { IsTriggerPressed: true })
        {
            // Where the player shoots, the team shoots
            _attackedUntil = Time.time + 30f;
        }

        _mates.ForEach(mate => mate.Attacked = Time.time < _attackedUntil);
        for (var i = 1; i < _mates.Count; i++)
        {
            // Only the later one moves, or they would both step aside to the same spot
            _mates[i].Crowded = !_mates[i].IsGone && _mates.Take(i).Any(other => !other.IsGone && Vector3.Distance(other.Bot.Position, _mates[i].Bot.Position) < 1.8f);
        }

        foreach (var mate in _mates.ToArray())
        {
            if (mate.IsGone)
            {
                _mates.Remove(mate);
                Minds.Remove(mate);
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
                Minds.Remove(mate);
            }
        }

        if (_spawner?.Group is { MembersCount: > 0 } group)
        {
            // Whoever is with someone who has been hit defends them
            if (_mates.Any(mate => mate.IsAwake && mate.WasHitWhileHolding))
            {
                _mates.ForEach(mate => mate.ReleaseFire());
            }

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

    /// <summary>
    /// Changes how the game judges people of one side when it looks at them again: by default, with the server's settings, and with which chance.
    /// Other bots are judged by their role.
    /// </summary>
    /// <returns>How it was before; null when the game has no rules for this group.</returns>
    public static (EWarnBehaviour, EWarnBehaviour, int)? SetRule(BotsGroup group, EPlayerSide side, (EWarnBehaviour Default, EWarnBehaviour Backend, int Chance) rule)
    {
        if (group.BotGroupHostility.InnerHostilityData is not { } rules)
        {
            return null;
        }

        (EWarnBehaviour, EWarnBehaviour, int) before;
        switch (side)
        {
            case EPlayerSide.Usec:
                before = (rules._DefaultUsecBehaviour_k__BackingField, rules._BackendUsecBehaviour_k__BackingField, rules._UsecEnemyChance_k__BackingField);
                rules._DefaultUsecBehaviour_k__BackingField = rule.Default;
                rules._BackendUsecBehaviour_k__BackingField = rule.Backend;
                rules._UsecEnemyChance_k__BackingField = rule.Chance;
                break;
            case EPlayerSide.Bear:
                before = (rules._DefaultBearBehaviour_k__BackingField, rules._BackendBearBehaviour_k__BackingField, rules._BearEnemyChance_k__BackingField);
                rules._DefaultBearBehaviour_k__BackingField = rule.Default;
                rules._BackendBearBehaviour_k__BackingField = rule.Backend;
                rules._BearEnemyChance_k__BackingField = rule.Chance;
                break;
            default:
                before = (rules._DefaultSavageBehaviour_k__BackingField, rules._BackendSavageBehaviour_k__BackingField, rules._SavageEnemyChance_k__BackingField);
                rules._DefaultSavageBehaviour_k__BackingField = rule.Default;
                rules._BackendSavageBehaviour_k__BackingField = rule.Backend;
                rules._SavageEnemyChance_k__BackingField = rule.Chance;
                break;
        }

        return before;
    }

    /// <summary>
    /// Makes the player an ally of the group, and changes what the game decides from when it judges them again:
    /// by itself a PMC bot takes every player for an enemy, even of its own side.
    /// </summary>
    public static void Befriend(BotsGroup group, Player player)
    {
        SetRule(group, player.Side, (EWarnBehaviour.AlwaysFriends, EWarnBehaviour.AlwaysFriends, 0));
        if (group.BotGroupHostility.InnerHostilityData is { } rules)
        {
            // What the player may have done to them by mistake
            foreach (var id in new[] { player.Id, player.RaidId })
            {
                rules.EnemiesByHit?.Remove(id);
                rules.EnemiesByHitVsRF?.Remove(id);
                rules.EnemiesByFollowGetHit?.Remove(id);
                rules.EnemiesByWarn?.Remove(id);
                rules.BotKillersByWitness?.Remove(id);
            }
        }

        SetHostility(group, player, BotHostilityStatus.Ally);
    }

    /// <summary>Whether a phrase of the game suits someone. Only the teammates' cries of an enemy in sight are ever refused.</summary>
    public bool MayShout(Player who, string trigger)
    {
        if (!ContactCalls.IsContact(trigger) || Find(who.ProfileId) is not { } mate)
        {
            return true;
        }

        var enemy = mate.Bot.Memory.GoalEnemy?.Person;
        var isFriend = enemy != null && (enemy.ProfileId == _player.ProfileId || _mates.Any(other => other.Bot != null && other.Bot.ProfileId == enemy.ProfileId));
        var allowed = _contacts.Allows(isFriend ? null : enemy?.ProfileId, Time.time);
        var seen = enemy == null ? "nobody" : isFriend ? $"a friend, {enemy.Profile.Nickname}"
            : $"{enemy.Profile.Nickname} ({enemy.Profile.Info.Settings?.Role}), {Vector3.Distance(enemy.Position, who.Position):0} m away";
        Plugin.Logger.LogInfo($"{mate.Info.Name} calls a contact ({trigger}): {seen}{(allowed ? "" : ". Silenced")}");
        return allowed;
    }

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
                    // Before they arrive: the game looks for their enemies while it creates them
                    Loyalty.Begin(_player, mates.Select(mate => mate.Id));
                    Reins.Begin();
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
        var mate = new Mate(bot, info, _mates.Count, _player);
        _mates.Add(mate);
        Minds.Add(mate);
        Plugin.Logger.LogInfo($"{info.Name} is in the raid");
    }

    // ---- Friends and enemies ----

    /// <summary>The game may turn them against the player again, for example after a stray bullet.</summary>
    private void StayFriends(BotsGroup group)
    {
        var player = _player.Cast<IPlayer>();
        var isEnemy = group.IsEnemy(player);
        if (isEnemy || group.BotGroupHostility.Allies?.ContainsKey(player) != true)
        {
            Befriend(group, _player);
            Forget(_player);
            if (Time.time >= _nextNews)
            {
                _nextNews = Time.time + 5f;
                Plugin.Logger.LogInfo($"The game had made the player {(isEnemy ? "an enemy" : "a stranger")} of the teammates; now {(group.IsEnemy(player) ? "still an enemy" : "a friend")}");
            }
        }

        foreach (var mate in _mates)
        {
            // Someone may step into the line of a burst that has already begun
            if (mate.IsAwake && mate.Bot.ShootData is { Shooting: true } shots && Loyalty.Endangers(mate.Bot))
            {
                shots.EndShoot();
            }

            // One of them may still have the player in mind after the group has forgotten
            if (mate.IsAwake && (mate.Bot.EnemiesController?.IsEnemy(player) == true || mate.Bot.Memory.GoalEnemy?.Person?.ProfileId == _player.ProfileId))
            {
                Forget(mate.Bot, _player);
            }

            // Teammates of different sides, a BEAR and a USEC, are friends too
            if (!mate.IsGone && group.IsEnemy(mate.Bot.GetPlayer.Cast<IPlayer>()))
            {
                SetHostility(group, mate.Bot.GetPlayer, BotHostilityStatus.Ally);
                Forget(mate.Bot.GetPlayer);
            }
        }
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
                || bot.Memory?.GoalEnemy is not { IsVisible: true, Person: { } target } || !friends.Contains(target.ProfileId))
            {
                continue;
            }

            if (bot.ShootData is { Shooting: true })
            {
                _attackedUntil = Time.time + 30f;
            }

            if (Time.time < _reported.GetValueOrDefault(bot.ProfileId))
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

    public static void Forget(BotOwner bot, Player who)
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

        var person = who.Cast<IPlayer>();
        bot.Memory.DeleteInfoAboutEnemy(person);
        if (bot.EnemiesController is { } enemies && enemies.IsEnemy(person))
        {
            enemies.Remove(person);
        }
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
