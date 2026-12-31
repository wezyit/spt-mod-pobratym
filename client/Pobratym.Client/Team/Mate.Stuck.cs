using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace Pobratym.Client.Team;

/// <summary>
/// Getting going again someone who should be walking and doesn't. In the raid of 0.31.0 Vuk stood still for minutes in the open,
/// in sight of the player, and was left behind: the last resort didn't work on someone who could be seen.
/// </summary>
internal sealed partial class Mate
{
    /// <summary>For whoever reads the log: what holds their legs.</summary>
    private string WhyStuck()
    {
        try
        {
            var body = Bot.GetPlayer;
            var mover = Bot.Mover;
            var isOnGround = NavMesh.SamplePosition(Bot.Position, out var ground, 3f, NavMesh.AllAreas);
            var path = new NavMeshPath();
            var way = isOnGround && NavMesh.CalculatePath(ground.position, player.Position, NavMesh.AllAreas, path) ? path.status.ToString() : "none";
            var door = Bot.DoorOpener;
            return $"at {Bot.Position.x:0.0} {Bot.Position.y:0.0} {Bot.Position.z:0.0}, {(isOnGround ? $"{Vector3.Distance(ground.position, Bot.Position):0.0} m from walkable ground" : "no walkable ground within 3 m")}, "
                + $"way to the player {way}, body {body.CurrentManagedState?.Name.ToString() ?? "?"}, pose {body.MovementContext.PoseLevel:0.0}{(body.MovementContext.IsInPronePose ? " prone" : "")}, "
                + $"legs {mover.CurrentState}{(mover.Pause ? $", paused for {mover.RemainPause:0.0} s" : "")}{(mover.Blocked ? ", blocked" : "")}{(mover.HasPathAndNoComplete ? ", has a path" : ", has no path")}, speed {mover.MoveSpeed:0.0}, "
                + $"door {(door is { Interacting: true } ? "in hand" : door is { NearDoor: true } ? "near" : "no")}, {(body.IsInventoryOpened ? "inventory open, " : "")}hands {(Bot.WeaponManager is { IsReady: true } ? "ready" : "busy")}";
        }
        catch (Exception e)
        {
            return "unknown, " + e.Message;
        }
    }

    /// <summary>Undoes whatever the game may have left half done, and puts them on the closest ground from which a way leads there.</summary>
    private void Unstick(Vector3 wanted)
    {
        var body = Bot.GetPlayer;
        if (body.IsInventoryOpened)
        {
            // The search of a body, cut short by an order
            body.SetInventoryOpened(false);
        }

        if (body.MovementContext.IsInPronePose)
        {
            Bot.Mover.DoProne(false);
        }

        Bot.Mover.MovementResume();
        if (Bot.DoorOpener is not { Interacting: true })
        {
            Bot.Mover.SetMoverState(EBotMoverState.Default);
        }

        if (ClosestWayOut(wanted) is { } step)
        {
            Plugin.Logger.LogInfo($"{Info.Name} is moved {Vector3.Distance(step, Bot.Position):0.0} m, to where a way begins");
            PutAt(step);
        }
    }

    /// <summary>The nearest place within a few steps, not beyond a wall, from which one can walk there.</summary>
    private Vector3? ClosestWayOut(Vector3 wanted)
    {
        var goal = NavMesh.SamplePosition(wanted, out var there, 3f, NavMesh.AllAreas) ? there.position : player.Position;
        var solid = LayerMask.GetMask("Terrain", "HighPolyCollider");
        var chest = Bot.Position + Vector3.up * 1.2f;
        var path = new NavMeshPath();
        foreach (var far in new[] { 0f, 1f, 2f, 3.5f })
        {
            for (var i = 0; i < (far == 0f ? 1 : 8); i++)
            {
                var place = Bot.Position + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * far;
                if (NavMesh.SamplePosition(place, out var hit, 1f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - Bot.Position.y) < 1.2f
                    && !Physics.Linecast(chest, hit.position + Vector3.up * 1.2f, solid)
                    && NavMesh.CalculatePath(hit.position, goal, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                {
                    return hit.position;
                }
            }
        }

        return null;
    }

    /// <summary>The game's own way for bots, which also forgets the errors of their legs; the plain one if it refuses.</summary>
    private void PutAt(Vector3 place)
    {
        Bot.Mover.AllowTeleport();
        if (!Bot.Mover.Teleport(place, true) || Vector3.Distance(Bot.Position, place) > 1f)
        {
            Bot.GetPlayer.Teleport(place, true);
        }
    }

    /// <summary>
    /// The last resort for someone no way leads out for: a short distance behind the player, where the player doesn't see them
    /// appear, and only when nobody is fighting them.
    /// </summary>
    /// <param name="anyway">Even if the player can see them disappear, and even in the open, as long as it is behind the player's back.</param>
    private bool BringBack(bool anyway)
    {
        if ((FromPlayer < (anyway ? 10f : 20f) && !_apart) || Bot.Memory.GoalEnemy is { IsVisible: true } || (!anyway && Seen(Bot.Position)))
        {
            return false;
        }

        for (var i = 0; i < 12; i++)
        {
            var angle = 15f * ((i + 1) / 2);
            var side = Quaternion.Euler(0f, 180f + (i % 2 == 0 ? 1 : -1) * angle, 0f) * (player.Transform.rotation * Vector3.forward);
            side.y = 0f;
            var wanted = player.Position + side.normalized * (12f + i % 3 * 4f);
            if (!NavMesh.SamplePosition(wanted, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - player.Position.y) > 2f || (Seen(hit.position) && !(anyway && angle <= 60f)))
            {
                continue;
            }

            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(hit.position, player.Position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            Plugin.Logger.LogInfo($"{Info.Name} had no way out {FromPlayer:0} m from the player, and is put {Vector3.Distance(hit.position, player.Position):0} m behind them{(anyway ? ", although in sight" : "")}");
            Bot.StopMove();
            PutAt(hit.position);
            _headway.Rest();
            _moving = false;
            _nextPath = Time.time + 0.5f;
            return true;
        }

        Plugin.Logger.LogInfo($"{Info.Name} can't be brought back: no place behind the player");
        return false;
    }
}
