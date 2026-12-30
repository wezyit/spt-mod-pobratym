using EFT;
using EFT.InventoryLogic;
using Pobratym.Client.Raid;
using Pobratym.Client.Talks;
using UnityEngine;
using UnityEngine.AI;
using Plain = System.Numerics.Vector3;

namespace Pobratym.Client.Team;

/// <summary>
/// The instant reaction to contact. Firing back at once is <see cref="Alarm"/>; here, still without any order, one goes
/// around the enemy while the others keep them busy, with a grenade if they have one.
/// </summary>
internal sealed partial class MateSquad
{
    private float _nextDrill;
    private float _drillUntil;
    private float _nextThrow;
    private Mate? _flanker;
    private BotOwner? _quarry;
    private BotOwner? _pinned;
    private float _pinnedUntil;

    public bool InDrill => _flanker != null;

    /// <summary>One of them has something to shout about it. True is the player's right.</summary>
    public Action<Mate, DrillCall, bool>? Called { get; set; }

    /// <summary>Asked for by the player. False when there is no enemy whose place the team knows.</summary>
    public bool React(IReadOnlyCollection<Mate>? who, bool? right)
    {
        if (_spawner?.Group is not { MembersCount: > 0 } || Quarry(true) is not { } enemy)
        {
            return false;
        }

        _nextDrill = 0f;
        return Begin(enemy, who, right);
    }

    /// <summary>The player asks for a grenade. False when nobody has one, a clean throw, or an idea of where the enemy is.</summary>
    public bool ThrowOnOrder(IEnumerable<Mate> who) => Quarry(true) is { } enemy && KnownPlace(enemy) is { } place
        && who.Any(mate => mate.IsAwake && !mate.IsBusy && TryThrow(mate, place));

    private void FollowDrill()
    {
        if (_flanker != null)
        {
            if (Time.time < _drillUntil && _quarry is { IsDead: false } && !IsSpared(_quarry) && _quarry.BotsGroup is { } theirs && !_noFirstShot.Has(theirs.Id) && _flanker is { IsAwake: true, IsFlanking: true })
            {
                KeepBusy(_quarry);
                return;
            }

            Plugin.Logger.LogInfo($"Drill over: {(_quarry == null || _quarry.IsDead ? "the enemy is down" : _flanker.IsGone ? "the flanker is down" : _flanker.IsFlanking ? "it took too long" : _flanker.HowItEnded)}");
            foreach (var mate in _mates)
            {
                mate.EndDrill("the drill is over");
            }

            (_flanker, _quarry) = (null, null);
            _nextDrill = Time.time + (_furious ? 5f : 20f);
            return;
        }

        if (Time.time >= _nextDrill && Quarry(false) is { } enemy && !Begin(enemy, null, null))
        {
            _nextDrill = Time.time + 4f;
        }

        if (_flanker == null)
        {
            Suppress();
        }
    }

    /// <summary>Nobody goes around: the machine gunners alone keep whoever attacks the team down, so that the others and the player can move.</summary>
    private void Suppress()
    {
        if (_pinned != null && (Time.time > _pinnedUntil || _pinned.IsDead || IsSpared(_pinned) || _pinned.BotsGroup is not { } theirs || _noFirstShot.Has(theirs.Id)))
        {
            _pinned = null;
            foreach (var mate in _mates.Where(mate => Roles.Suppresses(mate.Info.Style)))
            {
                mate.EndPin();
            }
        }

        if (_mates.Any(mate => mate.IsAwake && Roles.Suppresses(mate.Info.Style)) && Quarry(false) is { } enemy)
        {
            if (_pinned == null)
            {
                Plugin.Logger.LogInfo($"The machine gunner keeps {enemy.Profile.Nickname} down");
            }

            // A little longer than the last shot, because one who keeps their head down doesn't fire
            (_pinned, _pinnedUntil) = (enemy, Time.time + 5f);
        }

        if (_pinned != null)
        {
            KeepBusy(_pinned);
        }
    }

    /// <summary>Who to deal with: whoever fired at the team last. On the player's word, also someone they have only seen.</summary>
    private BotOwner? Quarry(bool asked) => Strangers()
        .Where(bot => !IsSpared(bot) && _enemies.ContainsKey(bot.ProfileId) && (asked || !_noFirstShot.Has(bot.BotsGroup.Id)) && (SinceAttackBy(bot.ProfileId) < 6f || (asked && KnownPlace(bot) != null)))
        .OrderByDescending(bot => _furious && IsBossCrew(bot) && KnownPlace(bot) != null).ThenBy(bot => SinceAttackBy(bot.ProfileId)).ThenBy(bot => Vector3.Distance(bot.Position, _player.Position)).FirstOrDefault();

    /// <summary>Where the team believes they are, not where they really are; null when nobody knows.</summary>
    private Vector3? KnownPlace(BotOwner enemy)
    {
        if (SeenByTeam(enemy))
        {
            return enemy.Position;
        }

        var person = enemy.GetPlayer.Cast<IPlayer>();
        EnemyInfo? latest = null;
        foreach (var mate in _mates)
        {
            if (mate.IsAwake && mate.Bot.EnemiesController?.EnemyInfos is { } infos && infos.TryGetValue(person, out var info) && info is { HaveSeenPersonal: true }
                && (latest == null || info.PersonalLastSeenTime > latest.PersonalLastSeenTime))
            {
                latest = info;
            }
        }

        if (latest != null && Time.time - latest.PersonalLastSeenTime < 15f)
        {
            return latest.PersonalLastPos;
        }

        // Shots tell the direction
        if (SinceAttackBy(enemy.ProfileId) < 6f)
        {
            return enemy.Position + ErrorOn(enemy);
        }

        return null;
    }

    private bool Begin(BotOwner enemy, IReadOnlyCollection<Mate>? who, bool? right)
    {
        if (KnownPlace(enemy) is not { } place)
        {
            return false;
        }

        var distance = Vector3.Distance(place, _player.Position);
        var awake = _mates.Where(mate => mate.IsAwake).ToArray();
        if (distance is < Drill.Nearest or > Drill.Furthest || awake.Length < 2)
        {
            return false;
        }

        var chosen = who == null ? null : Enumerable.Range(0, awake.Length).Where(i => who.Contains(awake[i])).ToArray();
        var at = Drill.Pick([.. awake.Select(mate => new Flanker(mate.Info.Style, mate.Info.Temper, mate.Info.Medic,
            mate.Bot.GetPlayer.HealthController.GetBodyPartHealth(EBodyPart.Common, true).Normalized,
            // Whoever was told to stay somewhere stays there, unless the player asks them now
            (mate.Order == Order.Follow || chosen != null) && !mate.IsBusy && mate.MayShootAt(enemy.ProfileId), Vector3.Distance(mate.Bot.Position, place)))], chosen);
        if (at < 0)
        {
            return false;
        }

        var flanker = awake[at];
        Plain[] shooters = [Flat(_player.Position), .. awake.Where(mate => mate != flanker).Select(mate => Flat(mate.Bot.Position))];
        // The side they are already on is the short way
        var toEnemy = place - _player.Position;
        var isRight = Vector3.Cross(toEnemy, flanker.Bot.Position - _player.Position).y > 0f;
        foreach (var side in right is { } wanted ? new[] { wanted } : [isRight, !isRight])
        {
            var beside = Drill.Beside(Flat(_player.Position), Flat(place), side);
            if (!NavMesh.SamplePosition(new Vector3(beside.X, place.y, beside.Z), out var hit, 5f, NavMesh.AllAreas)
                || Vector3.Distance(hit.position, _player.Position) > Math.Max(flanker.Info.Far, 45f))
            {
                continue;
            }

            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(flanker.Bot.Position, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            var way = path.corners.Select(Flat).ToArray();
            if (!Drill.IsSafe(way, shooters, Flat(place)))
            {
                continue;
            }

            (_flanker, _quarry, _drillUntil, _pinned) = (flanker, enemy, Time.time + 25f, null);
            // The first throw waits until the others are away and the shout has been heard
            _nextThrow = Time.time + 2f;
            flanker.Flank(hit.position, enemy.ProfileId);
            Plugin.Logger.LogInfo($"Drill: {flanker.Info.Name} goes around {enemy.Profile.Nickname} on the {(side ? "right" : "left")}, {distance:0} m from the player, {(who == null && right == null ? "by themselves" : "as asked")}");
            Called?.Invoke(flanker, DrillCall.Flank, side);
            KeepBusy(enemy);
            return true;
        }

        return false;
    }

    /// <summary>The ones who stay fire at where the enemy was last seen, so that they keep their head down, and throw what they have.</summary>
    private void KeepBusy(BotOwner enemy)
    {
        if (KnownPlace(enemy) is not { } place)
        {
            return;
        }

        var stay = _mates.Where(mate => mate != _flanker && mate.IsAwake && !mate.IsBusy && mate.MayShootAt(enemy.ProfileId) && (_flanker != null || mate.MaySuppress)).ToArray();
        if (Time.time >= _nextThrow && _flanker != null && (_furious || !SeenByTeam(enemy)))
        {
            // Behind cover, where bullets don't reach. Once per drill, but against a boss as long as they have any
            foreach (var mate in stay.Where(mate => mate.Order is Order.Follow or Order.Hold))
            {
                if (TryThrow(mate, place))
                {
                    _nextThrow = _furious ? Time.time + 6f : float.MaxValue;
                    break;
                }
            }
        }

        // Blind fire hits whoever is there: neither the player, nor the others of the team, nor people who have nothing to do with it
        var others = Strangers().Where(bot => IsSpared(bot) || !_enemies.ContainsKey(bot.ProfileId)).Select(bot => Flat(bot.Position))
            .Append(Flat(_player.Position)).ToArray();
        foreach (var mate in _mates.Where(mate => mate != _flanker && mate.IsAwake && (_flanker != null || Roles.Suppresses(mate.Info.Style))))
        {
            if (stay.Contains(mate) && !mate.IsThrowing && !others.Concat(_mates.Where(one => one != mate && !one.IsGone).Select(one => Flat(one.Bot.Position))).Any(other => Drill.IsInFire(Flat(mate.Bot.Position), Flat(place), other)))
            {
                mate.Pin(place);
            }
            else if (!mate.IsThrowing)
            {
                mate.EndPin();
            }
        }
    }

    private bool TryThrow(Mate mate, Vector3 place)
    {
        if (mate.Bot.WeaponManager?.Grenades is not { HaveGrenade: true } hand || hand.grenade is not { } grenade)
        {
            return false;
        }

        // Smoke is only for whoever goes around the enemy
        var isSmoke = grenade.ThrowType == ThrowWeapType.smoke_grenade;
        if (isSmoke ? _flanker == null : grenade.ThrowType != ThrowWeapType.frag_grenade)
        {
            return false;
        }

        // Smoke goes between the enemy and whoever is going around them
        var target = isSmoke ? Vector3.Lerp(place, _flanker!.Bot.Position, 0.35f) : place;
        var others = _mates.Where(other => other != mate && !other.IsGone).Select(other => Flat3(other.Bot.Position)).Append(Flat3(_player.Position))
            .Concat(Strangers().Where(bot => IsSpared(bot) || !_enemies.ContainsKey(bot.ProfileId)).Select(bot => Flat3(bot.Position)))
            // Where the flanker is going counts too
            .Concat(_flanker == null ? [] : [Flat3(_flanker.Goal)]).ToArray();
        if (!Drill.MayThrow(Flat3(mate.Bot.Position), Flat3(target), others, !isSmoke) || !hand.CanThrowGrenade(target))
        {
            return false;
        }

        Plugin.Logger.LogInfo($"{mate.Info.Name} throws {(isSmoke ? "smoke" : "a grenade")} at {Vector3.Distance(mate.Bot.Position, target):0} m");
        mate.Throw(target);
        Called?.Invoke(mate, isSmoke ? DrillCall.Smoke : DrillCall.Grenade, false);
        return true;
    }

    /// <summary>The player asks for a side when there is nobody to go around: they take that side and watch it.</summary>
    private Vector3 PointOnSide(bool right)
    {
        var ahead = _player.LookDirection;
        ahead.y = 0f;
        var side = Quaternion.Euler(0f, right ? 55f : -55f, 0f) * ahead.normalized;
        var wanted = _player.Position + side * 18f;
        // Not through a wall: as far as one can walk that way
        if (NavMesh.Raycast(_player.Position, wanted, out var wall, NavMesh.AllAreas))
        {
            wanted = wall.position - side * 0.5f;
        }

        return NavMesh.SamplePosition(wanted, out var ground, 4f, NavMesh.AllAreas) ? ground.position : wanted;
    }

    private static Plain Flat(Vector3 v) => new(v.x, 0f, v.z);

    private static Plain Flat3(Vector3 v) => new(v.x, v.y, v.z);
}
