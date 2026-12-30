using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using Pobratym.Client.Team;
using UnityEngine;
using UnityEngine.AI;

namespace Pobratym.Client.Raid;

/// <summary>
/// Someone who is negotiating: stays where they are while there is talk, then perhaps leaves a gift on the ground and walks away.
/// If anyone else attacks them, the game's brain takes over until it is done.
/// </summary>
/// <param name="player">Who they talk with: nearly always the player.</param>
/// <param name="flees">They have nothing to fight with, so they run whatever happens.</param>
internal sealed class Talker(BotOwner bot, Player player, bool flees = false)
{
    private const int MaxTries = 4;
    private const float WalkSeconds = 60f;
    private static readonly float[] Distances = [80f, 50f, 30f];
    private static readonly float[] Angles = [0f, 35f, -35f, 70f, -70f];
    private static bool _told;

    private Item? _gift;
    private Action? _given;
    private int _tries;
    private float _next;
    private float _walkUntil;
    private Vector3 _goal;
    private bool _stopped;
    private bool _talking = true;
    private bool _leaves;
    private bool _walking;
    private readonly float _since = Time.time;
    private float _attendUntil;

    public BotOwner Bot { get; } = bot;
    public bool IsGone => Bot == null || Bot.IsDead || Bot.Mover == null || Bot.Memory == null;

    /// <summary>They are here for a talk, not for a word in passing.</summary>
    public bool IsTalking => _talking;

    /// <summary>The player speaks to them, or they to the player, outside a talk: they stop and look at them for a moment.</summary>
    public void Attend(float seconds)
    {
        if (Time.time >= _attendUntil && _walking)
        {
            // They go on afterwards
            _walking = _stopped = false;
        }

        _attendUntil = Math.Max(_attendUntil, Time.time + seconds);
    }

    /// <summary>The talk is over: they give what they promised, then go away or back to their own business.</summary>
    /// <param name="given">Called when the gift is on the ground.</param>
    public void Part(bool leaves, Item? gift = null, Action? given = null)
    {
        _talking = false;
        _leaves |= leaves;
        if (gift != null)
        {
            (_gift, _given, _tries) = (gift, given, 0);
            // Not before saying it
            _next = Time.time + 1.5f;
        }
    }

    /// <summary>False when there is nothing left to do.</summary>
    public bool Tick()
    {
        if (!flees && (Bot.Memory.GoalEnemy is { IsVisible: true } || (Bot.Memory.LastTimeHit > _since && Time.time - Bot.Memory.LastTimeHit < 8f)))
        {
            LetGo();
            _stopped = _walking = false;
            return true;
        }

        if (Bot.PatrollingData is { Status: not PatrolStatus.pause } patrol)
        {
            patrol.Pause();
        }

        if (_talking || _gift != null || Time.time < _attendUntil)
        {
            Stay();
            Give();
            return true;
        }

        if (flees)
        {
            // The game's brain would send them back to fight with their bare hands
            Reins.Pause(Bot, 0.5f);
        }
        else
        {
            LetGo();
        }

        if (!_leaves || (_walkUntil > 0f && Time.time > _walkUntil))
        {
            Release();
            return false;
        }

        return Walk();
    }

    public void Release()
    {
        if (IsGone)
        {
            return;
        }

        LetGo();
        Bot.Mover.Sprint(false, false);
        Bot.SetPose(1f);
        try
        {
            Bot.PatrollingData?.Unpause();
        }
        catch (Exception e)
        {
            // A bot that never had a patrol has nothing to go back to, and the game trips over it
            if (!_told)
            {
                _told = true;
                Plugin.Logger.LogInfo($"{Bot.Profile.Info.Nickname} has no patrol to go back to, which is harmless and won't be repeated for the others ({e.GetType().Name})");
            }
        }
    }

    /// <summary>The game's brain moves and turns them again.</summary>
    private void LetGo()
    {
        Gaze.Drop(Bot);
        Reins.Resume(Bot);
    }

    private void Stay()
    {
        if (!_stopped)
        {
            _stopped = true;
            Orbit.Exclude(Bot);
            Bot.Mover.Sprint(false, false);
            Bot.StopMove();
            Bot.SetPose(_talking ? 0.4f : 1f);
        }

        // A little longer than the pause between two calls
        Gaze.Face(Bot, 0.5f, player);
        Reins.Pause(Bot, 0.5f);
    }

    private void Give()
    {
        if (_gift == null || Time.time < _next)
        {
            return;
        }

        if (++_tries > MaxTries)
        {
            Plugin.Logger.LogWarning($"{Bot.Profile.Info.Nickname} could not leave the gift");
            _gift = null;
            return;
        }

        // The game refuses while the hands are busy
        _next = Time.time + 1.5f;
        var item = _gift;
        Bot.GetPlayer.InventoryController.ThrowItem(item, false, new Action<IResult>(result =>
        {
            var done = result is { Succeed: true };
            MainThread.Run(() =>
            {
                if (done && _gift == item)
                {
                    _gift = null;
                    _given?.Invoke();
                }
            });
        }));
    }

    private bool Walk()
    {
        if (!_walking)
        {
            _walking = true;
            _walkUntil = _walkUntil > 0f ? _walkUntil : Time.time + WalkSeconds;
            _next = 0f;
            Bot.SetPose(1f);
            if (flees)
            {
                Orbit.Exclude(Bot);
                Bot.ShootData?.EndShoot();
            }
        }

        if (_goal != default && Vector3.Distance(Bot.Position, _goal) < 3f)
        {
            Release();
            return false;
        }

        Bot.Mover.SetTargetMoveSpeed(1f);
        if (flees)
        {
            Bot.Mover.Sprint(true, false);
        }

        Bot.Steering?.LookToMovingDirection();
        if (Time.time < _next || (_goal != default && Bot.Mover.IsMoving))
        {
            return true;
        }

        _next = Time.time + 2f;
        if (_goal != default && Bot.GoToPoint(_goal, true, 1.5f) == NavMeshPathStatus.PathComplete)
        {
            return true;
        }

        var away = Bot.Position - player.Position;
        away.y = 0f;
        foreach (var distance in Distances)
        {
            foreach (var angle in Angles)
            {
                var wanted = Bot.Position + Quaternion.Euler(0f, angle, 0f) * away.normalized * distance;
                if (NavMesh.SamplePosition(wanted, out var hit, 8f, NavMesh.AllAreas)
                    && Bot.GoToPoint(hit.position, true, 1.5f) == NavMeshPathStatus.PathComplete)
                {
                    _goal = hit.position;
                    return true;
                }
            }
        }

        // Nowhere to go: the game's brain knows better
        Release();
        return false;
    }
}
