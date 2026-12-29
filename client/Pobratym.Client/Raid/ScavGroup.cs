using EFT;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>
/// One group of scavs and what it thinks of the player. The game decides hostility for whole groups,
/// so a truce is always with the group.
/// </summary>
internal sealed class ScavGroup(BotsGroup group, Player player)
{
    private const string Reason = "Pobratym";
    private float _truceStart;
    private bool _wasEnemy;

    public BotsGroup Group { get; } = group;
    public bool Truce { get; private set; }
    /// <summary>While the player is speaking the group may hold fire; this is when it stops waiting.</summary>
    public float ListenUntil { get; private set; }
    public float NextListen { get; set; }
    public float NextAnswer { get; set; }
    public int Refusals { get; set; }
    public int FriendsKilled { get; set; }
    public bool HoldsFire => Truce || ListenUntil > 0f;

    public IEnumerable<BotOwner> Members
    {
        get
        {
            for (var i = 0; i < Group.MembersCount; i++)
            {
                var bot = Group.Member(i)?.TryCast<BotOwner>();
                if (bot != null && !bot.IsDead)
                {
                    yield return bot;
                }
            }
        }
    }

    public bool WasHurtByPlayer => WasHurtSince(0f) || HitList(ids => ids.Contains(player.Id) || ids.Contains(player.RaidId));

    /// <summary>Stops shooting for a few seconds to hear the player out.</summary>
    public void Listen(float seconds)
    {
        if (Truce)
        {
            return;
        }

        if (ListenUntil <= 0f)
        {
            _wasEnemy = Group.IsEnemy(player);
            _truceStart = Time.time;
        }

        ListenUntil = Time.time + seconds;
        HoldFire();
    }

    public void StopListening()
    {
        if (ListenUntil <= 0f)
        {
            return;
        }

        ListenUntil = 0f;
        if (!Truce && _wasEnemy && Group.MembersCount > 0)
        {
            SetHostility(BotHostilityStatus.Enemy);
        }
    }

    public void MakeTruce()
    {
        ListenUntil = 0f;
        Truce = true;
        _truceStart = Time.time;
        // Otherwise the game would soon remember that the player shot at them before the truce
        HitList(ids => ids.Remove(player.Id) | ids.Remove(player.RaidId));
        HoldFire();
        Plugin.Logger.LogInfo($"Truce with scav group {Group.Id}");
    }

    public void Betray(string why)
    {
        Plugin.Logger.LogInfo($"Scav group {Group.Id} is hostile again: {why}");
        Truce = false;
        ListenUntil = 0f;
        Refusals += 2;
        if (Group.MembersCount > 0)
        {
            SetHostility(BotHostilityStatus.Enemy);
        }
    }

    /// <summary>Returns true when the player broke the truce.</summary>
    public bool Tick()
    {
        if (!HoldsFire || Group.MembersCount == 0)
        {
            return false;
        }

        if (WasHurtSince(_truceStart))
        {
            return true;
        }

        if (!Truce && Time.time > ListenUntil)
        {
            StopListening();
            return false;
        }

        // The game re-evaluates hostility on its own events and may turn the group against the player again
        if (Group.IsEnemy(player) || Group.BotGroupHostility.Warns.ContainsKey(player.Cast<IPlayer>()))
        {
            HoldFire();
        }

        return false;
    }

    private void HoldFire()
    {
        SetHostility(BotHostilityStatus.Neutral);
        foreach (var bot in Members)
        {
            var target = bot.Memory.GoalEnemy?.Person;
            if (target != null && target.ProfileId == player.ProfileId)
            {
                bot.Memory.GoalEnemy = null;
            }

            bot.Memory.DeleteInfoAboutEnemy(player.Cast<IPlayer>());
            bot.ShootData?.EndShoot();
        }
    }

    private void SetHostility(BotHostilityStatus status) =>
        Group.BotGroupHostility.UpdatePlayerHostilityCollection(player.Cast<IPlayer>(), new HostilityEvaluationResult(status, Reason));

    private bool WasHurtSince(float time) =>
        Members.Any(bot => bot.Memory.LastTimeHit > time
            && (bot.Memory.LastAgressorId == player.Id || bot.Memory.LastAgressorId == player.RaidId));

    private bool HitList(Func<Il2CppSystem.Collections.Generic.HashSet<int>, bool> use)
    {
        var ids = Group.BotGroupHostility.InnerHostilityData?.EnemiesByHit;
        return ids != null && use(ids);
    }
}
