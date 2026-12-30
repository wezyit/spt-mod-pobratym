using EFT;
using EFT.InventoryLogic;
using Pobratym.Client.Team;
using UnityEngine;
using UnityEngine.AI;

namespace Pobratym.Client.Raid;

/// <summary>
/// A scav who surrendered: throws away the weapons and raises the hands. Some then come up to whoever they surrendered to,
/// the others get down where they are. Both stay there until let go.
/// </summary>
/// <param name="to">Who they surrendered to.</param>
/// <param name="comes">They stay on their feet and come forward.</param>
internal sealed class Captive(BotOwner bot, Player to, bool comes)
{
    /// <summary>Metres from the other one at which they stop: out of reach, close enough to talk.</summary>
    private const float Near = 4.5f;
    private const float WalkSeconds = 30f;
    private const int MaxTries = 4;
    private static readonly EquipmentSlot[] Weapons =
        [EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster];

    private readonly HashSet<EquipmentSlot> _toDrop = [.. Weapons];
    private float _nextDrop = Time.time + 0.8f;
    private int _tries;
    private bool _comes = comes;
    private bool _walking;
    private bool _arrived;
    private bool _kneels;
    private float _walkUntil;
    private float _nextStep;
    private int _dead;
    private float _hurtBefore = bot.Memory?.LastTimeHit ?? 0f;

    public BotOwner Bot { get; } = bot;
    public Player To => to;

    public bool IsGone => Bot == null || Bot.IsDead;

    public void Begin()
    {
        Bot.ShootData?.EndShoot();
        Bot.Mover.Sprint(false, false);
        Bot.Mover.Stop();
        Freeze();
    }

    /// <summary>They have been told again. Whoever is still coming forward does it once there.</summary>
    public void Kneel()
    {
        _kneels = true;
        if (_comes)
        {
            Plugin.Logger.LogInfo($"{Bot.Profile.Info.Nickname} gets down{(_arrived ? "" : ", once there")}");
        }
    }

    public void GiveLoot()
    {
        // The backpack is worth the most; whoever has none gives up the rig
        _toDrop.Add(Holds(EquipmentSlot.Backpack) ? EquipmentSlot.Backpack : EquipmentSlot.TacticalVest);
        _nextDrop = Math.Max(_nextDrop, Time.time + 0.5f);
        _tries = 0;
    }

    public void Tick()
    {
        // The hands are needed to throw things away
        if (Finish() || Time.time < _nextDrop - 0.5f)
        {
            RaisedHands.Lower(Bot.GetPlayer);
        }
        else
        {
            RaisedHands.Raise(Bot.GetPlayer);
            if (_comes && !_arrived && Walk())
            {
                return;
            }
        }

        Freeze();
        Bot.GetPlayer.MovementContext.SetPoseLevel(_comes && !(_kneels && _arrived) ? 1f : 0f, false);
        Gaze.Turn(Bot, to);
    }

    /// <summary>The legs are the game's, which must be awake for that; only its brain is held.</summary>
    /// <returns>False when there is nowhere left to go.</returns>
    private bool Walk()
    {
        var away = to.Position - Bot.Position;
        if (!_walking)
        {
            _walking = true;
            _walkUntil = Time.time + WalkSeconds;
            Bot.StandBy.StandByType = BotStandByType.active;
            Orbit.Exclude(Bot);
            Bot.SetPose(1f);
            Plugin.Logger.LogInfo($"{Bot.Profile.Info.Nickname} comes forward with the hands up, {away.magnitude:0} m to go, holding {Kit.InHands(Bot.GetPlayer)}");
        }

        if (Bot.Memory is { } memory && memory.LastTimeHit > _hurtBefore)
        {
            // Under fire nobody goes on walking
            _comes = false;
            return Arrive("was hit on the way");
        }

        if (away.magnitude <= Near || Time.time > _walkUntil || _dead > 3)
        {
            return Arrive(away.magnitude <= Near ? "has arrived" : _dead > 3 ? "finds no way" : "stops halfway");
        }

        Reins.Pause(Bot, 0.5f);
        Gaze.Face(Bot, 0.5f, to);
        Bot.Mover.SetTargetMoveSpeed(0.45f);
        if (Time.time < _nextStep)
        {
            return true;
        }

        _nextStep = Time.time + 1.5f;
        var goal = to.Position - away.normalized * (Near - 1f);
        var found = NavMesh.SamplePosition(goal, out var hit, 2.5f, NavMesh.AllAreas)
            && Bot.GoToPoint(hit.position, true, 1f) == NavMeshPathStatus.PathComplete;
        _dead = found ? 0 : _dead + 1;
        return true;
    }

    private bool Arrive(string how)
    {
        _arrived = true;
        Plugin.Logger.LogInfo($"{Bot.Profile.Info.Nickname} {how}, {Vector3.Distance(Bot.Position, to.Position):0} m away");
        Reins.Resume(Bot);
        Bot.StopMove();
        return false;
    }

    /// <summary>Also after they have been let go: one who had surrendered was told to leave at once, kept the gun, and shot the player with it.</summary>
    /// <returns>False when there is nothing more to throw away.</returns>
    public bool Finish()
    {
        if (_toDrop.Count == 0 || Time.time < _nextDrop)
        {
            return _toDrop.Count > 0;
        }

        if (_toDrop.RemoveWhere(slot => !Holds(slot)) > 0)
        {
            _tries = 0;
        }

        if (_toDrop.Count == 0)
        {
            return false;
        }

        // One item at a time: the game refuses a new throw while the hands are still busy with the last one
        var next = _toDrop.Min();
        if (++_tries > MaxTries)
        {
            Plugin.Logger.LogWarning($"{Bot.Profile.Info.Nickname} could not drop {next}");
            _toDrop.Remove(next);
            _tries = 0;
            return _toDrop.Count > 0;
        }

        _nextDrop = Time.time + 1.2f;
        // Their eyes look out of the weapon in their hands: once it is on the ground, whoever takes it would take them too
        Senses.LookFromBody(Bot);
        Bot.GetPlayer.InventoryController.ThrowItem(ItemIn(next)!, false, new Action<Comfort.Common.IResult>(_ => { }));
        return true;
    }

    public void Release()
    {
        if (IsGone)
        {
            return;
        }

        RaisedHands.Lower(Bot.GetPlayer);
        Reins.Resume(Bot);
        Gaze.Drop(Bot);
        Bot.StandBy.CanDoStandBy = true;
        Bot.StandBy.StandByType = BotStandByType.active;
        Bot.GetPlayer.MovementContext.SetPoseLevel(1f, false);
    }

    // The game's own "sleep" for faraway bots: the body stays, but the bot stops thinking
    private void Freeze()
    {
        Bot.StandBy.CanDoStandBy = false;
        Bot.StandBy.StandByType = BotStandByType.paused;
    }

    private bool Holds(EquipmentSlot slot) => ItemIn(slot) != null;

    private Item? ItemIn(EquipmentSlot slot) => Bot.GetPlayer.InventoryController.Inventory.Equipment.GetSlot(slot)?.ContainedItem;
}
