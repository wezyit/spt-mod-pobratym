using EFT.Interactive;
using Pobratym.Client.Talks;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Leaving together: once the player is inside an exit, whoever is behind is called without having to ask.</summary>
internal sealed partial class RaidSession
{
    private float _nextExitLook;
    private float _inExitUntil;
    private readonly HashSet<IntPtr> _exitsTold = [];

    private void LeaveTogether()
    {
        if (Time.time < _nextExitLook)
        {
            return;
        }

        _nextExitLook = Time.time + 0.5f;
        if (!_squad.AnyoneListening || !IsInExit())
        {
            return;
        }

        var isNew = Time.time >= _inExitUntil;
        // Stepping out and in again is not a new exit
        _inExitUntil = Time.time + 20f;
        if (!isNew)
        {
            return;
        }

        var mates = _squad.Listening;
        Plugin.Logger.LogInfo("The player is in an exit: " + string.Join(", ", mates.Select(mate => $"{mate.Info.Name} {mate.FromPlayer:0} m away")));
        if (mates.Any(mate => mate.FromPlayer > MateLines.Near || mate.Apart()))
        {
            Command(mates, [], Order.Come, null);
        }
    }

    private bool IsInExit()
    {
        if (World.ExfiltrationController is not { } exits)
        {
            return false;
        }

        var isScav = _player.Side == EFT.EPlayerSide.Savage;
        if (exits.SecretExfiltrationPoints is { } secret)
        {
            for (var i = 0; i < secret.Length; i++)
            {
                if (Holds(secret[i]))
                {
                    return true;
                }
            }
        }

        if (!isScav && exits.ExfiltrationPoints is { } ours)
        {
            for (var i = 0; i < ours.Length; i++)
            {
                if (Holds(ours[i]))
                {
                    return true;
                }
            }
        }

        if (isScav && exits.ScavExfiltrationPoints is { } theirs)
        {
            for (var i = 0; i < theirs.Length; i++)
            {
                if (Holds(theirs[i]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the player is inside. The game keeps the list of who is; its own check of who may use the exit is not asked,
    /// because in a raid it never said yes to a player who then left from there.
    /// </summary>
    private bool Holds(ExfiltrationPoint? point)
    {
        if (point == null)
        {
            return false;
        }

        var here = _player.Position + Vector3.up;
        var area = point._collider != null ? point._collider : point.GetComponent<Collider>();
        var inside = IsAmong(point) || (area != null && area.bounds.Contains(here)) || (point.ExtendedCollider is { } wider && wider != null && wider.bounds.Contains(here));
        if ((inside || Vector3.Distance(point.transform.position, here) < 15f) && _exitsTold.Add(point.Pointer))
        {
            Plugin.Logger.LogInfo($"Near the exit {point.Settings?.Name ?? point.name}: {point.Status}, inside {inside}, listed {IsAmong(point)}, "
                + $"for this player {point.InfiltrationMatch(_player)}, entry \"{_player.Profile.Info.EntryPoint}\", "
                + $"area {(area == null ? "none" : area.bounds.size.ToString())}");
        }

        return inside && point.Status is (EExfiltrationStatus.RegularMode or EExfiltrationStatus.Countdown);
    }

    private bool IsAmong(ExfiltrationPoint point)
    {
        if (point.Entered is { } entered)
        {
            for (var i = 0; i < entered.Count; i++)
            {
                if (entered[i] is { } someone && someone.Pointer == _player.Pointer)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
