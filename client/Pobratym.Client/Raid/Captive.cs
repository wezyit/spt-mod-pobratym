using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>A scav who surrendered: throws away the weapons, crouches and stays there until let go.</summary>
internal sealed class Captive(BotOwner bot)
{
    private const int MaxTries = 4;
    private static readonly EquipmentSlot[] Weapons =
        [EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster];

    private readonly HashSet<EquipmentSlot> _toDrop = [.. Weapons];
    private float _nextDrop = Time.time + 0.8f;
    private int _tries;

    public BotOwner Bot { get; } = bot;

    public bool IsGone => Bot == null || Bot.IsDead;

    public void Begin()
    {
        Bot.ShootData?.EndShoot();
        Bot.Mover.Sprint(false, false);
        Bot.Mover.Stop();
        Freeze();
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
        Freeze();
        Bot.GetPlayer.MovementContext.SetPoseLevel(0f, false);
        Gaze.Turn(Bot);
        Finish();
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
