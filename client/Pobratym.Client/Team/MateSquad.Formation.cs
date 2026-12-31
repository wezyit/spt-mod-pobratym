using EFT;
using Pobratym.Client.Talks;
using UnityEngine;
using UnityEngine.AI;

namespace Pobratym.Client.Team;

/// <summary>Moving in formation, and standing guard around a player who is busy.</summary>
internal sealed partial class MateSquad
{
    private const int Directions = 24;
    private const float Farthest = 18f;
    private Vector3 _guarded;

    public Formation Formation { get; private set; } = Formation.Free;

    public static bool IsFormation(Order order) => order is Order.FormUp or Order.Column or Order.Line or Order.Wedge or Order.Loose;

    /// <summary>Everyone alive goes to their own place, also from afar, from another floor or from a post they were told to keep.</summary>
    public void Form(Order order)
    {
        Formation = order switch
        {
            Order.Column => Formation.Column,
            Order.Line => Formation.Line,
            Order.Wedge => Formation.Wedge,
            Order.Loose => Formation.Free,
            // Called back without ever having chosen one
            _ => Formation == Formation.Free ? Formation.Wedge : Formation,
        };
        TakePlaces();
        foreach (var mate in _mates.Where(mate => mate.IsAwake))
        {
            mate.Obey(order == Order.Loose ? Order.Follow : Order.FormUp, default);
        }

        Plugin.Logger.LogInfo($"Formation: {Formation}, " + string.Join(", ", _mates.Where(mate => mate.IsAwake).Select(mate => $"{mate.Info.Name} from {mate.FromPlayer:0} m")));
    }

    /// <summary>The ones who follow close the gaps of whoever fell or stays somewhere.</summary>
    private void TakePlaces()
    {
        var team = _mates.Where(mate => mate.IsAwake && mate.Order is Order.Follow or Order.FormUp).OrderBy(mate => mate.IsRear).ThenBy(mate => Roles.Rank(mate.Info.Style)).ToArray();
        for (var i = 0; i < team.Length; i++)
        {
            team[i].Place = (Formation, i, team.Length);
            team[i].Side = Roles.Behind(team[i].Info.Style, team.Take(i).Count(other => other.Info.Style == team[i].Info.Style));
        }
    }

    /// <summary>Around the player, each on their own side, looking out.</summary>
    private void StandGuard(IReadOnlyCollection<Mate> mates)
    {
        _guarded = _player.Position;
        var from = NavMesh.SamplePosition(_player.Position, out var ground, 2f, NavMesh.AllAreas) ? ground.position : _player.Position;
        var free = new float[Directions];
        for (var i = 0; i < Directions; i++)
        {
            free[i] = NavMesh.Raycast(from, from + Towards(i) * Farthest, out var edge, NavMesh.AllAreas) ? edge.distance : Farthest;
        }

        var left = mates.ToList();
        foreach (var side in Guarding.Sides(free, left.Count))
        {
            var way = Towards(side);
            var spot = from + way * Guarding.Distance(free[side]);
            var mate = left.OrderBy(one => Roles.WatchOrder(one.Info.Style, free[side])).ThenBy(one => Vector3.Distance(one.Bot.Position, spot)).First();
            left.Remove(mate);
            var look = from + way * Math.Max(free[side], 12f) + Vector3.up * 1.3f;
            spot = CoverNear(mate, spot, look) ?? (NavMesh.SamplePosition(spot, out var hit, 1.5f, NavMesh.AllAreas) ? hit.position : spot);
            mate.Guard(spot, look);
            Plugin.Logger.LogInfo($"{mate.Info.Name} guards {Vector3.Distance(spot, _player.Position):0} m from the player, towards {way.x:0.0}, {way.z:0.0}, {free[side]:0} m free");
        }
    }

    private void FollowGuard()
    {
        var guards = _mates.Where(mate => mate.IsAwake && mate.Order == Order.Guard).ToArray();
        if (guards.Length == 0)
        {
            return;
        }

        var moved = _player.Position - _guarded;
        var height = Math.Abs(moved.y);
        moved.y = 0f;
        if (moved.magnitude < Guarding.Leaves && height < 2f)
        {
            return;
        }

        Plugin.Logger.LogInfo("The player moves off: the guard is over");
        foreach (var mate in guards)
        {
            mate.Obey(Order.Follow, default);
        }
    }

    private static Vector3 Towards(int direction) => Quaternion.Euler(0f, direction * 360f / Directions, 0f) * Vector3.forward;

    /// <summary>A cover close to that spot from which that side can still be seen.</summary>
    private Vector3? CoverNear(Mate mate, Vector3 spot, Vector3 look)
    {
        var cover = mate.Bot.Covers?.GetFreeClosePoint(spot, 0f);
        if (cover == null || Vector3.Distance(cover.Position, spot) > 3f || Math.Abs(cover.Position.y - _player.Position.y) > 1.5f)
        {
            return null;
        }

        var eyes = cover.Position + Vector3.up * 1.4f;
        if (Physics.Linecast(eyes, look, out var wall, LayerMask.GetMask("Terrain", "HighPolyCollider")) && wall.distance < 6f)
        {
            return null;
        }

        return cover.Position;
    }
}
