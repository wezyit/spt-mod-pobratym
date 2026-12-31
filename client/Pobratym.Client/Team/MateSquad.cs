using EFT;
using Pobratym.Client.Raid;
using Pobratym.Client.Talks;
using UnityEngine;
using UnityEngine.AI;
using Subtitles = Pobratym.Client.Raid.Subtitles;

namespace Pobratym.Client.Team;

/// <summary>The player's teammates in this raid: who they are, who they shoot at, and what they were told.</summary>
internal sealed partial class MateSquad
{
    private const string Reason = "Pobratym";
    private readonly GameWorld _world;
    private readonly Player _player;
    private readonly Action<Mate, Order> _done;
    private readonly List<Mate> _mates = [];
    /// <summary>Everyone who came into the raid: the dead leave <see cref="_mates"/>.</summary>
    private readonly List<Mate> _everyone = [];
    private readonly HashSet<int> _spared = [];
    private readonly NoFirstShot _noFirstShot = new();
    private readonly Dictionary<string, float> _reported = [];
    // Where the team believes that an unseen attacker is: the same mistake for a while, or many guesses would add up to the truth
    private readonly Dictionary<string, (Vector3 Error, float Until)> _guesses = [];
    // Who we made an enemy of the team, by profile: the game no longer clears away the dead by itself
    private readonly Dictionary<string, Player> _enemies = [];
    // One for all: four people don't have to shout for the same enemy
    private readonly ContactCalls _contacts = new();
    private SquadSpawner? _spawner;
    private MateInfo[] _infos = [];
    private float _nextTick;
    private float _nextNews;
    private bool _stopped;
    private float _attackedUntil;
    // Who has fired at the team, and when they last did
    private readonly Dictionary<string, float> _attackers = [];
    // When each of them was last hit, and by how much they are hurt
    private readonly Dictionary<string, (float HitAt, float Health)> _wounds = [];
    private float _playerHealth;
    // The player is firing at this moment
    private bool _aimed;
    private float _nextEnemies;
    private float _nextReport;
    private bool _furious;
    /// <summary>Seconds after the last shot of a boss's people.</summary>
    private const float Fury = 30f;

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

    /// <summary>One of the team, also while they are still arriving and don't listen yet.</summary>
    public bool Has(string profileId) => _infos.Any(info => info.Id == profileId) || _everyone.Any(mate => mate.Info.Id == profileId);

    /// <summary>Someone of the team is dead; the closest of the others can say it. Not when it was the player.</summary>
    public Action<Mate, string>? Fell { get; set; }

    private void TellHowTheyFell(Mate mate)
    {
        try
        {
            var body = mate.Bot?.GetPlayer;
            var killer = body?.LastAggressor;
            Plugin.Logger.LogInfo($"{mate.Info.Name} has fallen, {(body == null ? "nobody knows how" : $"{body.LastDamageType}, last hit by {(killer == null ? "nobody known" : $"{killer.Profile?.Nickname} from {Vector3.Distance(killer.Position, body.Position):0} m")}")}. "
                + $"Before that: {mate.LastWord}");
            if (killer is not { IsYourPlayer: true } && Listening.FirstOrDefault() is { } witness)
            {
                Fell?.Invoke(witness, mate.Info.Name);
            }
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }
    }

    /// <summary>The player leaves the raid: who is with them, for the log and for the player.</summary>
    public (string Title, string Text)? Leave(ExitStatus how)
    {
        var team = _everyone.Select(mate => new Leaving(mate.Info.Name, mate.IsGone ? 0f : mate.FlatFromPlayer, mate.IsGone))
            .Concat(_infos.Where(info => _everyone.All(mate => mate.Info.Id != info.Id)).Select(info => new Leaving(info.Name, 0f, false, true))).ToArray();
        if (team.Length == 0)
        {
            return null;
        }

        var isOut = how is ExitStatus.Survived or ExitStatus.Runner or ExitStatus.Transit;
        Plugin.Logger.LogInfo($"The player's raid ends: {how}. " + string.Join(", ", team.Select((one, i) => one.Dead ? $"{one.Name} is dead" : one.Absent ? $"{one.Name} never arrived"
            : $"{one.Name} {one.Flat:0} m away, {_everyone[i].Bot.Position.y - _player.Position.y:0.0} m of height{(isOut ? Muster.GetsOut(one) ? ", gets out" : ", left behind" : "")}")));
        if (how == ExitStatus.Killed)
        {
            TellWhoKilledThePlayer();
        }

        return isOut ? Muster.Tell(team, PanelSettings.Language) : null;
    }

    private void TellWhoKilledThePlayer()
    {
        try
        {
            var killer = _player.LastAggressor;
            Plugin.Logger.LogInfo(killer == null ? $"The player was killed, {_player.LastDamageType}: the game names nobody"
                : $"The player was killed by {killer.Profile?.Nickname} ({killer.Profile?.Info?.Settings?.Role}), {(IsFriend(killer.ProfileId) ? "one of the team" : "not one of the team")}, {_player.LastDamageType} from {Vector3.Distance(killer.Position, _player.Position):0} m");
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }
    }

    public void Stop()
    {
        _stopped = true;
        if (_everyone.Count > 0)
        {
            // By now the game has already taken them away
            Plugin.Logger.LogInfo("At the end of the raid: " + string.Join(", ", _everyone.Select(mate => mate.LastWord)));
            Plugin.Logger.LogInfo("Shots in this raid: " + string.Join(", ", _everyone.Select(mate => $"{mate.Info.Name} {mate.Shots}")));
        }

        Eyes.End();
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
        _aimed = false;
        if (_player.HandsController?.TryCast<Player.FirearmController>() is { IsTriggerPressed: true })
        {
            // Where the player shoots, the team shoots
            _attackedUntil = Time.time + 30f;
            _aimed = true;
        }

        try
        {
            WatchPlayerHealth();
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }

        try
        {
            WatchPlayerBullets();
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }

        // Not when they have made peace in the meantime
        var furious = Strangers().Any(bot => IsBossCrew(bot) && !IsSpared(bot) && _attackers.TryGetValue(bot.ProfileId, out var at) && Time.time - at < Fury);
        if (furious != _furious)
        {
            _furious = furious;
            _nextDrill = 0f;
            Plugin.Logger.LogInfo(furious ? "A boss or their guards attack: the whole team goes all out" : "The boss's people no longer attack: back to normal");
        }

        _mates.Where(mate => !mate.IsGone).ToList().ForEach(mate => mate.Furious = furious);
        _mates.ForEach(mate => mate.Attacked = Time.time < _attackedUntil);
        for (var i = 1; i < _mates.Count; i++)
        {
            // Only the later one moves, or they would both step aside to the same spot
            _mates[i].Crowded = !_mates[i].IsGone && _mates.Take(i).Any(other => !other.IsGone && Vector3.Distance(other.Bot.Position, _mates[i].Bot.Position) < 1.8f);
        }

        try
        {
            WatchTheFallen();
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }

        var grenades = new List<Vector3>();
        try
        {
            grenades = GrenadeSense.Live(_world);
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }

        TakePlaces();
        FollowGuard();
        FollowJobs();
        foreach (var mate in _mates.ToArray())
        {
            if (mate.IsGone)
            {
                _mates.Remove(mate);
                Minds.Remove(mate);
                Subtitles.MateNews(mate.Info.Name, "caduto in combattimento");
                TellHowTheyFell(mate);
                continue;
            }

            try
            {
                var close = grenades.Where(one => mate.IsAwake && GrenadeSense.IsDanger(one, mate.Bot.Position)).OrderBy(one => Vector3.Distance(one, mate.Bot.Position)).ToArray();
                Vector3? nearest = null;
                if (close.Length > 0)
                {
                    nearest = close[0];
                }

                if (mate.Beware(nearest))
                {
                    Grenade?.Invoke(mate);
                }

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
            RespectTruces(group, scavs);
            FollowNoFirstShot(scavs);
            LeaveScavsAlone(group);
            try
            {
                if (_aimed)
                {
                    FollowPlayerAim(group);
                }

                DefendEachOther(group);
                AnswerHits(group);
                BuryEnemies(group);
                if (Time.time >= _nextEnemies)
                {
                    _nextEnemies = Time.time + 1f;
                    KnowTheirEnemies(group);
                }

                FollowDrill();
                TellAboutTheFight(group);
            }
            catch (Exception e)
            {
                // The rest of the raid goes on
                Minds.Tell(e);
            }
        }
    }

    /// <summary>Gives the ones who refuse. Only an order to hold fire or to shut up can be refused, by the hot-headed.</summary>
    public IReadOnlyList<Mate> Obey(Order order, IEnumerable<Mate> mates)
    {
        if (order is Order.Drill or Order.Flank or Order.Right or Order.Left)
        {
            var who = mates.ToArray();
            bool? right = order == Order.Right ? true : order == Order.Left ? false : null;
            // Everyone called means that they choose among themselves
            if (!React(who.Length == Listening.Count ? null : who, right) && right is { } side)
            {
                var there = PointOnSide(side);
                // One is enough to watch a side, unless they were all named
                (who.Length == Listening.Count ? who[..1] : who).ToList().ForEach(mate => mate.Obey(Order.Go, there));
            }
            else if (_flanker == null)
            {
                who.ToList().ForEach(mate => mate.Obey(Order.Contact, default));
            }

            return [];
        }

        if (order is Order.Fire or Order.OpenFire)
        {
            _noFirstShot.End();
        }

        if (order == Order.Guard)
        {
            StandGuard(mates.ToArray());
            return [];
        }

        if (IsFormation(order))
        {
            Form(order);
            return [];
        }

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

    /// <summary>Whether a phrase of the game suits someone. Only the teammates' cries of an enemy in sight or killed are ever refused.</summary>
    public bool MayShout(Player who, string trigger)
    {
        if (Find(who.ProfileId) is not { } mate)
        {
            return true;
        }

        if (KillCalls.IsKillCry(trigger))
        {
            // One voice for each kill, and only from who saw it: ours
            return !PanelSettings.Enabled;
        }

        if (!ContactCalls.IsContact(trigger))
        {
            return true;
        }

        var enemy = mate.Bot.Memory.GoalEnemy?.Person;
        var isFriend = enemy != null && (enemy.ProfileId == _player.ProfileId || _mates.Any(other => other.Bot != null && other.Bot.ProfileId == enemy.ProfileId));
        var allowed = _contacts.Allows(isFriend ? null : enemy?.ProfileId, Time.time);
        var seen = enemy == null ? "nobody" : isFriend ? $"a friend, {enemy.Profile.Nickname}"
            : $"{enemy.Profile.Nickname} ({enemy.Profile.Info.Settings?.Role}), {Vector3.Distance(enemy.Position, who.Position):0} m away";
        Plugin.Logger.LogInfo($"{mate.Info.Name} calls a contact ({trigger}): {seen}{(allowed ? "" : ". Silenced")}");
        // With where it is, when it can be said: then the bare shout isn't needed
        return allowed && !(mate.Bot.Memory.GoalEnemy is { IsVisible: true } && Report?.Invoke(mate, enemy!.Position) == true);
    }

    /// <summary>Says where an enemy in sight is; false when it can't.</summary>
    public Func<Mate, Vector3, bool>? Report { get; set; }

    /// <summary>One of them has just seen a grenade next to them.</summary>
    public Action<Mate>? Grenade { get; set; }

    /// <summary>A bullet of the player's has reached one of them, in this part of the body.</summary>
    public Action<Mate, string>? Shot { get; set; }

    /// <summary>One of the team, dead or alive; null for anyone else.</summary>
    public MateInfo? InfoOf(string profileId) => _infos.FirstOrDefault(info => info.Id == profileId);

    /// <summary>Who in this raid was shot by the player in an earlier one.</summary>
    public IEnumerable<Victim> Victims => _infos.Where(info => info.Grudges is { Length: > 0 }).Select(info => new Victim(info.Id, info.Name, info.Grudges!));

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
                    Eyes.Begin();
                    Loyalty.Forbids = Forbids;
                    Loyalty.Spares = IsSpared;
                    Loyalty.SlipsAt = bot => _mates.FirstOrDefault(mate => mate.Bot.ProfileId == bot.ProfileId)?.SlipsAt;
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
        var mate = new Mate(bot, info, _mates.Count, _player) { SinceAttackBy = SinceAttackBy, PlayerFrom = PlayerFrom };
        _mates.Add(mate);
        _everyone.Add(mate);
        Minds.Add(mate);
        Eyes.Add(mate);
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

    /// <summary>The player has told a stranger not to shoot: whoever of the team heard it doesn't start either.</summary>
    public void DontShootFirst(BotOwner stranger, IReadOnlyCollection<Mate> mates)
    {
        if (mates.Count == 0)
        {
            return;
        }

        var group = stranger.BotsGroup;
        _noFirstShot.Ask(group.Id, mates.Select(mate => mate.Bot.ProfileId), Time.time, Time.time - LastAttackBy(group));
        foreach (var mate in mates)
        {
            mate.EndSlip();
            if (mate.Bot.Memory?.GoalEnemy?.Person?.AIData?.BotOwner is { } target && target.BotsGroup?.Id == group.Id)
            {
                // Also a burst already begun
                mate.Bot.ShootData?.EndShoot();
            }
        }

        Plugin.Logger.LogInfo($"{string.Join(", ", mates.Select(mate => mate.Info.Name))} won't shoot first at group {group.Id} ({stranger.Profile.Info.Nickname})");
    }

    /// <summary>The player pulls the trigger: the team is free too.</summary>
    public void PlayerFires()
    {
        if (_noFirstShot.End())
        {
            Plugin.Logger.LogInfo("The player fires: the teammates may too");
        }
    }

    private float LastAttackBy(BotsGroup group)
    {
        var last = float.MinValue;
        for (var i = 0; i < group.MembersCount; i++)
        {
            if (group.Member(i)?.TryCast<BotOwner>() is { } bot)
            {
                last = Math.Max(last, Math.Max(Time.time - Loyalty.SinceShotAtTeam(bot.ProfileId), _attackers.GetValueOrDefault(bot.ProfileId, float.MinValue)));
            }
        }

        return last;
    }

    private void FollowNoFirstShot(IEnumerable<ScavGroup> scavs)
    {
        foreach (var scav in scavs)
        {
            if (!_noFirstShot.Has(scav.Group.Id))
            {
                continue;
            }

            if (scav.HoldsFire)
            {
                _noFirstShot.GoesOn(scav.Group.Id, Time.time);
            }

            if (scav.Group.MembersCount > 0 && _noFirstShot.Attacked(scav.Group.Id, LastAttackBy(scav.Group)))
            {
                Plugin.Logger.LogInfo($"Group {scav.Group.Id} fires at the team: the teammates may too");
            }
        }

        _noFirstShot.Forget(Time.time);
    }

    /// <summary>By an order for the whole raid, or for this encounter only.</summary>
    public bool IsToldNotToShoot(Mate mate, BotOwner target) => (mate.HoldsFire && !mate.ToldToShoot) || HoldsBack(mate.Bot, target);

    private bool HoldsBack(BotOwner mate, BotOwner target) => target.BotsGroup is { } group && _noFirstShot.Binds(group.Id, mate.ProfileId);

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
                        MakePeace(group, member.GetPlayer);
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
                    MakeEnemy(group, member);
                }

                foreach (var mate in _mates)
                {
                    SetHostility(scav.Group, mate.Bot.GetPlayer, BotHostilityStatus.Enemy);
                    ScavGroup.Remind(scav.Group, mate.Bot.GetPlayer, false);
                }
            }
        }
    }

    /// <summary>
    /// A scav is no enemy until they do something: in the raid of 0.18.0 the teammates fired first at every scav they saw,
    /// and the player could not talk to anyone. In a raid as a scav, having something against the team is enough.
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
                || _enemies.ContainsKey(bot.ProfileId)
                || (IsScavRaid && (theirs.IsEnemy(_player.Cast<IPlayer>()) || _mates.Any(mate => theirs.IsEnemy(mate.Bot.GetPlayer.Cast<IPlayer>())))))
            {
                continue;
            }

            MakePeace(group, bot.GetPlayer);
        }
    }

    /// <summary>A bullet, not a wound that bleeds: the game's event for it can't be used from here.</summary>
    private void WatchPlayerHealth()
    {
        var health = _player.ActiveHealthController?.GetBodyPartHealth(EBodyPart.Common).Current ?? 0f;
        if (_playerHealth - health > 5f && _player.LastAggressor?.AIData?.BotOwner is { IsDead: false } shooter && !IsFriend(shooter.ProfileId))
        {
            _attackers[shooter.ProfileId] = Time.time;
            _attackedUntil = Time.time + 30f;
            if (_spawner?.Group is { MembersCount: > 0 } group && !IsSpared(shooter))
            {
                Alarm(group, shooter, "hit the player");
            }
        }

        _playerHealth = health;
    }

    /// <summary>The player's own bullets and grenades on the teammates. Not what they bleed later, nor a fall.</summary>
    private void WatchPlayerBullets()
    {
        foreach (var mate in _mates)
        {
            if (!mate.IsAwake || mate.Bot.GetPlayer is not { } body)
            {
                continue;
            }

            var health = body.HealthController.GetBodyPartHealth(EBodyPart.Common, true).Current;
            var hitAt = mate.Bot.Memory.LastTimeHit;
            var known = _wounds.TryGetValue(mate.Bot.ProfileId, out var before);
            _wounds[mate.Bot.ProfileId] = (hitAt, health);
            if (known && (hitAt > before.HitAt || before.Health - health > 5f) && body.LastAggressor?.ProfileId == _player.ProfileId
                && body.LastDamageType is EDamageType.Bullet or EDamageType.GrenadeFragment or EDamageType.Explosion or EDamageType.Blunt or EDamageType.Melee)
            {
                Shot?.Invoke(mate, body.LastDamagedBodyPart.ToString());
            }
        }
    }

    private bool IsFriend(string profileId) => profileId == _player.ProfileId || _mates.Any(mate => mate.Bot != null && mate.Bot.ProfileId == profileId);

    private static Kind? KindOf(BotOwner bot) => Characters.KindOf(bot.Profile.Info.Settings.Role.ToString());

    private static bool IsBossCrew(BotOwner bot) => Characters.IsBossCrew(bot.Profile.Info.Settings.Role.ToString());

    private float PlayerFrom(string profileId) =>
        _enemies.TryGetValue(profileId, out var enemy) && enemy != null ? Vector3.Distance(enemy.Position, _player.Position) : float.MaxValue;

    private float SinceAttackBy(string? profileId)
    {
        if (profileId == null)
        {
            return float.MaxValue;
        }

        var since = _attackers.TryGetValue(profileId, out var at) ? Time.time - at : float.MaxValue;
        // One of a boss's people who fires speaks for all of them
        return _furious && since > 0f && _enemies.TryGetValue(profileId, out var enemy) && enemy?.AIData?.BotOwner is { IsDead: false } bot && IsBossCrew(bot) ? Math.Min(since, 3f) : since;
    }

    /// <summary>The last word before each shot: neither against an order, nor at someone who is talking or in a truce.</summary>
    private bool Forbids(BotOwner bot) => _mates.FirstOrDefault(mate => mate.Bot.ProfileId == bot.ProfileId) is { SlipsAt: null } mate
        && (!mate.MayShoot || (bot.Memory?.GoalEnemy?.Person?.AIData?.BotOwner is { } target && (IsSpared(target) || HoldsBack(bot, target))));

    /// <summary>Whoever the player fires at is an enemy of the team too, also a scav who had done nothing.</summary>
    private void FollowPlayerAim(BotsGroup group)
    {
        var eyes = _player.PlayerBones.Head.Original.position;
        var target = Strangers().Where(bot => !IsSpared(bot) && Vector3.Distance(bot.Position, eyes) < 200f)
            .Select(bot => (Bot: bot, Off: Vector3.Angle(_player.LookDirection, bot.Position + Vector3.up - eyes)))
            .Where(one => one.Off < 5f).OrderBy(one => one.Off).Select(one => one.Bot).FirstOrDefault();
        if (target != null && !_enemies.ContainsKey(target.ProfileId))
        {
            Plugin.Logger.LogInfo($"The player fires at {target.Profile.Nickname}: the team may too");
            MakeEnemy(group, target);
        }
    }

    private bool IsSpared(BotOwner bot) => bot.BotsGroup == null || _spared.Contains(bot.BotsGroup.Id);

    /// <summary>Whoever is after the player or one of them is everyone's enemy, even if nobody else has seen them.</summary>
    private void DefendEachOther(BotsGroup group)
    {
        foreach (var bot in Strangers())
        {
            if (IsSpared(bot) || bot.Memory?.GoalEnemy is not { Person: { } target } goal || !IsFriend(target.ProfileId))
            {
                continue;
            }

            // Someone who fires blindly at the corner where they lost the player is attacking too
            // A single shot falls between two looks, so the trigger itself is watched too: in the raid of 0.20.0 Vortania was
            // after the player and was never counted as an attacker, so two of three went on holding their fire
            var shooting = bot.ShootData is { Shooting: true } || Loyalty.SinceShotAtTeam(bot.ProfileId) < 1f;
            // Who only looks at them gives nothing away, unless one of the team sees them or they are close enough to be heard
            if (!shooting && !(goal.IsVisible && (Vector3.Distance(bot.Position, target.Position) < 20f || SeenByTeam(bot))))
            {
                continue;
            }

            if (!shooting && KindOf(bot) == Kind.Scav)
            {
                // Aiming is how they start a talk too
                continue;
            }

            if (shooting)
            {
                _attackers[bot.ProfileId] = Time.time;
                _attackedUntil = Time.time + 30f;
            }

            if (Time.time >= _reported.GetValueOrDefault(bot.ProfileId))
            {
                Alarm(group, bot, $"{(shooting ? "shoots at" : "is after")} {target.Profile.Nickname}");
            }
        }
    }

    /// <summary>Every living bot in the raid who is not one of the teammates.</summary>
    private IEnumerable<BotOwner> Strangers()
    {
        var players = _world.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot != null && !bot.IsDead && bot.BotState == EBotState.Active && !IsFriend(bot.ProfileId))
            {
                yield return bot;
            }
        }
    }

    /// <summary>
    /// Everyone learns who is attacking and turns on them. Each step is checked, because in the raid of 0.16.1 the teammates
    /// had no enemy at all while the player was being shot at. The reason: <see cref="Loyalty"/>, BeforeReview.
    /// </summary>
    private void Alarm(BotsGroup group, BotOwner attacker, string why)
    {
        _reported[attacker.ProfileId] = Time.time + 3f;
        var awake = _mates.Where(mate => mate.IsAwake).ToArray();
        if (awake.Length == 0)
        {
            return;
        }

        var enemy = attacker.GetPlayer.Cast<IPlayer>();
        var known = group.IsEnemy(enemy);
        var knownBy = awake.Count(mate => mate.Bot.EnemiesController?.IsEnemy(enemy) == true);
        MakeEnemy(group, attacker);
        if (!SeenByTeam(attacker))
        {
            // Shots tell the direction. Where exactly, only the eyes do, and then the game itself tells the group
            group.SetEnemyPos(enemy, attacker.Position + ErrorOn(attacker), EEnemyPartVisibleType.Sence);
        }

        foreach (var mate in awake)
        {
            mate.Threat(attacker.ProfileId, Vector3.Distance(mate.Bot.Position, attacker.Position));
            TurnOn(group, mate, enemy, true);
        }

        if (!known || knownBy < awake.Length)
        {
            Plugin.Logger.LogInfo($"{attacker.Profile.Nickname} ({attacker.Profile.Info.Settings?.Role}) {why}, {Vector3.Distance(attacker.Position, _player.Position):0} m from the player. "
                + $"Before: {(known ? "enemy" : "not an enemy")} of the team, known by {knownBy} of {awake.Length}. "
                + $"Now: {(group.IsEnemy(enemy) ? "enemy" : "still not an enemy")}, known by {awake.Count(mate => mate.Bot.EnemiesController?.IsEnemy(enemy) == true)}, "
                + $"{awake.Count(mate => mate.Bot.Memory.GoalEnemy != null)} with someone to fight");
        }
    }

    private bool SeenByTeam(BotOwner bot)
    {
        var enemy = bot.GetPlayer.Cast<IPlayer>();
        return _mates.Any(mate => mate.IsAwake && mate.Bot.EnemiesController?.EnemyInfos is { } infos
            && infos.TryGetValue(enemy, out var info) && info is { IsVisible: true });
    }

    private Vector3 ErrorOn(BotOwner attacker)
    {
        if (!_guesses.TryGetValue(attacker.ProfileId, out var guess) || Time.time >= guess.Until)
        {
            var side = UnityEngine.Random.insideUnitCircle.normalized * Manners.Vagueness(Vector3.Distance(attacker.Position, _player.Position));
            _guesses[attacker.ProfileId] = guess = (new Vector3(side.x, 0f, side.y), Time.time + 12f);
        }

        return guess.Error;
    }

    /// <summary>For the group and for each one's own memory: their eyes only look for whoever is there.</summary>
    private void MakeEnemy(BotsGroup group, BotOwner bot)
    {
        var enemy = bot.GetPlayer.Cast<IPlayer>();
        if (!group.IsEnemy(enemy))
        {
            SetHostility(group, bot.GetPlayer, BotHostilityStatus.Enemy);
        }

        _enemies[bot.ProfileId] = bot.GetPlayer;
        if (group.BotGroupHostility.InnerHostilityData?.EnemiesByHit is { } attackers)
        {
            // The game's own reason to call someone an enemy, in case it judges them again after all
            attackers.Add(bot.GetPlayer.Id);
            attackers.Add(bot.GetPlayer.RaidId);
        }

        if (group.BotGroupHostility.Enemies is not { } enemies || !enemies.TryGetValue(enemy, out var info) || info == null)
        {
            return;
        }

        foreach (var mate in _mates)
        {
            if (mate.IsAwake && mate.Bot.EnemiesController?.IsEnemy(enemy) == false)
            {
                var before = mate.Bot.Memory.GoalEnemy;
                mate.Bot.Memory.AddEnemyInfo(enemy, info, false);
                if (before == null && mate.Bot.Memory.GoalEnemy is { IsVisible: false } picked && picked.Person?.ProfileId == bot.ProfileId)
                {
                    // Knowing that someone is an enemy is not knowing where they are
                    mate.Bot.Memory.GoalEnemy = null;
                }
            }
        }
    }

    /// <summary>Whoever hits one of them, even from where nobody sees who it was.</summary>
    private void AnswerHits(BotsGroup group)
    {
        foreach (var mate in _mates)
        {
            if (mate.IsAwake && Time.time - mate.Bot.Memory.LastTimeHit < 1f
                && mate.Bot.GetPlayer.LastAggressor?.AIData?.BotOwner is { IsDead: false } shooter
                && !IsFriend(shooter.ProfileId) && !IsSpared(shooter) && Time.time >= _reported.GetValueOrDefault(shooter.ProfileId))
            {
                _attackers[shooter.ProfileId] = Time.time;
                Alarm(group, shooter, $"hit {mate.Info.Name}");
            }
        }
    }

    /// <summary>The dead are nobody's enemies, or the team would go on aiming at them.</summary>
    private void BuryEnemies(BotsGroup group)
    {
        foreach (var (id, enemy) in _enemies.ToArray())
        {
            if (enemy != null && enemy.HealthController is { IsAlive: true })
            {
                continue;
            }

            _enemies.Remove(id);
            if (enemy != null)
            {
                var killer = enemy.LastAggressor;
                Plugin.Logger.LogInfo($"{enemy.Profile.Nickname} is dead, by {(killer == null ? "nobody known" : $"{killer.Profile.Nickname} from {Vector3.Distance(killer.Position, enemy.Position):0} m")}");
                MakePeace(group, enemy);
            }
        }
    }

    /// <summary>No longer an enemy of the team, and forgotten by each of them.</summary>
    private void MakePeace(BotsGroup group, Player who)
    {
        _enemies.Remove(who.ProfileId);
        if (group.BotGroupHostility.InnerHostilityData?.EnemiesByHit is { } attackers)
        {
            attackers.Remove(who.Id);
            attackers.Remove(who.RaidId);
        }

        if (group.IsEnemy(who.Cast<IPlayer>()))
        {
            SetHostility(group, who, BotHostilityStatus.Neutral);
        }

        Forget(who);
    }

    /// <summary>The game may not choose an enemy by itself while an order holds its brain back.</summary>
    private static void TurnOn(BotsGroup group, Mate mate, IPlayer enemy, bool attacks = false)
    {
        // Told not to shoot, the only one they may deal with is the one who attacks
        var only = mate.HoldsFire && !mate.MayShoot;
        if (mate.Bot.Memory.GoalEnemy is { } goal && !only
            && (goal.IsVisible || !attacks || mate.SinceAttackBy(goal.Person?.ProfileId) < 5f))
        {
            // Someone they lost sight of can wait, while another one is shooting at the team
            return;
        }

        if (!only && !attacks)
        {
            group.CalcGoalForBot(mate.Bot);
        }

        if ((only || attacks || mate.Bot.Memory.GoalEnemy == null) && mate.Bot.EnemiesController?.EnemyInfos is { } infos && infos.TryGetValue(enemy, out var info) && info != null)
        {
            mate.Bot.Memory.GoalEnemy = info;
        }
    }

    /// <summary>
    /// Soldiers and bosses who would shoot at the team are its enemies from the start, so that the teammates can see them first.
    /// A scav is left alone until they attack: the player may want to talk.
    /// </summary>
    private void KnowTheirEnemies(BotsGroup group)
    {
        foreach (var bot in Strangers())
        {
            if (IsSpared(bot))
            {
                continue;
            }

            var enemy = bot.GetPlayer.Cast<IPlayer>();
            if ((KindOf(bot) != Kind.Scav || _mates.Any(mate => mate.IsAwake && mate.FreeFire))
                && (bot.BotsGroup.IsEnemy(_player.Cast<IPlayer>()) || _mates.Any(mate => mate.IsAwake && bot.BotsGroup.IsEnemy(mate.Bot.GetPlayer.Cast<IPlayer>()))))
            {
                MakeEnemy(group, bot);
            }

            foreach (var mate in _mates)
            {
                if (mate.IsAwake && mate.Bot.Memory.GoalEnemy == null && mate.Bot.EnemiesController?.EnemyInfos is { } infos
                    && infos.TryGetValue(enemy, out var info) && info is { IsVisible: true })
                {
                    TurnOn(group, mate, enemy);
                }
            }
        }
    }

    /// <summary>For whoever reads the log after a raid: what each one is doing while the team is under attack.</summary>
    private void TellAboutTheFight(BotsGroup group)
    {
        if (Time.time >= _attackedUntil || Time.time < _nextReport)
        {
            return;
        }

        _nextReport = Time.time + 5f;
        var enemies = group.BotGroupHostility.Enemies?.Count ?? 0;
        var attackers = Strangers().Where(bot => SinceAttackBy(bot.ProfileId) < 30f)
            .Select(bot => $"{bot.Profile.Nickname} {SinceAttackBy(bot.ProfileId):0} s ago, {Vector3.Distance(bot.Position, _player.Position):0} m from the player{(IsSpared(bot) ? ", in a truce" : "")}").ToArray();
        Plugin.Logger.LogInfo($"{(attackers.Length == 0 ? "The player has fired, nobody has fired at the team" : $"Under attack by {string.Join(" and ", attackers)}")}, {enemies} enemies known. " + string.Join("; ", _mates.Where(mate => mate.IsAwake).Select(mate => mate.InTheFight())));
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
