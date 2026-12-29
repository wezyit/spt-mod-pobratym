using EFT;
using Pobratym.Client.Talks;
using UnityEngine;
using UnityEngine.AI;

namespace Pobratym.Client.Team;

/// <summary>
/// One teammate. In a fight the game's brain (or SAIN) is in charge; the rest of the time this class walks them
/// where the player wants.
/// </summary>
internal sealed class Mate(BotOwner bot, MateInfo info, int number, Player player)
{
    private const int OrbitTries = 20;
    private Vector3 _post;
    private Vector3 _target;
    private float _nextPath;
    private float _nextLook;
    private float _toldToHoldFire;
    private float _quietFrom;
    private float _quietUntil;
    private int _orbitTries;
    private bool _moving;
    private bool _fought;
    private bool _crouched;

    public BotOwner Bot { get; } = bot;
    public MateInfo Info { get; } = info;
    public Order Order { get; private set; } = Order.Follow;
    public bool IsGone => Bot == null || Bot.IsDead;
    public bool IsAwake => !IsGone && Bot.BotState == EBotState.Active && Bot.Memory != null && Bot.Mover != null;
    public float FromPlayer => Vector3.Distance(Bot.Position, player.Position);
    public bool Fighting { get; private set; }

    /// <summary>Told not to shoot, and doing it.</summary>
    public bool HoldsFire { get; private set; }

    /// <summary>Told to shut up during a negotiation. Someone too heated takes a while to do it.</summary>
    public bool IsQuiet => Time.time >= _quietFrom && Time.time < _quietUntil;

    /// <summary>Returns false when they refuse: only an order to hold fire or to shut up can be refused.</summary>
    public bool Obey(Order order, Vector3 point)
    {
        if (order == Order.Quiet)
        {
            var heated = UnityEngine.Random.value < Manners.ChanceToKeepShooting(Info.HotHeaded, false);
            _quietFrom = Time.time + (heated ? UnityEngine.Random.Range(8f, 15f) : 0f);
            _quietUntil = Time.time + 180f;
            return !heated;
        }

        if (order is Order.HoldFire or Order.OpenFire)
        {
            var justHit = Time.time - Bot.Memory.LastTimeHit < 10f;
            HoldsFire = order == Order.HoldFire && UnityEngine.Random.value >= Manners.ChanceToKeepShooting(Info.HotHeaded, justHit);
            if (HoldsFire)
            {
                Bot.ShootData?.EndShoot();
                _toldToHoldFire = Time.time;
            }

            return HoldsFire || order == Order.OpenFire;
        }

        Order = order;
        _post = order == Order.Go ? point : Bot.Position;
        _nextPath = 0f;
        if (order == Order.Hold)
        {
            Halt();
        }

        return true;
    }

    /// <summary>Whether a bullet has reached them since they were told to hold fire: then nobody can ask them to go on.</summary>
    public bool WasHitWhileHolding => HoldsFire && Bot.Memory.LastTimeHit > _toldToHoldFire;

    public void ReleaseFire() => HoldsFire = false;

    /// <summary>Returns true when they have just reached the place they were sent to.</summary>
    public bool Tick()
    {
        if (!IsAwake)
        {
            return false;
        }

        LeaveMeAlone();
        if (HoldsFire)
        {
            // A little longer than the time until the next tick
            Bot.ShootData?.BlockFor(0.6f);
        }

        Fighting = IsFighting();
        if (Fighting)
        {
            if (!_fought)
            {
                // The brain takes over from a walk it did not start
                _fought = true;
                _moving = false;
                Bot.Mover.Sprint(false, false);
                Bot.SetPose(1f);
            }

            return false;
        }

        _fought = false;
        if (Bot.PatrollingData is { Status: not PatrolStatus.pause } patrol)
        {
            patrol.Pause();
        }

        if (Order == Order.Follow)
        {
            Follow();
            return false;
        }

        var left = Vector3.Distance(Bot.Position, _post);
        if (left > (_moving ? 1.5f : 4f))
        {
            Walk(_post, left, 1f);
            return false;
        }

        var arrived = Order == Order.Go;
        Order = Order.Hold;
        Halt();
        Watch(0.4f);
        return arrived;
    }

    private void Follow()
    {
        var distance = FromPlayer;
        if (!Manners.ShouldCatchUp(Info.Style, distance, _moving))
        {
            Halt();
            Watch(player.MovementContext.SmoothedPoseLevel);
            return;
        }

        // Each one comes back on their own side, so they don't all end up on the same spot
        var side = Bot.Position - player.Position;
        side.y = 0f;
        var direction = Quaternion.Euler(0f, (number % 2 == 0 ? 1 : -1) * 20f * number, 0f) * side.normalized;
        Walk(player.Position + direction * Manners.FollowDistance(Info.Style), distance, player.MovementContext.SmoothedPoseLevel);
    }

    private void Walk(Vector3 wanted, float left, float playerPose)
    {
        var pace = Manners.PaceFor(left, player.IsSprintEnabled, playerPose);
        Bot.SetPose(pace.Pose);
        Bot.Mover.SetTargetMoveSpeed(pace.Speed);
        Bot.Mover.Sprint(pace.Sprint && Bot.CanSprintPlayer, false);
        Bot.Steering?.LookToMovingDirection();
        if (Time.time < _nextPath || (_moving && Bot.Mover.IsMoving && Vector3.Distance(wanted, _target) < 2f))
        {
            return;
        }

        _nextPath = Time.time + 1f;
        _target = wanted;
        var goal = NavMesh.SamplePosition(wanted, out var hit, 3f, NavMesh.AllAreas) ? hit.position : wanted;
        if (Bot.GoToPoint(goal, true, 0.8f) == NavMeshPathStatus.PathInvalid && Order == Order.Follow)
        {
            // The spot beside the player can be behind a wall: the player's own is always reachable from somewhere
            Bot.GoToPoint(player.Position, true, 2f);
        }

        _moving = true;
        _crouched = false;
    }

    private void Halt()
    {
        if (_moving)
        {
            _moving = false;
            Bot.Mover.Sprint(false, false);
            Bot.StopMove();
        }
    }

    /// <summary>Standing still, they look away from the player: someone has to.</summary>
    private void Watch(float pose)
    {
        var crouch = pose < 0.6f;
        if (crouch != _crouched)
        {
            _crouched = crouch;
            Bot.SetPose(crouch ? 0.3f : 1f);
        }

        if (Time.time < _nextLook)
        {
            return;
        }

        _nextLook = Time.time + 4f + number;
        var away = Bot.Position - player.Position;
        away.y = 0f;
        if (away.sqrMagnitude > 0.1f)
        {
            Bot.Steering?.LookToDirection(Quaternion.Euler(0f, UnityEngine.Random.Range(-50f, 50f), 0f) * away.normalized, 90f);
        }
    }

    private bool IsFighting()
    {
        var enemy = Bot.Memory.GoalEnemy;
        return Bot.Memory.IsUnderFire
            || (enemy != null && Manners.Fights(Info.Temper, enemy.IsVisible, false, Time.time - enemy.TimeLastSeenReal, FromPlayer));
    }

    /// <summary>Neither the game's sleep for faraway bots nor ORBIT's errands are for teammates.</summary>
    private void LeaveMeAlone()
    {
        if (Bot.StandBy is { } standBy)
        {
            standBy.CanDoStandBy = false;
            if (standBy.StandByType != BotStandByType.active)
            {
                standBy.StandByType = BotStandByType.active;
            }
        }

        if (_orbitTries < OrbitTries)
        {
            // ORBIT may need a moment before it knows the bot
            _orbitTries = Orbit.Exclude(Bot) ? OrbitTries : _orbitTries + 1;
        }
    }
}
