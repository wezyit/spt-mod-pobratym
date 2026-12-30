using UnityEngine;
using UnityEngine.AI;

namespace Pobratym.Client.Team;

/// <summary>The sniper's own way to wait: from a place with a long view, instead of right behind the player.</summary>
internal sealed partial class Mate
{
    private const int Lanes = 12;
    private const float LongestView = 80f;
    private Vector3? _perch;
    private Vector3 _perchFor;
    private Vector3[] _views = [];
    private float _nextPerch;
    private float _perchSince;

    /// <summary>Returns true while they are at their place or on the way to it.</summary>
    private bool KeepOverwatch()
    {
        if (_perch != null && Vector3.Distance(player.Position, _perchFor) > Overwatch.Leaves)
        {
            LeaveSpot();
        }

        if (_perch == null && (PlayerStill() < Overwatch.Patience || Time.time < _nextPerch || !FindPerch()))
        {
            return false;
        }

        var perch = _perch!.Value;
        var left = Vector3.Distance(Bot.Position, perch);
        if (left > (_moving ? 1f : 2f))
        {
            if (Time.time - _perchSince > 30f)
            {
                Plugin.Logger.LogInfo($"{Info.Name} can't get to the place with a view");
                LeaveSpot();
                return false;
            }

            Walk(perch, left, player.MovementContext.SmoothedPoseLevel);
            return true;
        }

        _perchSince = Time.time;
        _orderedInFight = float.MinValue;
        Halt();
        // One direction after the other, the longest first
        Watch(0.4f, _views[(int)(Time.time / 9f) % _views.Length], 12f);
        return true;
    }

    private bool FindPerch()
    {
        _nextPerch = Time.time + 15f;
        var here = Judge(Bot.Position, 0f, out _);
        var places = new List<Vector3>();
        var perches = new List<Perch>();
        var path = new NavMeshPath();
        for (var i = 0; i < 16; i++)
        {
            // The far ones and the near ones in turn, all around the player
            var way = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
            var wanted = player.Position + way * (i % 2 == 0 ? Overwatch.Furthest - 4f : 10f) + Vector3.up;
            if (!NavMesh.SamplePosition(wanted, out var ground, 4f, NavMesh.AllAreas)
                || !NavMesh.CalculatePath(Bot.Position, ground.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            var walk = 0f;
            var corners = path.corners;
            for (var corner = 1; corner < corners.Length; corner++)
            {
                walk += Vector3.Distance(corners[corner - 1], corners[corner]);
            }

            places.Add(ground.position);
            perches.Add(Judge(ground.position, walk, out _));
        }

        var best = Overwatch.Pick(here, perches);
        // Where they are may already be the best place
        if (best < 0 && (!here.SeesPlayer || FromPlayer > Overwatch.Furthest))
        {
            return false;
        }

        var chosen = best < 0 ? Bot.Position : places[best];
        var perch = Judge(chosen, 0f, out _views);
        LeaveSpot();
        (_perch, _perchFor, _perchSince) = (chosen, player.Position, Time.time);
        Plugin.Logger.LogInfo($"{Info.Name} watches over from {Vector3.Distance(chosen, player.Position):0} m, {perch.Above:0.0} m above the player, seeing {perch.View:0} m{(best < 0 ? ", where they are" : "")}");
        return true;
    }

    private Perch Judge(Vector3 place, float walk, out Vector3[] views)
    {
        var solid = LayerMask.GetMask("Terrain", "HighPolyCollider");
        // Crouched, as they will be
        var eyes = place + Vector3.up * 1.1f;
        var best = Enumerable.Range(0, Lanes).Select(i =>
        {
            var way = Quaternion.Euler(0f, i * 360f / Lanes, 0f) * Vector3.forward;
            return (Way: way, Free: Physics.Raycast(eyes, way, out var wall, LongestView, solid) ? wall.distance : LongestView);
        }).OrderByDescending(lane => lane.Free).Take(4).ToArray();
        views = [.. best.Select(lane => lane.Way)];
        return new Perch(best.Average(lane => lane.Free), place.y - player.Position.y, walk, !Physics.Linecast(eyes, player.Position + Vector3.up * 1.2f, solid));
    }
}
