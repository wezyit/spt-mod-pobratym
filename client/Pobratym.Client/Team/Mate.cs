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
    private float _treatUntil;
    private float _closeSince;
    private float _medicine = Treatment.Supply;
    private bool _fought;
    private bool _crouched;
    private CustomNavigationPoint? _cover;
    private bool _settled;
    private bool _hasBody;
    private float _bodyWantedSince;
    private float _nextCare;
    private float _orderedInFight = float.MinValue;

    public BotOwner Bot { get; } = bot;
    public MateInfo Info { get; } = info;
    public Order Order { get; private set; } = Order.Follow;
    public bool IsGone => Bot == null || Bot.IsDead;
    public bool IsAwake => !IsGone && Bot.BotState == EBotState.Active && Bot.Memory != null && Bot.Mover != null;
    public float FromPlayer => Vector3.Distance(Bot.Position, player.Position);
    public bool Fighting { get; private set; }

    /// <summary>
    /// For the layer in their brain: whether they have an order to carry out now. In a fight the brain is left alone,
    /// except for a while after an order given in the middle of it.
    /// </summary>
    public bool WantsBody => IsAwake && (!IsFighting() || Insists());

    public void TakeBody()
    {
        _hasBody = true;
        _nextPath = 0f;
        // Whatever the game had started ends here
        _moving = false;
        _crouched = false;
        Bot.ShootData?.EndShoot();
        Bot.StopMove();
        Bot.SetPose(1f);
    }

    public void LeaveBody()
    {
        _hasBody = false;
        _moving = false;
        if (IsAwake)
        {
            Bot.Mover.Sprint(false, false);
        }
    }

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

        if (order == Order.Heal)
        {
            // They go back to what they were doing afterwards
            _treatUntil = Time.time + 60f;
            _closeSince = 0f;
            return true;
        }

        _treatUntil = 0f;
        Order = order;
        _cover?.SetFree();
        _cover = order == Order.Cover ? FindCover() : null;
        _post = order == Order.Go ? point : _cover?.Position ?? Bot.Position;
        _nextPath = 0f;
        _settled = false;
        _orderedInFight = order != Order.Hold && IsFighting() ? Time.time : float.MinValue;
        if (order == Order.Hold)
        {
            Halt();
        }

        return true;
    }

    /// <summary>Whether a bullet has reached them since they were told to hold fire: then nobody can ask them to go on.</summary>
    public bool WasHitWhileHolding => HoldsFire && Bot.Memory.LastTimeHit > _toldToHoldFire;

    public void ReleaseFire() => HoldsFire = false;

    /// <summary>What they would answer to a request for treatment.</summary>
    public Remedy CanTreat() =>
        !Info.Medic ? Remedy.NotAMedic
        : _medicine <= 0f ? Remedy.NoMedicine
        : Treatment.Plan(Wounds(), _medicine).Count == 0 ? Remedy.NoWounds
        : Remedy.Coming;

    /// <summary>Gives the order they have just carried out: they reached the place they were sent to, or treated the player.</summary>
    public Order Tick()
    {
        if (!IsAwake)
        {
            return Order.None;
        }

        LeaveMeAlone();
        if (HoldsFire)
        {
            // A little longer than the time until the next tick
            Bot.ShootData?.BlockFor(0.6f);
        }

        Fighting = IsFighting();
        var insists = Fighting && _hasBody && Insists();
        if (Fighting && !insists)
        {
            if (!_fought)
            {
                // The brain takes over from a walk it did not start
                _fought = true;
                _moving = false;
                Bot.Mover.Sprint(false, false);
                Bot.SetPose(1f);
            }

            _closeSince = 0f;
            _bodyWantedSince = 0f;
            return Order.None;
        }

        _fought = false;
        if (!MayMove())
        {
            return Order.None;
        }

        if (Bot.PatrollingData is { Status: not PatrolStatus.pause } patrol)
        {
            patrol.Pause();
        }

        if (_hasBody && !insists)
        {
            CareForThemselves();
        }

        if (Time.time < _treatUntil)
        {
            return Treat() ? Order.Heal : Order.None;
        }

        if (Order == Order.Follow)
        {
            Follow();
            return Order.None;
        }

        var left = Vector3.Distance(Bot.Position, _post);
        if (left > (_moving || !_settled ? 1.5f : 4f))
        {
            Walk(_post, left, 1f);
            return Order.None;
        }

        var arrived = !_settled && Order is Order.Go or Order.Cover ? Order : Order.None;
        _settled = true;
        _orderedInFight = float.MinValue;
        Order = Order == Order.Cover ? Order.Cover : Order.Hold;
        Halt();
        Watch(0.4f);
        return arrived;
    }

    private bool Insists() => Manners.Insists(Time.time - _orderedInFight, Bot.Memory.GoalEnemy is { IsVisible: true },
        Bot.Memory.GoalEnemy?.Distance ?? float.MaxValue, Time.time - Bot.Memory.LastTimeHit);

    /// <summary>
    /// With our layer in their brain, only while it is the active one: otherwise something more urgent moves them, like a grenade.
    /// If it never becomes active, orders are given from outside as without BigBrain.
    /// </summary>
    private bool MayMove()
    {
        if (_hasBody || !Minds.HasLayer(Bot.ProfileId))
        {
            _bodyWantedSince = 0f;
            return true;
        }

        if (_bodyWantedSince == 0f)
        {
            _bodyWantedSince = Time.time;
            _moving = false;
        }

        return Time.time - _bodyWantedSince > 10f;
    }

    /// <summary>What the game's brain does in quiet moments, and can't do while the orders have its place.</summary>
    private void CareForThemselves()
    {
        if (Time.time < _nextCare)
        {
            return;
        }

        _nextCare = Time.time + 2f;
        var reload = Bot.WeaponManager?.Reload;
        if (Bot.Medecine is not { } medicine || medicine.Using || reload is { Reloading: true } || _treatUntil > Time.time)
        {
            return;
        }

        if (medicine.FirstAid is { Have2Do: true } aid && aid.ShallStartUse())
        {
            Bot.Mover.Sprint(false, false);
            aid.TryApplyToCurrentPart();
            _nextCare = Time.time + 5f;
        }
        else if (reload != null && Bot.WeaponManager!.IsReady && reload.BulletCount < reload.MaxBulletCount * 0.6f)
        {
            reload.TryReload();
            _nextCare = Time.time + 6f;
        }
    }

    /// <summary>The nearest cover that nobody has taken; null when there is none around, and then they crouch where they are.</summary>
    private CustomNavigationPoint? FindCover()
    {
        var point = Bot.Covers?.GetFreeClosePoint(Bot.Position, 0f) ?? Bot.Covers?.GetClosestPoint(Bot.Position);
        if (point == null || Vector3.Distance(point.Position, Bot.Position) > 30f)
        {
            return null;
        }

        point.SetOwner(Bot);
        return point;
    }

    /// <summary>Comes close, kneels for a few seconds and treats the player. Returns true when it is done.</summary>
    private bool Treat()
    {
        var distance = FromPlayer;
        if (distance > (_closeSince > 0f ? 3.5f : 2.2f))
        {
            _closeSince = 0f;
            Walk(player.Position, distance, 1f);
            return false;
        }

        Halt();
        if (_closeSince == 0f)
        {
            _closeSince = Time.time;
            _crouched = true;
            Bot.SetPose(0.3f);
        }

        Bot.Steering?.LookToPoint(player.Position + Vector3.up);
        if (Time.time - _closeSince < Treatment.Seconds)
        {
            return false;
        }

        _treatUntil = 0f;
        var health = player.ActiveHealthController;
        foreach (var care in Treatment.Plan(Wounds(), _medicine))
        {
            var part = (EBodyPart)care.Part;
            if (care.Restore)
            {
                health.FullRestoreBodyPart(part);
            }

            health.RemoveNegativeEffects(part);
            health.RemoveBleedingEffects(part);
            if (care.Points > 0f && !care.Restore)
            {
                health.Heal(part, care.Points);
            }

            _medicine -= care.Cost;
        }

        return true;
    }

    private Wound[] Wounds()
    {
        var health = player.ActiveHealthController;
        return [.. Enumerable.Range(0, (int)EBodyPart.Common).Select(part =>
        {
            var points = health.GetBodyPartHealth((EBodyPart)part);
            return new Wound(part, points.Current, points.Maximum, health.IsBodyPartBroken((EBodyPart)part));
        })];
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
        Bot.Mover.Sprint(pace.Sprint && Bot.CanSprintPlayer && Bot.Medecine is not { Using: true }, false);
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
        // Behind cover, towards what it covers from
        var away = _cover != null ? _cover.ToWallVector : Bot.Position - player.Position;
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
