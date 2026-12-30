using EFT;
using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using UnityEngine;
using Random = System.Random;

namespace Pobratym.Client.Raid;

/// <summary>Teammates who face an enemy on their own: some call on them to surrender, and the trigger-happy one fires when they should not.</summary>
internal sealed partial class RaidSession
{
    /// <summary>Metres between a teammate and whoever they call on: further away it would only give the team away.</summary>
    private const float SummonRange = 30f;
    private const float SummonPause = 20f;
    private const float SlipPause = 240f;

    private readonly HashSet<(string Mate, int Group)> _weighed = [];
    private readonly HashSet<(string Mate, int Group)> _resisted = [];
    /// <summary>By prisoner: when the trigger-happy one makes up their mind. Zero once they have.</summary>
    private readonly Dictionary<string, float> _temptations = [];
    private Summons? _summons;
    private SlipUp? _slip;
    private float _nextSummonsLook;
    private float _nextSummons;
    private float _nextSlip;

    /// <summary>A teammate has told someone to surrender and waits for the answer.</summary>
    private sealed record Summons(Mate Mate, BotOwner Enemy, ScavGroup Group, float AnswerAt);

    /// <summary>A teammate fires when they should not; then the others have a go at them, and they find an excuse.</summary>
    private sealed class SlipUp(Mate mate, BotOwner target, bool prisoner)
    {
        public Mate Mate => mate;
        public BotOwner Target => target;
        public bool Prisoner => prisoner;
        public ScavGroup? Group { get; init; }
        public int ShotsBefore { get; } = mate.Shots;
        public float Since { get; } = Time.time;
        /// <summary>0: about to fire. 1: has fired. 2: has been told off.</summary>
        public int Stage { get; set; }
        public float Next { get; set; }
    }

    private void FollowSummons()
    {
        if (Time.time < _nextSummonsLook)
        {
            return;
        }

        _nextSummonsLook = Time.time + 0.2f;
        try
        {
            if (_slip is { } slip && !FollowSlip(slip))
            {
                slip.Mate.EndSlip();
                _slip = null;
                _nextSlip = Time.time + SlipPause;
            }

            if (_summons is { } summons)
            {
                if (!FollowAnswer(summons))
                {
                    _summons = null;
                    _nextSummons = Time.time + SummonPause;
                }
            }
            else if (PanelSettings.Enabled && _squad.AnyoneListening && !IsBusy && !_groups.Values.Any(group => group.Talking))
            {
                LookForEnemies();
                LookForPrey();
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The teammates stop facing enemies on their own for a while: {e}");
            _slip?.Mate.EndSlip();
            // The group goes back to the fight by itself when its time to listen is over
            (_summons, _slip) = (null, null);
            _nextSummonsLook = Time.time + 10f;
        }
    }

    // ---- "Drop it and surrender!" ----

    private void LookForEnemies()
    {
        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var enemy = players[i]?.AIData?.BotOwner;
            // A sniper on a roof can't be called on, a boss never surrenders
            if (enemy == null || enemy.IsDead || enemy.BotState != EBotState.Active || enemy.BotsGroup == null || KindOf(enemy) is null or Kind.Boss
                || RoleOf(enemy) == "marksman" || _squad.Find(enemy.ProfileId) != null || Vector3.Distance(enemy.Position, _player.Position) > SceneRange)
            {
                continue;
            }

            var group = GroupOf(enemy);
            // Whoever is only waiting to see the player closer can be called on: no word has been said yet
            if (!group.IsHostile || group.WasBetrayed || (group.HoldsFire && !group.IsWary) || _scene?.PmcGroup.Id == group.Group.Id || IsInFight(group))
            {
                continue;
            }

            foreach (var mate in _squad.Listening)
            {
                if (!mate.IsBusy && !mate.IsFlanking && !mate.Bot.Memory.IsUnderFire && Faces(mate, enemy, SummonRange) && Confront(mate, enemy, group))
                {
                    return;
                }
            }
        }
    }

    /// <returns>True when something has begun.</returns>
    private bool Confront(Mate mate, BotOwner enemy, ScavGroup group)
    {
        var id = (mate.Info.Id, group.Group.Id);
        var name = enemy.Profile.Info.Nickname;
        if (_squad.IsToldNotToShoot(mate, enemy) && !group.HoldsFire && CanSlip && _resisted.Add(id))
        {
            var slips = Manners.ChanceToSlip(mate.Info.HotHeaded, false);
            if (Random.Shared.NextSingle() < slips)
            {
                Slip(mate, enemy, false, slips);
                return true;
            }
        }

        if (!Plugin.Settings.TheySummon.Value || Time.time < _nextSummons || mate.IsQuiet || !_weighed.Add(id))
        {
            return false;
        }

        var mayShoot = mate.MayShootAt(enemy.ProfileId) && !_squad.IsToldNotToShoot(mate, enemy);
        var chance = Manners.ChanceToSummon(mate.Info.Temper, mate.Info.HotHeaded, mayShoot);
        if (Random.Shared.NextSingle() >= chance)
        {
            Plugin.Logger.LogInfo($"{mate.Info.Name} won't call on {name} to surrender, chance {chance:P0}");
            return false;
        }

        Plugin.Logger.LogInfo($"{mate.Info.Name} calls on {name} ({RoleOf(enemy)}) to surrender, {Vector3.Distance(mate.Bot.Position, enemy.Position):0} m away, chance {chance:P0}");
        // Nobody fires until the answer
        group.Threaten(10f);
        foreach (var bot in group.Members)
        {
            if (!_captives.ContainsKey(bot.ProfileId))
            {
                _talkers.TryAdd(bot.ProfileId, new Talker(bot, mate.Bot.GetPlayer));
                _gameVoices.Hush(bot.GetPlayer);
            }
        }

        _summons = new Summons(mate, enemy, group, Time.time + 3f);
        ShoutAsMate(mate, Remark.CallSurrender, EPhraseTrigger.Stop);
        return true;
    }

    /// <returns>False when it is over.</returns>
    private bool FollowAnswer(Summons summons)
    {
        var (mate, enemy, group, answerAt) = summons;
        if (enemy == null || enemy.IsDead || !group.HoldsFire || group.Truce || group.Talking)
        {
            // Someone has fired, or the player has taken over
            return false;
        }

        if (mate.IsAwake)
        {
            Gaze.Face(mate.Bot, 1f, enemy.GetPlayer);
        }

        // Not over the shout that is still being spoken, nor over the player
        if (Time.time < answerAt || (IsBusy && Time.time < answerAt + 4f))
        {
            return true;
        }

        if (_holding || _waiting)
        {
            // The player is speaking to somebody: it is up to them now
            return false;
        }

        var situation = Look(enemy, 0f) with { Distance = mate.IsAwake ? Vector3.Distance(mate.Bot.Position, enemy.Position) : SummonRange, PlayerAimsAtMe = mate.IsAwake, InFight = false };
        var chance = Odds.ToObeyTeam(situation);
        var name = enemy.Profile.Info.Nickname;
        group.HasSpoken = true;
        if (Random.Shared.NextSingle() >= chance)
        {
            Plugin.Logger.LogInfo($"{name} won't surrender to {mate.Info.Name}, chance {chance:P0}");
            group.Refusals++;
            SayToOthers(enemy, Remark.Defy, EPhraseTrigger.OnFight);
            Later(1.2f, () => Defy(summons));
            return false;
        }

        Plugin.Logger.LogInfo($"{name} surrenders to {mate.Info.Name}, chance {chance:P0}");
        var comes = Random.Shared.NextSingle() < Odds.ToComeForward(situation);
        var toPlayer = !mate.IsAwake || (Vector3.Distance(enemy.Position, _player.Position) < 25f && Sees(enemy));
        group.MakeTruce();
        Capture(enemy, comes, toPlayer ? null : mate.Bot.GetPlayer);
        SayToOthers(enemy, Remark.GiveUp, EPhraseTrigger.HoldFire);
        Hud.Sign.Confirm("SI ARRENDE", $"{name} si arrende a {mate.Info.Name}.", Time.unscaledTime);
        if (!comes)
        {
            Later(3f, () =>
            {
                if (mate.IsAwake && !mate.IsQuiet && !IsBusy && _captives.ContainsKey(enemy.ProfileId))
                {
                    ShoutAsMate(mate, Remark.StayDown, EPhraseTrigger.Stop);
                }
            });
        }

        return false;
    }

    /// <summary>They have said no: from now on it is a fight, with whoever called on them first of all.</summary>
    private void Defy(Summons summons)
    {
        var (mate, enemy, group, _) = summons;
        if (_disposed || !group.HoldsFire || group.Truce || group.Talking || _holding || _waiting)
        {
            return;
        }

        SendAway(group);
        group.Mood = "they refused to surrender to a teammate";
        group.Strike(enemy != null && !enemy.IsDead && Sees(enemy));
        // Once the squad has gone back to being their enemy
        Later(0.5f, () =>
        {
            if (!_disposed && !group.HoldsFire && mate.IsAwake && group.Group.MembersCount > 0)
            {
                ScavGroup.Remind(group.Group, mate.Bot.GetPlayer, true);
            }
        });
    }

    // ---- The trigger-happy one ----

    private bool CanSlip => Plugin.Settings.TheySlip.Value && _slip == null && Time.time >= _nextSlip;

    private void LookForPrey()
    {
        foreach (var (id, captive) in _captives)
        {
            if (captive.IsGone)
            {
                continue;
            }

            if (!_temptations.TryGetValue(id, out var at))
            {
                _temptations[id] = Time.time + 4f + Random.Shared.NextSingle() * 10f;
                continue;
            }

            if (at <= 0f || Time.time < at || !CanSlip
                || _squad.Listening.Where(mate => Manners.ChanceToSlip(mate.Info.HotHeaded, true) > 0f && !mate.IsBusy && !mate.Fighting && Faces(mate, captive.Bot, SummonRange))
                    .MaxBy(mate => mate.Info.HotHeaded) is not { } mate)
            {
                continue;
            }

            _temptations[id] = 0f;
            var chance = Manners.ChanceToSlip(mate.Info.HotHeaded, true);
            if (Random.Shared.NextSingle() < chance)
            {
                Slip(mate, captive.Bot, true, chance);
                return;
            }
        }
    }

    private void Slip(Mate mate, BotOwner target, bool prisoner, float chance)
    {
        Plugin.Logger.LogInfo($"{mate.Info.Name} loses control and fires at {target.Profile.Info.Nickname}, {(prisoner ? "who has surrendered" : "although told not to")}, chance {chance:P0}");
        Gaze.Drop(mate.Bot);
        _slip = new SlipUp(mate, target, prisoner) { Group = GroupOf(target) };
        mate.Slip(target.GetPlayer, prisoner ? 5f : 3f);
    }

    /// <summary>
    /// While a prisoner is being shot at, the truce isn't judged: who is left alive of their group does it right after, and it isn't the player's fault.
    /// </summary>
    private bool IsSlipOn(ScavGroup group) => _slip is { Prisoner: true, Stage: 0 or 1 } slip && slip.Group?.Group.Id == group.Group.Id;

    /// <returns>False when it is over.</returns>
    private bool FollowSlip(SlipUp slip)
    {
        var mate = slip.Mate;
        var hasFired = mate.Shots > slip.ShotsBefore;
        if (slip.Stage == 0)
        {
            if (!hasFired)
            {
                if (mate.IsAwake && mate.SlipsAt != null)
                {
                    return true;
                }

                Plugin.Logger.LogInfo($"{mate.Info.Name} did not fire after all");
                return false;
            }

            slip.Stage = 1;
            slip.Next = Time.time + 1.4f;
            RememberInTeam(mate.Info.Name, slip.Prisoner ? "(has just shot someone who had already surrendered)" : "(has just opened fire although told not to)");
            return true;
        }

        if (Time.time < slip.Next || (mate.SlipsAt != null && slip.Stage == 1) || (IsBusy && Time.time < slip.Next + 5f))
        {
            return true;
        }

        if (slip.Stage == 1)
        {
            Judge(slip);
            slip.Stage = 2;
            slip.Next = Time.time + 3f;
            // The calmest one speaks for all
            if (_squad.Listening.Where(other => other != mate && !other.IsQuiet && Vector3.Distance(other.Bot.Position, mate.Bot.Position) < SceneRange).MinBy(other => other.Info.HotHeaded) is { } other)
            {
                SayAsMate(other, Pick(ParleyLines.For(slip.Prisoner ? Remark.ScoldForPrisoner : Remark.ScoldForShooting, PanelSettings.Language), other.Bot), EPhraseTrigger.FriendlyFire);
            }

            return true;
        }

        if (mate.IsAwake)
        {
            SayAsMate(mate, Pick(ParleyLines.For(slip.Prisoner ? Remark.ExcuseForPrisoner : Remark.ExcuseForShooting, PanelSettings.Language), mate.Bot), EPhraseTrigger.Negative);
        }

        return false;
    }

    /// <summary>What the friends of the prisoner think of it.</summary>
    private void Judge(SlipUp slip)
    {
        if (slip is not { Prisoner: true, Group: { Truce: true } group })
        {
            return;
        }

        if (group.Members.Any(bot => !_captives.ContainsKey(bot.ProfileId)))
        {
            Betrayed(group, "a teammate shot one who had surrendered", false);
        }
        else
        {
            group.Overlook();
        }
    }

    /// <summary>With their eyes, not through a wall nor behind their back.</summary>
    private static bool Faces(Mate mate, BotOwner other, float range)
    {
        var from = mate.Bot.Position;
        var away = other.Position - from;
        var solid = LayerMask.GetMask("Terrain", "HighPolyCollider", "LowPolyCollider");
        return away.magnitude <= range && Vector3.Angle(mate.Bot.GetPlayer.LookDirection, away) < 70f
            && !Physics.Linecast(from + Vector3.up * 1.5f, other.Position + Vector3.up * 0.9f, solid);
    }

    /// <summary>To an enemy, in their own language, with the player's in the subtitles.</summary>
    private void ShoutAsMate(Mate mate, Remark remark, EPhraseTrigger bark)
    {
        var voice = VoiceByThemselves(mate.Bot.GetPlayer);
        var language = voice?.Language ?? PanelSettings.Language;
        var i = Random.Shared.Next(ParleyLines.For(remark, language).Length);
        var words = ParleyLines.For(remark, PanelSettings.Language)[i];
        Subtitles.Mate(mate.Info.Label, words);
        RememberInTeam(mate.Info.Name, words);
        SayAloud(mate.Bot, ParleyLines.For(remark, language)[i], voice, bark, false);
    }
}
