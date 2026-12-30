using EFT;
using EFT.InventoryLogic;
using Pobratym.Client.Raid;
using Pobratym.Client.Talks;
using UnityEngine;
using UnityEngine.AI;

namespace Pobratym.Client.Team;

/// <summary>
/// One teammate. In a fight the game's brain (or SAIN) is in charge; the rest of the time this class walks them
/// where the player wants.
/// </summary>
internal sealed partial class Mate(BotOwner bot, MateInfo info, int number, Player player)
{
    private const int OrbitTries = 20;
    private Vector3 _post;
    private Vector3 _target;
    private float _nextPath;
    private float _nextLook;
    private float _quietFrom;
    private float _quietUntil;
    private int _orbitTries;
    private bool _moving;
    private float _treatUntil;
    private float _closeSince;
    private float _medicine = info.Medicine;
    private Item? _gift;
    private Action? _given;
    private float _giveUntil;
    private float _nextGive;
    private FoodDrink? _food;
    private EFT.Interactive.LootItem? _foodOnGround;
    private Action? _eaten;
    private float _eatUntil;
    private bool _eating;
    private bool _fought;
    private bool _crouched;
    private CustomNavigationPoint? _cover;
    private bool _settled;
    private bool _hasBody;
    private float _bodyWantedSince;
    private float _nextCare;
    private float _orderedInFight = float.MinValue;
    private bool _comingBack;
    private Vector3 _heading;
    private Vector3 _playerWas;
    private float _nextSpread;
    private float _spreadUntil;
    private float _nextNews;
    private bool _reined;
    private float _toldToShootUntil;
    private CustomNavigationPoint? _spot;
    private float _spotSince;
    private float _nextSpot;
    private float _playerStill;
    private Vector3 _spotFor;
    private string? _threat;
    private float _threatened = float.MinValue;
    private float _threatDistance;
    private float _facingUntil;
    private readonly Headway _headway = new();
    private bool _coming;
    private bool _freeFire;
    private Vector3? _grenade;
    private Vector3 _fledFrom;
    private Vector3? _flank;
    private bool _furious;
    private bool _apart;
    private bool _forming;
    private float _toldNotToShootAt = float.MinValue;
    private Player? _slip;
    private float _slipUntil;
    private Vector3? _task;
    private Vector3 _taskLook;
    private bool _taskFast;
    private Vector3 _guards;
    private float _insistFor = Manners.Insistence;
    private float _nextLevel;
    private float _nextLevelNews;
    private BotsGroup.BotCurrentTactic? _tacticBefore;
    private string? _quarry;
    private float _flankSince;
    private float _ownFightUntil;
    private Vector3? _pin;
    private float _pinSince;
    private float _nextBurst;
    private bool _throws;
    private bool _thrown;
    private float _throwFrom;
    private Vector3 _throwAt;

    public BotOwner Bot { get; } = bot;
    public MateInfo Info { get; } = info;
    public Order Order { get; private set; } = Order.Follow;
    public bool IsGone => Bot == null || Bot.IsDead;
    public bool IsAwake => !IsGone && Bot.BotState == EBotState.Active && Bot.Memory != null && Bot.Mover != null;
    public float FromPlayer => Vector3.Distance(Bot.Position, player.Position);
    public bool Fighting { get; private set; }

    /// <summary>Someone has just shot at the team, or the player has just opened fire.</summary>
    public bool Attacked { get; set; }

    /// <summary>Whether they may shoot now, between what the player chose in the panel and what they said.</summary>
    public bool MayShoot => SlipsAt != null || MayShootByRules;

    private bool MayShootByRules => HoldsFire && !ToldToShoot ? Defends(Bot.Memory.GoalEnemy?.Person?.ProfileId)
        : _furious || Manners.MayShoot(Info.Fire, Attacked, ToldToShoot, Time.time - Bot.Memory.LastTimeHit < 10f)
            // Whatever was chosen in the panel, whoever fires at the team gets an answer
            || Defends(Bot.Memory.GoalEnemy?.Person?.ProfileId);

    /// <summary>Who they are firing at although they should not: see <see cref="Manners.ChanceToSlip"/>.</summary>
    public Player? SlipsAt => _slip != null && Time.time < _slipUntil && _slip.HealthController is { IsAlive: true } ? _slip : null;

    /// <summary>For a few seconds they fire at that one, whatever they were told.</summary>
    public void Slip(Player at, float seconds)
    {
        EndPin();
        (_slip, _slipUntil, _nextBurst) = (at, Time.time + seconds, Time.time + 0.4f);
    }

    public void EndSlip()
    {
        if (_slip != null)
        {
            _slip = null;
            if (!IsGone)
            {
                // Also a burst already begun
                Bot.ShootData?.EndShoot();
            }
        }
    }

    /// <summary>Told to open fire, or to come and help, a moment ago.</summary>
    public bool ToldToShoot => Time.time < _toldToShootUntil;

    /// <summary>Told to shoot at anyone. "Shoot!" in a fight is about that fight, not about a scav who has nothing to do with it.</summary>
    public bool FreeFire => _freeFire && ToldToShoot;

    /// <summary>Seconds since someone last fired at the team or hit one of them; the squad knows.</summary>
    public Func<string?, float> SinceAttackBy { get; init; } = _ => float.MaxValue;

    /// <summary>Metres between someone and the player; the squad knows.</summary>
    public Func<string, float> PlayerFrom { get; init; } = _ => float.MaxValue;

    private bool Defends(string? profileId) => profileId != null && Manners.MayDefend(SinceAttackBy(profileId), PlayerFrom(profileId), Time.time - _toldNotToShootAt);

    /// <summary>
    /// A boss or their guards are shooting at the team: whatever their temper and what was chosen in the panel, all of them fight
    /// with everything they have.
    /// </summary>
    public bool Furious
    {
        get => _furious;
        set
        {
            if (value == _furious)
            {
                return;
            }

            _furious = value;
            if (IsAwake && Bot.Tactic is { } tactic)
            {
                if (value)
                {
                    // The game's own choice between going at the enemy and waiting for them
                    _tacticBefore = tactic.Tactic;
                    tactic.SetTactic(BotsGroup.BotCurrentTactic.Attack, false, 0f);
                }
                else if (_tacticBefore is { } before)
                {
                    tactic.SetTactic(before, false, 0f);
                    _tacticBefore = null;
                }
            }
        }
    }

    /// <summary>Their place in the formation, among the ones who follow.</summary>
    public (Formation Formation, int Rank, int Count) Place { get; set; }

    /// <summary>Walks last and looks back.</summary>
    public bool IsRear { get; set; }

    /// <summary>Degrees from where the player is heading to their place when there is no formation.</summary>
    public float Side { get; set; } = 180f;

    /// <summary>In a fight that the game leads, and not on their way to something the player wants first.</summary>
    public bool Engaged => Fighting && !(_hasBody && Insists());

    /// <summary>Has a part in something the squad does together, such as clearing a room.</summary>
    public bool OnTask => _task != null;

    /// <summary>Where their part wants them.</summary>
    public bool InPlace => _task is { } goal && IsAt(goal, 1.3f);

    /// <summary>On another floor than the player, or on the stairs to it: a few metres through a floor are not close.</summary>
    public bool Apart()
    {
        if (Time.time < _nextLevel)
        {
            return _apart;
        }

        _nextLevel = Time.time + 0.5f;
        var height = player.Position.y - Bot.Position.y;
        var flat = FlatFromPlayer;
        var way = float.PositiveInfinity;
        // Only when height alone doesn't tell
        if (Levels.MayBeApart(height, _apart) && !Levels.IsApart(height, flat, 0f, _apart))
        {
            var path = new NavMeshPath();
            if (NavMesh.CalculatePath(Bot.Position, player.Position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                way = 0f;
                var corners = path.corners;
                for (var i = 1; i < corners.Length; i++)
                {
                    way += Vector3.Distance(corners[i - 1], corners[i]);
                }
            }
        }

        var apart = Levels.IsApart(height, flat, way, _apart);
        if (apart != _apart)
        {
            _apart = apart;
            if (Time.time >= _nextLevelNews || !apart)
            {
                _nextLevelNews = Time.time + 5f;
                Plugin.Logger.LogInfo($"{Info.Name}: {(apart ? "the player is on another level" : "level with the player again")}, {height:0.0} m of height, {flat:0} m on the ground ({Order})");
            }
        }

        return _apart;
    }

    /// <summary>Metres from the player on the ground, whatever the floor.</summary>
    public float FlatFromPlayer
    {
        get
        {
            var apart = Bot.Position - player.Position;
            apart.y = 0f;
            return apart.magnitude;
        }
    }

    /// <summary>Where they were a moment ago, for the log at the end of the raid.</summary>
    public string LastWord { get; private set; } = $"{info.Name} never seen";

    /// <summary>Another teammate stands on top of them.</summary>
    public bool Crowded { get; set; }

    /// <summary>
    /// For the layer in their brain: whether they have an order to carry out now. In a fight the brain is left alone,
    /// except for a while after an order given in the middle of it.
    /// </summary>
    public bool WantsBody => IsAwake && (_grenade != null || InDrill || !IsFighting() || Insists());

    /// <summary>
    /// Without our layer in their brain, asked each time the game's brain is about to think: true to make it wait.
    /// Running from a grenade, from gas or from the BTR is left to it, as it does it well.
    /// </summary>
    public bool HoldBrain()
    {
        var hold = !Minds.HasLayer(Bot.ProfileId) && WantsBody && (_grenade != null || !InDanger());
        if (hold && !_reined)
        {
            _reined = true;
            Plugin.Logger.LogInfo($"{Info.Name}: the order ({Order}) goes before the game's brain, which was at {Doing()}");
            TakeBody();
        }
        else if (!hold && _reined)
        {
            _reined = false;
            LeaveBody();
            if (IsAwake)
            {
                Plugin.Logger.LogInfo($"{Info.Name}: back to the game's brain, {(InDanger() ? "in danger" : "in a fight")}, {FromPlayer:0} m from the player");
                Bot.Brain?.BaseBrain?.CalcActionNextFrame();
            }
        }

        if (hold && _throws && _grenade == null)
        {
            // The game turns them, takes the grenade and throws it, a step at every call
            StepThrow();
        }

        if (hold)
        {
            Bot.DoorOpener?.UpdateDoorInteractionStatus();
        }

        return hold;
    }

    private bool InDanger() =>
        Bot.BewareGrenade?.ShallRunAway() == true || Bot.BewareGas?.ShallRunAway() == true || Bot.BewareBTR?.ShallRunAway() == true;

    private string Doing() => $"{Bot.Brain?.ActiveLayerName()} / {Bot.Brain?.GetLastNode()}";

    public bool HasBody => _hasBody;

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

    /// <summary>Told not to shoot. It lasts until they are told to open fire: meanwhile they only defend the team from whoever fires at it.</summary>
    public bool HoldsFire { get; private set; }

    /// <summary>Told to shut up during a negotiation. Someone too heated takes a while to do it.</summary>
    public bool IsQuiet => Time.time >= _quietFrom && Time.time < _quietUntil;

    /// <summary>Returns false when they refuse: only an order to shut up can be refused.</summary>
    public bool Obey(Order order, Vector3 point)
    {
        if (order == Order.Quiet)
        {
            var heated = UnityEngine.Random.value < Manners.ChanceToKeepShooting(Info.HotHeaded, false);
            _quietFrom = Time.time + (heated ? UnityEngine.Random.Range(8f, 15f) : 0f);
            _quietUntil = Time.time + 180f;
            return !heated;
        }

        // Whatever they are told now, they have come to their senses
        EndSlip();
        if (order is Order.HoldFire or Order.OpenFire)
        {
            _toldToShootUntil = order == Order.OpenFire ? Time.time + 60f : 0f;
            _freeFire = order == Order.OpenFire;
            HoldsFire = order == Order.HoldFire;
            if (HoldsFire)
            {
                _toldNotToShootAt = Time.time;
                Bot.ShootData?.EndShoot();
            }

            return true;
        }

        if (order is Order.Fire or Order.Contact)
        {
            // Not to shoot is a standing order: a report doesn't touch it, and "fire" suspends it only for this fight
            if (order == Order.Fire || !HoldsFire)
            {
                _toldToShootUntil = Math.Max(_toldToShootUntil, Time.time + AfterFight + 15f);
            }

            return true;
        }

        if (order == Order.Heal)
        {
            // They go back to what they were doing afterwards
            _treatUntil = Time.time + 60f;
            _closeSince = 0f;
            return true;
        }

        // A new order comes before going around on their own
        EndDrill("the player gave another order");
        _task = null;
        IsRear &= order == Order.FormUp;
        _treatUntil = 0f;
        _gift = null;
        if (IsEating)
        {
            EndMeal();
        }

        if (order == Order.Help)
        {
            // Come and fight. Whoever was told not to shoot still answers only the ones who fire at the team
            _toldToShootUntil = HoldsFire ? _toldToShootUntil : Time.time + 60f;
        }

        // Someone who helps from nearby fights at once, without coming closer first
        var insist = order != Order.Hold && !(order == Order.Help && FromPlayer < 15f);
        // "Follow me" to someone who is far means the same: first of all, come here
        _coming = order == Order.Come || (order is Order.Follow or Order.Help && (FromPlayer > MateLines.Near || Apart()));
        _forming = order == Order.FormUp;
        // Called back, they break off a fight for longer: everyone has to come
        _insistFor = order is Order.Come or Order.FormUp ? 25f : Manners.Insistence;
        order = order is Order.Help or Order.Come or Order.FormUp ? Order.Follow : order;
        _headway.Rest();
        _comingBack = false;
        Order = order;
        _cover?.SetFree();
        LeaveSpot();
        _cover = order == Order.Cover ? FindCover() : null;
        _post = order is Order.Go or Order.Guard ? point : _cover?.Position ?? Bot.Position;
        _nextPath = 0f;
        _settled = false;
        _orderedInFight = insist && IsFighting() ? Time.time : float.MinValue;
        if (order == Order.Hold)
        {
            Halt();
        }

        return true;
    }

    /// <summary>Their part: go there and look at that, with the weapon already turned to it on the way.</summary>
    /// <param name="fast">Through a doorway or an opening nobody lingers.</param>
    public void Take(Order order, Vector3 goal, Vector3 look, bool fast = false)
    {
        if (_task == null)
        {
            Obey(order, goal);
            // Whoever they were after may be right in there: the order goes before looking for them
            _orderedInFight = Time.time;
            _insistFor = 25f;
        }

        if (_task is not { } before || Vector3.Distance(before, goal) > 0.3f)
        {
            _headway.Rest();
            _nextPath = 0f;
        }

        (Order, _task, _taskLook, _taskFast) = (order, goal, look, fast);
    }

    public void LookAt(Vector3 point) => _taskLook = point;

    /// <summary>Back to following the player.</summary>
    public void EndTask()
    {
        if (_task != null)
        {
            Halt();
            Obey(Order.Follow, default);
        }
    }

    private bool IsAt(Vector3 goal, float within)
    {
        var left = goal - Bot.Position;
        var height = Mathf.Abs(left.y);
        left.y = 0f;
        return left.magnitude < within && height < 1.2f;
    }

    private void CarryOutTask(Vector3 goal)
    {
        var left = Vector3.Distance(Bot.Position, goal);
        if (IsAt(goal, _moving ? 0.6f : 1.2f))
        {
            Halt();
        }
        else
        {
            // At a brisk walk they can still aim; from far away they run
            Walk(goal, left > 12f ? left : _taskFast ? 9f : Math.Min(left, 7f), 1f);
        }

        if (left < 8f || _taskFast)
        {
            Bot.Mover.Sprint(false, false);
            Bot.Steering?.LookToPoint(_taskLook, 220f);
        }
    }

    /// <summary>To stand there and watch that side.</summary>
    public void Guard(Vector3 spot, Vector3 look)
    {
        _guards = look;
        Obey(Order.Guard, spot);
    }

    /// <summary>Someone is attacking the team: reason enough to fight, even before seeing them.</summary>
    public void Threat(string profileId, float distance) => (_threat, _threatened, _threatDistance) = (profileId, Time.time, distance);

    /// <summary>How far whoever is attacking the team is; negative when nobody has for a while.</summary>
    public float ThreatDistance => Time.time - _threatened < 15f ? _threatDistance : -1f;

    /// <summary>How many times they have pulled the trigger in this raid, for the log.</summary>
    public int Shots => Loyalty.ShotsOf(Info.Id);

    /// <summary>For the log.</summary>
    public string InTheFight()
    {
        var enemy = Bot.Memory.GoalEnemy;
        return $"{Info.Name} ({Order}, {(HoldsFire ? MayShoot ? "holding fire, but defending" : "holding fire" : MayShoot ? "free to shoot" : "not allowed to shoot")}, {FromPlayer:0} m away) "
            + $"{(Fighting ? "fights" : "does not fight")}, {(_reined ? "under orders" : $"brain {Doing()}")}, "
            + (enemy == null ? $"no enemy among {Bot.EnemiesController?.EnemyInfos?.Count ?? 0} known"
                : $"on {enemy.Person?.Profile?.Nickname} at {enemy.Distance:0} m, {(enemy.IsVisible ? "in sight" : "not in sight")}{(Bot.ShootData is { Shooting: true } ? ", shooting" : "")}")
            + $", {Shots} shots so far";
    }

    // ---- The drill ----

    public bool IsFlanking => _flank != null;
    public bool IsThrowing => _throws;
    private bool InDrill => _slip != null || _flank != null || _pin != null || _throws;

    /// <summary>Doing something that can't be left halfway.</summary>
    public bool IsBusy => _grenade != null || _slip != null || _throws || _coming || OnTask || IsEating || Time.time < _treatUntil || Bot.Medecine is { Using: true };

    /// <summary>Close enough to the player, and with no fresh order to carry out: only then do they stop by themselves to keep an enemy down.</summary>
    public bool MaySuppress => FromPlayer < Info.Far && Time.time - _orderedInFight >= _insistFor;

    /// <summary>Where they are going around to.</summary>
    public Vector3 Goal => _flank ?? Bot.Position;

    /// <summary>Why they stopped going around, for the log.</summary>
    public string HowItEnded { get; private set; } = "";

    /// <summary>Whether the rules of engagement let them fire at that one.</summary>
    public bool MayShootAt(string profileId) => ToldToShoot || Defends(profileId)
        || (!HoldsFire && Manners.MayShoot(Info.Fire, Attacked, ToldToShoot, Time.time - Bot.Memory.LastTimeHit < 10f));

    public void Flank(Vector3 goal, string enemy)
    {
        EndPin();
        (_flank, _quarry, _flankSince, _nextPath, _moving) = (goal, enemy, Time.time, 0f, false);
        LeaveSpot();
        _headway.Rest();
    }

    /// <summary>Fire at a place where the enemy was, without seeing them.</summary>
    public void Pin(Vector3 place)
    {
        if (_pin == null)
        {
            // Whoever sees someone aims better by themselves, and whoever is hit looks for cover first
            if (Bot.Memory.GoalEnemy is { IsVisible: true } || Time.time - Bot.Memory.LastTimeHit < 3f || !Reaches(place))
            {
                return;
            }

            _pinSince = Time.time;
            _nextBurst = Time.time + 0.6f;
        }

        _pin = place;
    }

    public void EndPin()
    {
        if (_pin != null)
        {
            _pin = null;
            Bot.ShootData?.EndShoot();
        }
    }

    public void Throw(Vector3 place)
    {
        EndPin();
        (_throws, _thrown, _throwFrom, _throwAt) = (true, false, Time.time + 0.8f, place);
    }

    public void EndDrill(string why)
    {
        if (_flank != null)
        {
            (_flank, HowItEnded) = (null, why);
            _moving = false;
            _nextPath = 0f;
            // Now it is their fight, from there: not the moment to run back to the player
            _ownFightUntil = Time.time + 15f;
        }

        if (_throws && !_thrown)
        {
            // Not in their hand yet: whoever it was for may just have agreed to stop
            _throws = false;
            Plugin.Logger.LogInfo($"{Info.Name} keeps the grenade: {why}");
        }

        if (!IsGone)
        {
            EndPin();
        }
    }

    /// <summary>Whether the first thing a shot would meet is near that place, and not the wall in front of them.</summary>
    private bool Reaches(Vector3 place)
    {
        var muzzle = Bot.GetPlayer.PlayerBones.WeaponRoot.position;
        var target = place + Vector3.up * 1.2f;
        return !Physics.Linecast(muzzle, target, out var wall, LayerMask.GetMask("Terrain", "HighPolyCollider"))
            || wall.distance > Vector3.Distance(muzzle, target) * 0.75f;
    }

    /// <summary>Returns false when there is nothing of the drill left to do.</summary>
    private bool CarryOutDrill()
    {
        var hit = Time.time - Bot.Memory.LastTimeHit;
        if (_throws)
        {
            Halt();
            return true;
        }

        if (SlipsAt is { } victim)
        {
            Halt();
            var head = victim.PlayerBones?.Head?.Original is { } bone && bone != null ? bone.position : victim.Position + Vector3.up * 1.6f;
            // On their knees or on their feet
            FireAt(Vector3.Lerp(victim.Position, head, 0.7f));
            return true;
        }

        if (_flank is { } goal)
        {
            var enemy = Bot.Memory.GoalEnemy;
            var left = Vector3.Distance(Bot.Position, goal);
            var why = left < 2f ? "in place"
                : hit < 1f && _flankSince < Time.time - 1f ? "hit on the way"
                : enemy is { IsVisible: true } && enemy.Distance < 35f && Time.time - _flankSince > 2f ? "has the enemy in sight"
                : _quarry != null && !MayShootAt(_quarry) ? "no longer allowed to shoot"
                : null;
            if (why == null)
            {
                Walk(goal, Math.Max(left, 13f), 1f);
                if (_flank != null)
                {
                    return true;
                }
            }
            else
            {
                EndDrill(why);
            }

            Halt();
            return false;
        }

        if (_pin is not { } place)
        {
            return false;
        }

        if (hit < 1.5f || Bot.Memory.GoalEnemy is { IsVisible: true } || Time.time - _pinSince > Roles.PinsFor(Info.Style) || !Reaches(place)
            || Bot.WeaponManager is not { IsReady: true, HaveBullets: true })
        {
            EndPin();
            return false;
        }

        Halt();
        FireAt(place + Vector3.up * 1.2f);
        return true;
    }

    /// <summary>In bursts, as their job wants, with a breath in between.</summary>
    private void FireAt(Vector3 chest)
    {
        Bot.Steering?.LookToPoint(chest);
        var aims = Vector3.Angle(Bot.GetPlayer.LookDirection, chest - Bot.GetPlayer.PlayerBones.WeaponRoot.position) < 5f;
        if (Time.time >= _nextBurst && aims)
        {
            var burst = Roles.BurstOf(Info.Style);
            if (Time.time < _nextBurst + burst.Fire)
            {
                Bot.ShootData?.Shoot();
            }
            else
            {
                Bot.ShootData?.EndShoot();
                _nextBurst = Time.time + UnityEngine.Random.Range(burst.LeastPause, burst.MostPause);
            }
        }
    }

    private void StepThrow()
    {
        if (Bot.WeaponManager?.Grenades is not { } hand)
        {
            _throws = false;
            return;
        }

        if (hand.ThrowindNow)
        {
            _thrown = true;
        }

        // Finished, or never begun
        if ((_thrown && !hand.ThrowindNow) || Time.time > _throwFrom + (_thrown ? 8f : 4f))
        {
            Plugin.Logger.LogInfo($"{Info.Name} {(_thrown ? "has thrown it" : "could not throw it")}");
            _throws = false;
            return;
        }

        if (!_thrown && Time.time >= _throwFrom)
        {
            // Someone may have stepped in front in the meantime
            if (Vector3.Distance(player.Position, _throwAt) < Drill.Blast)
            {
                _throws = false;
                return;
            }

            hand.DoThrow();
        }
    }

    /// <summary>What they would answer to a request for treatment.</summary>
    public Remedy CanTreat() =>
        !Info.Medic ? Remedy.NotAMedic
        : _medicine <= 0f ? Remedy.NoMedicine
        : Treatment.Plan(Wounds(), _medicine).Count == 0 ? Remedy.NoWounds
        : Remedy.Coming;

    /// <summary>Brings something to the player and leaves it at their feet, then goes back to what they were doing. A new order comes first.</summary>
    public void Bring(Item item, Action given) => (_gift, _given, _giveUntil, _nextGive) = (item, given, Time.time + 60f, 0f);

    public bool IsEating => _food != null || _foodOnGround != null;

    /// <summary>Stops to eat or drink something of their own. A fight comes first, and they start again later.</summary>
    public void Eat(FoodDrink food, Action eaten) => (_food, _eaten, _eatUntil, _eating) = (food, eaten, Time.time + 30f, false);

    /// <summary>Goes to what the player has left on the ground for them, and has it there.</summary>
    public void EatFromGround(EFT.Interactive.LootItem food, Action eaten) => (_foodOnGround, _eaten, _eatUntil, _eating) = (food, eaten, Time.time + 40f, false);

    private void HaveMeal()
    {
        if (Time.time > _eatUntil)
        {
            Plugin.Logger.LogInfo($"{Info.Name} could not eat");
            EndMeal();
            return;
        }

        if (_food != null)
        {
            Halt();
            if (_eating || Bot.EatDrinkData is not { } mouth || Bot.WeaponManager is not { IsReady: true } || Bot.Medecine is { Using: true })
            {
                return;
            }

            _eating = true;
            // The game's own way, with the bottle in their hands
            _eatUntil = Time.time + 12f;
            mouth._foodToUse = _food;
            mouth.Apply(new Il2CppSystem.Nullable<int>(), new Action(() => MainThread.Run(() =>
            {
                if (_eating && _food != null)
                {
                    var eaten = _eaten;
                    EndMeal();
                    eaten?.Invoke();
                }
            })));
            return;
        }

        // The player may have taken it back
        if (_foodOnGround == null || _foodOnGround.Item is not { } item)
        {
            EndMeal();
            return;
        }

        var place = _foodOnGround.transform.position;
        var distance = Vector3.Distance(place, Bot.Position);
        if (!_eating && distance > 1.8f)
        {
            Walk(place, distance, 1f);
            return;
        }

        if (!_eating)
        {
            _eating = true;
            _eatUntil = Time.time + 10f;
            _nextGive = Time.time + 2.5f;
            Halt();
            Bot.SetPose(0.4f);
            Bot.Steering?.LookToPoint(place);
        }
        else if (Time.time >= _nextGive)
        {
            Comfort.Common.Singleton<GameWorld>.Instance.DestroyLoot(item.Id);
            var eaten = _eaten;
            EndMeal();
            Bot.SetPose(1f);
            eaten?.Invoke();
        }
    }

    /// <summary>Also halfway, when a fight starts: the weapon goes back in their hands.</summary>
    private void EndMeal()
    {
        var hadHandsFull = _eating && _food != null;
        (_food, _foodOnGround, _eaten, _eating) = (null, null, null, false);
        if (hadHandsFull)
        {
            Bot.WeaponManager?.Selector?.TakeMainWeapon();
        }
    }

    /// <summary>Gives the order they have just carried out: they reached the place they were sent to, or treated the player.</summary>
    public Order Tick()
    {
        if (!IsAwake)
        {
            return Order.None;
        }

        LeaveMeAlone();
        if (SlipsAt == null)
        {
            EndSlip();
        }

        if (_grenade is { } grenade)
        {
            Reins.Hold(this);
            Flee(grenade);
            return Order.None;
        }

        if (!MayShoot)
        {
            // A little longer than the time until the next tick
            Bot.ShootData?.BlockFor(0.6f);
        }

        Minds.Hold(this);
        if (_hasBody && Minds.HasLost(this))
        {
            LeaveBody();
        }

        Fighting = IsFighting();
        if (InDrill && !InDanger() && CarryOutDrill())
        {
            return Order.None;
        }

        TellIfFar();
        if (Fighting && Time.time < _toldToShootUntil)
        {
            // Until the fight is over, and a little longer
            _toldToShootUntil = Math.Max(_toldToShootUntil, Time.time + AfterFight);
        }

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

            if (IsEating)
            {
                EndMeal();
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

        if (_hasBody && !insists && !(OnTask && _taskFast))
        {
            CareForThemselves();
        }

        if (_task is { } task)
        {
            CarryOutTask(task);
            return Order.None;
        }

        if (Time.time < _treatUntil)
        {
            return Treat() ? Order.Heal : Order.None;
        }

        if (_gift != null)
        {
            Give(_gift);
            return Order.None;
        }

        if (IsEating)
        {
            HaveMeal();
            return Order.None;
        }

        if (Order == Order.Follow && _coming)
        {
            if (Apart() || FromPlayer > Manners.Beside(Crowded))
            {
                Walk(player.Position, Math.Max(FromPlayer, _apart ? 9f : 0f), 1f);
                return Order.None;
            }

            _coming = false;
            _orderedInFight = float.MinValue;
            Halt();
            return Order.Come;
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
        Order = Order is Order.Cover or Order.Guard ? Order : Order.Hold;
        Halt();
        if (Order == Order.Guard)
        {
            Watch(1f, _guards - Bot.Position, 20f);
        }
        else
        {
            Watch(0.4f);
        }

        return arrived;
    }

    /// <summary>Seconds after a fight in which "shoot" still counts. With a standing order not to, that one is soon back.</summary>
    private float AfterFight => HoldsFire ? 10f : 60f;

    private bool Insists() => !(OnTask && MayShoot && Bot.Memory.GoalEnemy is { IsVisible: true }) && Manners.Insists(Time.time - _orderedInFight, Bot.Memory.GoalEnemy is { IsVisible: true },
        Bot.Memory.GoalEnemy?.Distance ?? float.MaxValue, Time.time - Bot.Memory.LastTimeHit, _insistFor);

    /// <summary>
    /// With our layer in their brain, only while it is the active one: otherwise something more urgent moves them, like a grenade.
    /// If it never becomes active, orders are given from outside as without BigBrain.
    /// </summary>
    private bool MayMove()
    {
        if (InDanger() && !_hasBody)
        {
            // The game's brain is running from something
            _moving = false;
            _bodyWantedSince = 0f;
            return false;
        }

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

        return Time.time - _bodyWantedSince > 5f && (Minds.GiveUp(this) || Time.time - _bodyWantedSince > 10f);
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
        if (Bot.Medecine is not { } medicine || medicine.Using || reload is { Reloading: true } || _treatUntil > Time.time || _gift != null || IsEating)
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

    private void Give(Item item)
    {
        // It may have ended up in their own weapon in the meantime
        if (Time.time > _giveUntil || !new Kit(Bot.GetPlayer).Carries(item.Id))
        {
            Plugin.Logger.LogInfo($"{Info.Name} could not hand over {Kit.NameOf(item)}");
            _gift = null;
            return;
        }

        var distance = FromPlayer;
        if (distance > 2.2f)
        {
            Walk(player.Position, distance, 1f);
            return;
        }

        Halt();
        Bot.Steering?.LookToPoint(player.Position);
        if (Time.time < _nextGive)
        {
            return;
        }

        // The game refuses while the hands are busy
        _nextGive = Time.time + 1.5f;
        Bot.GetPlayer.InventoryController.ThrowItem(item, false, new Action<Comfort.Common.IResult>(result =>
        {
            var done = result is { Succeed: true };
            MainThread.Run(() =>
            {
                if (done && _gift?.Id == item.Id)
                {
                    _gift = null;
                    _given?.Invoke();
                }
            });
        }));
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
        var walked = player.Position - _playerWas;
        walked.y = 0f;
        if (walked.sqrMagnitude > 9f || _heading == Vector3.zero)
        {
            // Where the player is going, not where they look: turning around must not make everyone run
            _heading = _playerWas == Vector3.zero || walked.sqrMagnitude > 900f ? player.Transform.rotation * Vector3.forward : walked.normalized;
            _heading.y = 0f;
            _playerWas = player.Position;
        }

        if (Crowded && !_moving && Time.time >= _nextSpread)
        {
            _nextSpread = Time.time + 8f;
            _spreadUntil = Time.time + 3f;
        }

        if (_spot != null && Vector3.Distance(player.Position, _spotFor) > 4f)
        {
            LeaveSpot();
        }

        // Next to them on the stairs is close enough: there is no room for everyone
        if (Apart() && distance > 2.5f)
        {
            // Straight to the player: the place behind them could be on the floor above, or beyond the railing
            LeaveSpot();
            Walk(player.Position, Math.Max(distance, 9f), player.MovementContext.SmoothedPoseLevel);
            return;
        }

        if (Place.Formation != Formation.Free && KeepPlace())
        {
            return;
        }

        if (Roles.Overwatches(Info.Style) && !IsRear && KeepOverwatch())
        {
            return;
        }

        // Their own place may be further than where they usually follow
        var near = _spot == null ? Info.Near : Manners.Roams(Info.Initiative, Info.Near);
        if (!Manners.ShouldCatchUp(near, distance, _moving) && Time.time >= _spreadUntil)
        {
            _orderedInFight = float.MinValue;
            if (!Settle())
            {
                Halt();
                Watch(player.MovementContext.SmoothedPoseLevel, IsRear ? -_heading : default, IsRear ? 25f : 50f);
            }

            return;
        }

        LeaveSpot();

        // Each one has their own place behind the player, out of the line of fire and not on top of the others
        var direction = Quaternion.Euler(0f, IsRear ? 180f : Side, 0f) * _heading.normalized;
        Walk(PlaceNear(direction * Info.Near), distance, player.MovementContext.SmoothedPoseLevel);
    }

    /// <summary>In formation each one goes to their exact place. False where there is no room for it.</summary>
    private bool KeepPlace()
    {
        var facing = Quaternion.LookRotation(_heading);
        if (!HasRoom(Place.Formation, out var place) && (Place.Formation == Formation.Column || !HasRoom(Formation.Column, out place)))
        {
            return false;
        }

        LeaveSpot();
        var left = Vector3.Distance(Bot.Position, place);
        if (Formations.ShouldMove(left, _moving))
        {
            Walk(place, left, player.MovementContext.SmoothedPoseLevel);
            return true;
        }

        if (_forming)
        {
            _forming = false;
            Plugin.Logger.LogInfo($"{Info.Name} is in formation");
        }

        _orderedInFight = float.MinValue;
        Halt();
        Watch(player.MovementContext.SmoothedPoseLevel, Quaternion.Euler(0f, IsRear ? 180f : Formations.Watches(Place.Formation, Place.Rank, Place.Count), 0f) * _heading, 25f);
        return true;

        // Near a wall a line or a wedge becomes a column by itself
        bool HasRoom(Formation formation, out Vector3 at)
        {
            var (right, back) = Formations.Place(formation, Place.Rank, Place.Count);
            var offset = facing * new Vector3(right, 0f, -back);
            at = PlaceNear(offset);
            var reached = at - player.Position;
            reached.y = 0f;
            return reached.magnitude > offset.magnitude * 0.6f;
        }
    }

    /// <summary>As far that way as one can walk from the player without leaving the floor or the stairs they are on.</summary>
    private Vector3 PlaceNear(Vector3 offset)
    {
        if (!NavMesh.SamplePosition(player.Position, out var here, 1.5f, NavMesh.AllAreas) || !NavMesh.Raycast(here.position, here.position + offset, out var edge, NavMesh.AllAreas))
        {
            return player.Position + offset;
        }

        return edge.distance > 2f ? edge.position - offset.normalized * 0.5f : here.position;
    }

    /// <summary>
    /// While the player stands still, the ones with some initiative take a place of their own nearby.
    /// Returns true while they walk to it.
    /// </summary>
    private bool Settle()
    {
        var room = Manners.Roams(Info.Initiative, Info.Near);
        if (room == 0f || PlayerStill() < 4f)
        {
            return false;
        }

        if ((_spot == null || Time.time - _spotSince > Manners.Restless(Info.Initiative)) && Time.time >= _nextSpot)
        {
            _nextSpot = Time.time + 5f;
            // Each on their own side, a different one every time
            var side = Quaternion.Euler(0f, Side + UnityEngine.Random.Range(-70f, 70f), 0f) * _heading.normalized;
            var found = Bot.Covers?.GetFreeClosePoint(player.Position + side * room * 0.7f, 0f);
            if (found != null && found.Id != _spot?.Id && Vector3.Distance(found.Position, player.Position) < room && Mathf.Abs(found.Position.y - player.Position.y) < 1.5f)
            {
                LeaveSpot();
                found.SetOwner(Bot);
                _spot = found;
                _spotSince = Time.time;
                _spotFor = player.Position;
            }
        }

        // One they can't reach is not worth insisting on
        if (_spot == null || Time.time - _spotSince > 15f)
        {
            return false;
        }

        var left = Vector3.Distance(Bot.Position, _spot.Position);
        if (left < 1.5f)
        {
            return false;
        }

        Walk(_spot.Position, left, player.MovementContext.SmoothedPoseLevel);
        return true;
    }

    /// <summary>Seconds since the player last moved.</summary>
    private float PlayerStill()
    {
        if (_playerStill == 0f || player.Velocity.sqrMagnitude > 0.2f)
        {
            _playerStill = Time.time;
        }

        return Time.time - _playerStill;
    }

    private void LeaveSpot()
    {
        _spot?.SetFree();
        _spot = null;
        _perch = null;
    }

    private void Walk(Vector3 wanted, float left, float playerPose)
    {
        var pace = Manners.PaceFor(left, player.IsSprintEnabled, playerPose);
        Bot.SetPose(pace.Pose);
        Bot.Mover.SetTargetMoveSpeed(pace.Speed);
        if (Order is Order.Follow or Order.Come && FromPlayer > 20f)
        {
            CatchBreath();
        }

        Bot.Mover.Sprint(pace.Sprint && Bot.CanSprintPlayer && Bot.Medecine is not { Using: true }, false);
        if (IsRear && !pace.Sprint && _heading != Vector3.zero)
        {
            // Walking backwards; when they fall behind they turn and run
            Bot.Steering?.LookToDirection(-_heading, 120f);
        }
        else
        {
            Bot.Steering?.LookToMovingDirection();
        }

        if (Bot.Medecine is { Using: true })
        {
            // Slow because they are bandaging themselves
            _headway.Rest();
        }

        var way = _headway.Judge(new(Bot.Position.x, Bot.Position.y, Bot.Position.z), Time.time);
        if (way != WayOut.None)
        {
            if (_flank != null)
            {
                EndDrill("no way through");
                return;
            }

            Plugin.Logger.LogInfo($"{Info.Name} is stuck {FromPlayer:0} m from the player ({Order}): {way}");
            if (way == WayOut.BringBack && Order == Order.Follow && BringBack())
            {
                return;
            }

            Bot.StopMove();
            _moving = false;
            _nextPath = 0f;
        }

        if (Time.time < _nextPath || (_moving && Bot.Mover.IsMoving && Vector3.Distance(wanted, _target) < 2f))
        {
            return;
        }

        _nextPath = Time.time + 1f;
        _target = wanted;
        var goal = NavMesh.SamplePosition(wanted, out var hit, 3f, NavMesh.AllAreas) ? hit.position : wanted;
        // A way that ends halfway leaves them standing where it ends
        if ((way != WayOut.None || Bot.GoToPoint(goal, true, 0.8f) != NavMeshPathStatus.PathComplete) && Order == Order.Follow && _flank == null)
        {
            // The spot beside the player can be behind a wall: the player's own is always reachable from somewhere
            Bot.GoToPoint(player.Position, true, 2f);
        }

        _moving = true;
        _crouched = false;
    }

    /// <summary>
    /// The last resort for someone no way leads out for: a short distance behind the player, only when the player can see
    /// neither where they are nor where they appear, and nobody is fighting them.
    /// </summary>
    private bool BringBack()
    {
        if ((FromPlayer < 20f && !_apart) || Bot.Memory.GoalEnemy is { IsVisible: true } || Seen(Bot.Position))
        {
            return false;
        }

        for (var i = 0; i < 12; i++)
        {
            var side = Quaternion.Euler(0f, 180f + (i % 2 == 0 ? 1 : -1) * 15f * ((i + 1) / 2) + number * 10f, 0f) * (player.Transform.rotation * Vector3.forward);
            side.y = 0f;
            var wanted = player.Position + side.normalized * (12f + i % 3 * 4f);
            if (!NavMesh.SamplePosition(wanted, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - player.Position.y) > 2f || Seen(hit.position))
            {
                continue;
            }

            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(hit.position, player.Position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            Plugin.Logger.LogInfo($"{Info.Name} had no way out {FromPlayer:0} m from the player, and is put {Vector3.Distance(hit.position, player.Position):0} m behind them");
            Bot.StopMove();
            Bot.GetPlayer.Teleport(hit.position, true);
            _headway.Rest();
            _moving = false;
            _nextPath = Time.time + 0.5f;
            return true;
        }

        return false;
    }

    private bool Seen(Vector3 place)
    {
        var eyes = player.PlayerBones.Head.Original.position;
        var solid = LayerMask.GetMask("Terrain", "HighPolyCollider");
        return !Physics.Linecast(eyes, place + Vector3.up * 1.7f, solid) || !Physics.Linecast(eyes, place + Vector3.up * 0.6f, solid);
    }

    /// <summary>
    /// A grenade that can reach them; null when there is none. Nothing comes before it: neither an order nor a fight.
    /// The game's own flight was cut short by the orders in the raid of 0.20.0, so this one doesn't depend on its brain.
    /// </summary>
    /// <returns>True when they have only just noticed it.</returns>
    public bool Beware(Vector3? grenade)
    {
        var isNew = grenade != null && _grenade == null;
        if (grenade == null && _grenade != null)
        {
            // Back to what they were doing
            _moving = false;
            _nextPath = 0f;
            _headway.Rest();
            if (IsAwake)
            {
                Bot.Mover.Sprint(false, false);
                Plugin.Logger.LogInfo($"{Info.Name}: no grenade any more, back to {Order}");
            }
        }

        _grenade = grenade;
        if (isNew)
        {
            Plugin.Logger.LogInfo($"{Info.Name} runs from a grenade {Vector3.Distance(grenade!.Value, Bot.Position):0} m away");
            _fledFrom = Vector3.positiveInfinity;
            EndDrill("a grenade");
            if (IsEating)
            {
                EndMeal();
            }
        }

        return isNew;
    }

    private void Flee(Vector3 grenade)
    {
        Bot.SetPose(1f);
        Bot.Mover.SetTargetMoveSpeed(1f);
        Bot.Mover.Sprint(Bot.CanSprintPlayer, false);
        Bot.Steering?.LookToMovingDirection();
        // It may still be rolling
        if (Bot.Mover.IsMoving && Vector3.Distance(grenade, _fledFrom) < 3f)
        {
            return;
        }

        _fledFrom = grenade;
        var best = Vector3.zero;
        var least = float.MaxValue;
        for (var i = 0; i < 16; i++)
        {
            foreach (var far in new[] { 6f, 14f })
            {
                var wanted = Bot.Position + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * far;
                if (!NavMesh.SamplePosition(wanted, out var hit, 1.5f, NavMesh.AllAreas) || NavMesh.Raycast(Bot.Position, hit.position, out _, NavMesh.AllAreas)
                    || GrenadeSense.IsDanger(grenade, hit.position))
                {
                    continue;
                }

                // The shortest run, unless it goes past the grenade
                var cost = far + (Vector3.Angle(hit.position - Bot.Position, grenade - Bot.Position) < 60f ? 20f : 0f);
                if (cost < least)
                {
                    (best, least) = (hit.position, cost);
                }
            }
        }

        if (least == float.MaxValue)
        {
            var away = Bot.Position - grenade;
            away.y = 0f;
            best = Bot.Position + (away.sqrMagnitude < 0.1f ? Vector3.forward : away.normalized) * 15f;
            best = NavMesh.SamplePosition(best, out var hit, 8f, NavMesh.AllAreas) ? hit.position : best;
        }

        _moving = true;
        Bot.GoToPoint(best, true, 0.5f);
    }

    private void Halt()
    {
        _headway.Rest();
        if (_moving)
        {
            _moving = false;
            Bot.Mover.Sprint(false, false);
            Bot.StopMove();
        }
    }

    /// <summary>Standing still, they look away from the player: someone has to.</summary>
    /// <param name="side">Where to look, if it has been decided.</param>
    /// <param name="sweep">Degrees by which the look wanders on both sides.</param>
    private void Watch(float pose, Vector3 side = default, float sweep = 50f)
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
        var away = side != default ? side : (_cover ?? _spot) is { } wall ? wall.ToWallVector : Bot.Position - player.Position;
        away.y = 0f;
        if (away.sqrMagnitude > 0.1f)
        {
            Bot.Steering?.LookToDirection(Quaternion.Euler(0f, UnityEngine.Random.Range(-sweep, sweep), 0f) * away.normalized, 90f);
        }
    }

    private bool IsFighting()
    {
        // Around the player, or around the place they were told to keep. On the way there nothing is too far
        var fromPost = Order == Order.Follow || Time.time < _treatUntil ? FromPlayer : _settled ? Vector3.Distance(Bot.Position, _post) : 0f;
        _comingBack = Time.time >= _ownFightUntil && Manners.ComesBack(_furious ? Math.Max(Info.Far, Manners.Leash("Aggressive")) : Info.Far, fromPost, _comingBack);
        var enemy = Bot.Memory.GoalEnemy;
        // With no permission to shoot, an enemy in sight is no reason to leave the player
        var sees = enemy is { IsVisible: true } && MayShoot;
        var sinceThreat = Time.time - _threatened;
        if (Manners.MustFace(sees, sinceThreat < 10f && enemy?.Person?.ProfileId == _threat, enemy?.Distance ?? float.MaxValue))
        {
            // Someone behind a corner for an instant is still there: in the raid of 0.18.0 they entered and left the fight at every blink
            _facingUntil = Time.time + 4f;
        }

        return Manners.Fights(_furious ? "Aggressive" : Info.Temper, sees, Bot.Memory.IsUnderFire,
            enemy == null || !MayShoot ? float.MaxValue : Math.Min(sinceThreat, Time.time - enemy.TimeLastSeenReal), _comingBack,
            enemy != null && MayShoot && Time.time < _facingUntil);
    }

    /// <summary>Someone left behind by a running player would never catch up if they had to stop for breath.</summary>
    private void CatchBreath()
    {
        if (Bot.GetPlayer.Physical?.Stamina is { NormalValue: < 0.5f } breath && breath.TotalCapacity is { } capacity)
        {
            breath.Current = capacity.Value;
        }
    }

    /// <summary>For whoever reads the log after a raid: why someone who should be close isn't.</summary>
    private void TellIfFar()
    {
        LastWord = $"{Info.Name} {FromPlayer:0} m from the player";
        if (Order != Order.Follow || FromPlayer < 25f || Time.time < _nextNews)
        {
            return;
        }

        _nextNews = Time.time + 5f;
        var enemy = Bot.Memory.GoalEnemy;
        Plugin.Logger.LogInfo($"{Info.Name} follows but is {FromPlayer:0} m away: {(_hasBody ? "under orders" : "led by the game")}, "
            + $"{(Fighting ? "fighting" : "not fighting")}, {(Bot.Mover.IsMoving ? "moving" : "still")}, under fire {Bot.Memory.IsUnderFire}, "
            + $"{(Bot.CanSprintPlayer ? "can sprint" : "cannot sprint")}, breath {Bot.GetPlayer.Physical?.Stamina?.NormalValue ?? -1f:0.0}, "
            + $"enemy {(enemy == null ? "none" : $"{enemy.Distance:0} m, seen {enemy.IsVisible}")}, brain {Doing()}");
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
