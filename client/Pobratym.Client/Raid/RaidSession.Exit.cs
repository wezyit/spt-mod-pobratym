using EFT.Interactive;
using Pobratym.Client.Talks;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Leaving together: once the player is inside an exit, whoever is behind is called without having to ask.</summary>
internal sealed partial class RaidSession
{
    private float _nextExitLook;
    private float _inExitUntil;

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
        if (mates.Any(mate => mate.FromPlayer > MateLines.Near))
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

    private bool Holds(ExfiltrationPoint? point) => point != null
        && point.Status is EExfiltrationStatus.RegularMode or EExfiltrationStatus.Countdown
        && point!.InfiltrationMatch(_player)
        && point.GetComponent<Collider>() is { } area && area != null && area.bounds.Contains(_player.Position + Vector3.up);
}
