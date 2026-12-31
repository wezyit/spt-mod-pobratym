using EFT;
using EFT.InventoryLogic;
using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using UnityEngine;
using Random = System.Random;

namespace Pobratym.Client.Raid;

/// <summary>Negotiations: who starts them, how long they last, what is given, who lies and which teammate gets in the way.</summary>
internal sealed partial class RaidSession
{
    private const int Turns = 4;
    private const int MostOpenings = 2;
    private const int MostRemembered = 8;
    /// <summary>Metres within which shouted words are understood: nobody starts to talk from further away.</summary>
    private const float ShoutRange = 50f;
    /// <summary>The same for a talk already going on, so that a step back doesn't cut it short.</summary>
    private const float TalkRange = 65f;

    /// <summary>Metres from which someone decides whether to shoot at the player at all.</summary>
    private const float FarthestLook = 200f;
    private const float WarySeconds = 90f;
    /// <summary>Metres from which a shouted threat is still heard, though not answered.</summary>
    private const float ThreatRange = 75f;
    /// <summary>After the last shot, for how long it is still a fight.</summary>
    private const float FightSeconds = 5f;
    /// <summary>Per group: more would be a radio play.</summary>
    private const int MostTaunts = 6;
    /// <summary>Metres within which nobody can pretend not to see someone standing in front of them.</summary>
    private const float PlainSight = 25f;
    /// <summary>Seconds in which shots still belong to the fight before the talk.</summary>
    private const float TimeToStop = 2.5f;
    /// <summary>Seconds after someone's words in which the player's are the answer to them.</summary>
    private const float TimeToAnswer = 12f;

    private readonly Dictionary<string, Talker> _talkers = [];
    /// <summary>By group: who spoke, null for the player, and the words.</summary>
    private readonly Dictionary<int, List<(string? Who, string Name, string Text)>> _said = [];
    /// <summary>What each has seen of the player's gear, for when there is a wall in between.</summary>
    private readonly Dictionary<string, Loadout> _seen = [];
    private readonly List<(float At, Action Do)> _later = [];
    private float _lastPlayerShot = float.NegativeInfinity;
    private float _nextStandoffLook;
    private float _nextMeetingLook;
    private float _nextBystanderLook;
    /// <summary>For how many seconds each has had the player in front of them without a reaction.</summary>
    private readonly Dictionary<string, int> _unmoved = [];
    private readonly Dictionary<string, float> _nextGlance = [];
    private bool _toldHowToAnswer;
    private bool _meddling;
    private int _outbursts;
    private readonly LinePicker _picker = new();

    /// <summary>What someone could give during one answer.</summary>
    /// <param name="Generous">They leave something by themselves if they make peace.</param>
    private sealed record Offer(Belonging[] Things, bool Generous)
    {
        public static readonly Offer Nothing = new([], false);
    }

    // ---- Following ----

    /// <summary>At every frame: a shot can be shorter than the slow tick.</summary>
    private void FollowPlayerShots()
    {
        if (_player.HandsController?.TryCast<Player.FirearmController>() is not { IsTriggerPressed: true })
        {
            return;
        }

        _lastPlayerShot = Time.time;
        _squad.PlayerFires();
        foreach (var group in _groups.Values)
        {
            // Whoever has just asked to talk must give the player the time to stop
            if (!group.HoldsFire || group.IsStopping || (group is { Talking: true, WasAnswered: false } && Time.time - group.TalkSince <= TimeToStop))
            {
                continue;
            }

            // Even a miss ends a talk or a truce, if it was meant for them
            if (group.Members.FirstOrDefault(bot => IsShotAt(bot, group.Truce)) is { } target)
            {
                Plugin.Logger.LogInfo($"The player's shot is for {target.Profile.Info.Nickname}, {Vector3.Distance(target.Position, _player.Position):0} m away: "
                    + $"in sight {Sees(target)}, under fire {target.Memory?.IsUnderFire}, {(group.Truce ? "truce" : "talk")}");
                // Before any agreement there is nothing to betray
                Betrayed(group, "the player shot at them", group.Truce);
            }
        }
    }

    private static bool HasFiredSince(BotOwner bot, float at) =>
        Time.time - Loyalty.SinceShotAtTeam(bot.ProfileId) > at && (bot.ShootData?.LastTriggerPressd ?? float.NegativeInfinity) > at;

    /// <summary>Never through a wall, unless the bullets reach them: with ten in a group, one was always somewhere along the line.</summary>
    /// <param name="surely">After a truce the player may be shooting at somebody else nearby.</param>
    private bool IsShotAt(BotOwner bot, bool surely)
    {
        var angle = Vector3.Angle(_weapon.Direction, bot.Position + Vector3.up - _player.Position - Vector3.up);
        return angle < 10f && (bot.Memory?.IsUnderFire == true || (angle < (surely ? 4f : 10f) && Sees(bot)));
    }

    private void FollowParleys()
    {
        for (var i = _later.Count - 1; i >= 0; i--)
        {
            if (Time.time >= _later[i].At)
            {
                var action = _later[i].Do;
                _later.RemoveAt(i);
                action();
            }
        }

        foreach (var (id, talker) in _talkers.ToArray())
        {
            try
            {
                if (talker.IsGone || !talker.Tick())
                {
                    _talkers.Remove(id);
                }
            }
            catch (Exception e)
            {
                // The game's brain goes on without us
                Plugin.Logger.LogError($"{id} can't negotiate any more: {e}");
                _talkers.Remove(id);
            }
        }

        foreach (var group in _groups.Values)
        {
            if (group.HoldsFire && group.Members.FirstOrDefault(bot => HasFiredSince(bot, group.HoldsSince + Math.Max(1f, group.Grace))) is { } liar)
            {
                // Or the teammates would go on sparing whoever is shooting at them
                Betrayed(group, $"{liar.Profile.Info.Nickname} shot at the team during a talk or a truce", false);
                continue;
            }

            if (group.Demand != null)
            {
                FollowDemand(group);
            }

            WatchPaid(group);
            Hurry(group);

            if ((group.TalkHasExpired && !IsBusy) || (group.Talking && !PanelSettings.Enabled))
            {
                GiveUp(group, true);
            }
            else if (group is { Truce: true, TrickFrom: > 0f } && Time.time > group.TrickFrom)
            {
                TryTrick(group);
            }
            else if (!group.HoldsFire && _talkers.Count > 0 && _scene?.PmcGroup.Id != group.Group.Id)
            {
                // The time to listen is over: back to the fight, or to their own business
                SendAway(group, !group.IsHostile);
            }
        }

        if (_groups.Values.All(group => group.Demand == null))
        {
            Hud.Sign.StopAsking();
        }

        if (Time.time >= _nextStandoffLook)
        {
            _nextStandoffLook = Time.time + 1f;
            LookForStandoffs();
            ShoutInFight();
        }
    }

    /// <summary>The player has no clock to look at: the one who waits lets them hear that the time is running out.</summary>
    private void Hurry(ScavGroup group)
    {
        if (!group.Talking || IsBusy || Time.time < group.NextHurry || group.Demand is { Warned: true } || group.Patience is > 8f or < 3f)
        {
            return;
        }

        group.NextHurry = Time.time + 12f;
        if (group.Members.FirstOrDefault(bot => bot.ProfileId == group.Speaker) is { } speaker)
        {
            var line = Pick(ParleyLines.For(Remark.Hurry, PanelSettings.Language), speaker);
            Plugin.Logger.LogInfo($"{speaker.Profile.Info.Nickname} is losing patience, {group.Patience:0} s left");
            Remember(speaker, "You", line);
            Say(speaker, line, EPhraseTrigger.HoldFire);
        }
    }

    private void StopParleys()
    {
        foreach (var talker in _talkers.Values)
        {
            talker.Release();
        }

        _talkers.Clear();
        _later.Clear();
    }

    /// <param name="onlyTalks">Whoever has just turned to the player for a moment may finish.</param>
    private void SendAway(ScavGroup group, bool onlyTalks = false)
    {
        foreach (var bot in group.Members)
        {
            if (onlyTalks && _talkers.TryGetValue(bot.ProfileId, out var known) && !known.IsTalking)
            {
                continue;
            }

            if (_talkers.Remove(bot.ProfileId, out var talker))
            {
                talker.Release();
            }
        }
    }

    /// <summary>
    /// Whoever the player speaks to, or who speaks to the player, stops and turns to them, with those of the group who are close.
    /// Not in a fight: there a talk must begin first.
    /// </summary>
    private void Attend(BotOwner scav, float seconds)
    {
        if (scav == null || scav.IsDead || scav.BotsGroup == null)
        {
            return;
        }

        var group = GroupOf(scav);
        if (!group.HoldsFire && group.IsHostile)
        {
            return;
        }

        foreach (var bot in group.Members)
        {
            if (_captives.ContainsKey(bot.ProfileId) || (bot.ProfileId != scav.ProfileId && Vector3.Distance(bot.Position, _player.Position) > 20f))
            {
                continue;
            }

            if (!_talkers.TryGetValue(bot.ProfileId, out var talker))
            {
                _talkers[bot.ProfileId] = talker = new Talker(bot, _player);
                talker.Part(false);
            }

            talker.Attend(seconds);
            _gameVoices.Hush(bot.GetPlayer);
        }
    }

    // ---- Starting ----

    private bool IsStandoff(BotOwner bot)
    {
        if (GroupOf(bot).Talking)
        {
            return true;
        }

        var enemy = bot.Memory?.GoalEnemy;
        return enemy?.Person?.ProfileId == _player.ProfileId && Standoff.Is(new Faceoff(
            enemy.IsVisible, Time.time - enemy.TimeLastSeenReal, Time.time - enemy.FirstTimeSeen,
            Time.time - (bot.ShootData?.LastTriggerPressd ?? 0f), Time.time - _lastPlayerShot));
    }

    /// <summary>Sometimes the one who has had enough of shooting is the other one.</summary>
    private void LookForStandoffs()
    {
        if (!PanelSettings.Enabled || IsBusy || !Plugin.Settings.TheyOpen.Value || _groups.Values.Any(group => group.Talking))
        {
            return;
        }

        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active || bot.BotsGroup == null || KindOf(bot) == null
                || Vector3.Distance(bot.Position, _player.Position) is var away && (away > ShoutRange || (away > ShoutRange / 2f && !Sees(bot))) || !IsStandoff(bot))
            {
                continue;
            }

            var group = GroupOf(bot);
            if (group.HoldsFire || group.Openings >= MostOpenings || Time.time < group.NextOpening)
            {
                continue;
            }

            group.NextOpening = Time.time + 20f;
            var chance = Odds.ToOpen(Look(bot, 0f));
            if (Random.Shared.NextSingle() >= chance)
            {
                continue;
            }

            Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} asks to talk, chance {chance:P0}");
            group.Openings++;
            BeginTalk(bot);
            var line = Pick(ParleyLines.For(Remark.Open, PanelSettings.Language), bot);
            Remember(bot, "You", line);
            Say(bot, line, EPhraseTrigger.HoldFire);
            TellHowToAnswer();

            MaybeMeddle(bot, 3f);
            return;
        }
    }

    private void TellHowToAnswer()
    {
        if (!_toldHowToAnswer && !Plugin.Settings.OpenMic.Value)
        {
            _toldHowToAnswer = true;
            Subtitles.Note($"Tieni premuto {PanelSettings.TalkKey} per rispondere.");
        }
    }

    /// <summary>
    /// Someone has just seen the player and is about to shoot: many order them to stop instead.
    /// More often than the other checks, because it must come before the first bullet.
    /// </summary>
    private void LookForMeetings()
    {
        if (Time.time < _nextMeetingLook || !PanelSettings.Enabled || !Plugin.Settings.TheyChallenge.Value)
        {
            return;
        }

        _nextMeetingLook = Time.time + 0.05f;
        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active || bot.BotsGroup == null
                || KindOf(bot) == null || _squad.Find(bot.ProfileId) != null)
            {
                continue;
            }

            var distance = Vector3.Distance(bot.Position, _player.Position);
            var inEarshot = distance <= ShoutRange;
            if (_groups.TryGetValue(bot.BotsGroup.Id, out var wary) && wary.IsWary)
            {
                // Whoever has chosen bullets threatens first, as soon as the player can hear
                if (wary.MeansHarm)
                {
                    if (distance <= ThreatRange && InSight(bot))
                    {
                        Threaten(bot, wary, false);
                    }

                    continue;
                }

                // They have already chosen words: now they are close enough to say them
                if (inEarshot && InSight(bot))
                {
                    Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} ({RoleOf(bot)}) can now speak to the player, {distance:0} m away");
                    wary.NextChallenge = Time.time + ScavGroup.MeetingPause;
                    SpeakFirst(bot, wary);
                }

                continue;
            }

            // Meeting a teammate is meeting the player: whoever shoots at one is at war with all
            if (bot.Memory?.GoalEnemy is not { IsVisible: true } enemy || enemy.Person?.ProfileId is not { } seen
                || (seen != _player.ProfileId && _squad.Find(seen) == null))
            {
                continue;
            }

            var group = GroupOf(bot);
            if (group.HoldsFire)
            {
                continue;
            }

            var seesPlayer = InSight(bot);
            if (seen == _player.ProfileId && !seesPlayer)
            {
                // The game goes on calling someone visible for a while after they have gone behind a wall
                continue;
            }

            // Whoever only sees a teammate can't give orders to a player behind a wall
            if (!inEarshot || !seesPlayer)
            {
                if (distance > FarthestLook)
                {
                    continue;
                }

                var noticed = Time.time < group.NextNotice;
                group.NextNotice = Time.time + ScavGroup.MeetingPause;
                if (!noticed)
                {
                    Notice(bot, group);
                }

                continue;
            }

            var met = Time.time < group.NextChallenge;
            group.NextChallenge = Time.time + ScavGroup.MeetingPause;
            if (met)
            {
                // The same meeting, for as long as they keep seeing each other
                continue;
            }

            try
            {
                Meet(bot, group);
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError(e);
            }
        }
    }

    /// <summary>Someone sees the player, or a teammate, from too far away to speak: many wait instead of shooting.</summary>
    private void Notice(BotOwner bot, ScavGroup group)
    {
        try
        {
            if (Chooses(bot, group, "sees", "waits to see who it is", out var provoked))
            {
                group.Watch(WarySeconds);
            }
            else if (Vector3.Distance(bot.Position, _player.Position) <= ThreatRange && InSight(bot))
            {
                Threaten(bot, group, provoked);
            }
            else if (!provoked && Random.Shared.NextSingle() >= Odds.ToAmbush(PanelSettings.Aggressiveness, RoleOf(bot) == "marksman"))
            {
                // From here the player would never know who shot, nor why
                group.Watch(WarySeconds);
                group.MeansHarm = true;
                Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} holds fire until the player can hear the threat");
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    private void Meet(BotOwner bot, ScavGroup group)
    {
        if (Chooses(bot, group, "meets", "orders them to stop", out var provoked))
        {
            SpeakFirst(bot, group);
        }
        else
        {
            Threaten(bot, group, provoked);
        }
    }

    /// <summary>Whoever chooses bullets says so, or the player can't tell why they are being shot at. Only a few shoot without a word.</summary>
    /// <param name="provoked">The player already knows why: the shout comes with the bullets.</param>
    private void Threaten(BotOwner bot, ScavGroup group, bool provoked)
    {
        var name = bot.Profile.Info.Nickname;
        group.MeansHarm = false;
        var ambush = Odds.ToAmbush(PanelSettings.Aggressiveness);
        if (!provoked && Random.Shared.NextSingle() < ambush)
        {
            Plugin.Logger.LogInfo($"{name} shoots without a word: an ambush, chance {ambush:P0} at aggressiveness {PanelSettings.Aggressiveness}");
            group.Mood = "an ambush";
            group.Strike();
            return;
        }

        // Enough to jump behind something
        var notice = Odds.ThreatSeconds(PanelSettings.Aggressiveness);
        if (!provoked)
        {
            group.Threaten(notice * 2f);
            Later(notice, () =>
            {
                // The player may have begun to speak, or somebody else has settled it
                if (group.HoldsFire && !group.Truce && !group.Talking && !_holding && !_waiting)
                {
                    SendAway(group);
                    group.Strike();
                }
            });
        }

        Plugin.Logger.LogInfo($"{name} threatens the player{(provoked ? " while shooting" : $", {notice:0.0} s before shooting")}");
        var line = Pick(ParleyLines.For(Remark.Threat, PanelSettings.Language), bot);
        Remember(bot, "You", line);
        Say(bot, line, EPhraseTrigger.OnFight);
    }

    /// <summary>
    /// Whoever has the player right in front of them reacts: at peace they look up, at war they choose between words and bullets.
    /// The game's own eyes sometimes never notice, or no longer do after a time in which they held fire.
    /// </summary>
    private void LookForBystanders()
    {
        if (Time.time < _nextBystanderLook || !PanelSettings.Enabled || !Plugin.Settings.TheyChallenge.Value)
        {
            return;
        }

        _nextBystanderLook = Time.time + 1f;
        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active || bot.BotsGroup == null
                || KindOf(bot) == null || _squad.Find(bot.ProfileId) != null)
            {
                continue;
            }

            try
            {
                TellAboutShots(bot);
                LookUp(bot);
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError(e);
            }
        }
    }

    private void LookUp(BotOwner bot)
    {
        var toPlayer = _player.Position - bot.Position;
        if (toPlayer.magnitude > PlainSight || _captives.ContainsKey(bot.ProfileId) || _talkers.ContainsKey(bot.ProfileId)
            || bot.Memory?.GoalEnemy is { IsVisible: true } || Vector3.Angle(bot.GetPlayer.LookDirection, toPlayer) > 60f || !Sees(bot))
        {
            _unmoved.Remove(bot.ProfileId);
            return;
        }

        var group = GroupOf(bot);
        if (group.Truce || !(group.HoldsFire || group.IsHostile))
        {
            if (Time.time >= _nextGlance.GetValueOrDefault(bot.ProfileId))
            {
                _nextGlance[bot.ProfileId] = Time.time + 25f;
                Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} looks up at the player, {toPlayer.magnitude:0} m away: {(group.Truce ? "a truce" : "no enemy of theirs")}");
                Attend(bot, 4f);
            }

            return;
        }

        if (group.HoldsFire)
        {
            return;
        }

        var seconds = _unmoved[bot.ProfileId] = _unmoved.GetValueOrDefault(bot.ProfileId) + 1;
        if (seconds != 3)
        {
            return;
        }

        // Not again for a while
        _unmoved[bot.ProfileId] = -15;
        var isNew = Time.time >= group.NextChallenge;
        Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} ({RoleOf(bot)}) has had the player in front for 3 s, {toPlayer.magnitude:0} m away, and the game hasn't noticed: "
            + $"knows the player {bot.EnemiesController?.IsEnemy(_player.Cast<IPlayer>())}, after {bot.Memory?.GoalEnemy?.Person?.Profile?.Nickname ?? "nobody"}; {(isNew ? "a new meeting" : group.Mood)}");
        if (isNew)
        {
            group.NextChallenge = Time.time + ScavGroup.MeetingPause;
            Meet(bot, group);
        }
        else
        {
            group.Strike();
        }
    }

    /// <summary>
    /// They are shooting at each other. Whoever speaks now does it without stopping: standing still to talk would only get them killed.
    /// </summary>
    private bool IsInFight(ScavGroup group) => !group.HoldsFire && group.IsHostile && Time.time > 10f
        && (Time.time - _lastPlayerShot < FightSeconds || group.Members.Any(bot =>
            Time.time - (bot.ShootData?.LastTriggerPressd ?? float.NegativeInfinity) < FightSeconds || (bot.Memory is { } memory && (memory.IsUnderFire || Time.time - memory.LastTimeHit < FightSeconds))));

    /// <summary>Whoever has begun to speak doesn't fall silent because shots are flying: now and then one of them shouts something from the fight.</summary>
    private void ShoutInFight()
    {
        if (!PanelSettings.Enabled || IsBusy || _groups.Values.Any(group => group.Talking))
        {
            return;
        }

        foreach (var group in _groups.Values)
        {
            if (!group.HasSpoken || group.WasBetrayed || group.Taunts >= MostTaunts || Time.time < group.NextTaunt || !IsInFight(group))
            {
                continue;
            }

            var first = group.NextTaunt <= 0f;
            group.NextTaunt = Time.time + 12f + Random.Shared.NextSingle() * 14f;
            if (first)
            {
                // The words that began it are still in the air
                continue;
            }

            var bot = group.Members.Where(bot => KindOf(bot) != null && !_captives.ContainsKey(bot.ProfileId) && bot.Memory?.GoalEnemy?.Person?.ProfileId == _player.ProfileId
                    && Vector3.Distance(bot.Position, _player.Position) <= ShoutRange)
                .OrderBy(bot => bot.ProfileId == group.Speaker ? 0f : Vector3.Distance(bot.Position, _player.Position)).FirstOrDefault();
            if (bot == null)
            {
                continue;
            }

            group.Taunts++;
            group.Speaker = bot.ProfileId;
            var line = Pick(ParleyLines.For(Remark.Taunt, PanelSettings.Language), bot);
            Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} shouts from the fight");
            Remember(bot, "You", line);
            Say(bot, line, EPhraseTrigger.OnFight);
            return;
        }
    }

    /// <summary>The player has offered something and it is accepted: what they carry that is worth a life. Null if they have nothing.</summary>
    private Wish? WishFromOffer(ScavGroup group)
    {
        if (group.Wish is { } known)
        {
            return known;
        }

        var backpack = _kit.Backpack;
        if ((backpack ?? _kit.Slung) is not { } item)
        {
            return null;
        }

        return new Wish(item.Id, backpack != null ? $"backpack ({_kit.Now?.Backpack})" : $"other weapon, the one on their back ({_kit.Now?.SlungWeapon})", backpack != null);
    }

    /// <summary>For the log: who shoots at the player, and why.</summary>
    private void TellAboutShots(BotOwner bot)
    {
        if (bot.Memory?.GoalEnemy is not { } enemy || enemy.Person?.ProfileId != _player.ProfileId
            || Time.time - (bot.ShootData?.LastTriggerPressd ?? float.NegativeInfinity) > 1f || Time.time < 10f)
        {
            return;
        }

        var group = GroupOf(bot);
        if (group is { HoldsFire: false, HasMet: false } && Vector3.Distance(bot.Position, _player.Position) <= ThreatRange)
        {
            // Every other way to notice the player has missed this one: at least the player must know who it is
            group.NextChallenge = group.NextNotice = Time.time + ScavGroup.MeetingPause;
            Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} was shooting without a decision");
            Threaten(bot, group, true);
        }

        if (Time.time >= group.NextShotNews)
        {
            group.NextShotNews = Time.time + 20f;
            Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} ({RoleOf(bot)}) shoots at the player from {Vector3.Distance(bot.Position, _player.Position):0} m, holding {Kit.InHands(bot.GetPlayer)}, group {bot.BotsGroup.Id}: {group.Mood}");
        }
    }

    /// <summary>True for words, false for bullets.</summary>
    /// <param name="provoked">There was no choice: something has already happened.</param>
    private bool Chooses(BotOwner bot, ScavGroup group, string what, string otherwise, out bool provoked)
    {
        var name = bot.Profile.Info.Nickname;
        var situation = Look(bot, 0f);
        // Why not, for the log: without it a player can't tell bad luck from a fault
        var why = Time.time - _lastPlayerShot < 6f ? "the player has just fired"
            : group.Members.Any(member => Time.time - (member.ShootData?.LastTriggerPressd ?? float.NegativeInfinity) < 5f || Time.time - member.Memory.LastTimeHit < 10f)
                && Time.time > 10f ? "they are already in a fight"
            : null;
        why ??= situation.Betrayed ? "the player has broken an agreement with them" : situation.PlayerHurtUs ? "the player has hurt one of them" : null;
        var chance = why == null ? Odds.ToChallenge(situation) : 0f;
        provoked = why != null;
        var speaks = Random.Shared.NextSingle() < chance;
        group.Mood = speaks ? otherwise : why ?? $"they chose to attack, chance to talk {chance:P0}";
        Plugin.Logger.LogInfo($"{name} ({RoleOf(bot)}) {what} {(bot.Memory.GoalEnemy?.Person?.ProfileId is { } seen && seen != _player.ProfileId ? "a teammate, with the player" : "the player")} at {situation.Distance:0} m: {(speaks ? otherwise : "attacks")}, chance {chance:P0}{(why == null ? "" : $" ({why})")}");
        return speaks;
    }

    private void Challenge(BotOwner bot, ScavGroup group)
    {
        BeginTalk(bot);
        group.Demand = new Demand(Time.time, Patience.Of(PanelSettings.Aggressiveness), 4f);
        var line = Pick(ParleyLines.For(Remark.Challenge, PanelSettings.Language), bot);
        Remember(bot, "You", line);
        Say(bot, line, EPhraseTrigger.Stop);
        ShowDemand(bot, group.Demand);
        TellHowToAnswer();
        MaybeMeddle(bot, 5f);
    }

    /// <summary>The whole group stops where it is and lets one of them talk.</summary>
    private void BeginTalk(BotOwner speaker)
    {
        var group = GroupOf(speaker);
        group.Speaker = speaker.ProfileId;
        group.BeginTalk(Turns);
        foreach (var bot in group.Members)
        {
            if (!_captives.ContainsKey(bot.ProfileId))
            {
                _talkers.TryAdd(bot.ProfileId, new Talker(bot, _player));
                _gameVoices.Hush(bot.GetPlayer);
            }
        }
    }

    // ---- "Lower your weapon first" ----

    private void AskToLower(BotOwner scav, ScavGroup group)
    {
        if (!group.Talking)
        {
            BeginTalk(scav);
        }

        group.StopListening();
        if (group.Demand == null)
        {
            group.Demand = new Demand(Time.time, Patience.Of(PanelSettings.Aggressiveness));
            Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} wants the weapon lowered first");
        }

        ShowDemand(scav, group.Demand);
    }

    // ---- "That stays here" ----

    /// <summary>What someone sees of the player from where they are, or has last seen.</summary>
    private Loadout? WhatSees(BotOwner bot)
    {
        if (_kit.Now is { } gear && Sees(bot))
        {
            var toBot = bot.Position - _player.Position;
            var look = _player.LookDirection;
            var facing = Vector3.Angle(new Vector3(look.x, 0f, look.z), new Vector3(toBot.x, 0f, toBot.z));
            _seen[bot.ProfileId] = gear.SeenFrom(toBot.magnitude, facing);
        }

        return _seen.GetValueOrDefault(bot.ProfileId);
    }

    /// <summary>
    /// Also when the game lets them shoot through a gap that the simple shapes of walls and roofs don't have: a sniper on a roof
    /// shot from there without a word, because by our own check there was a wall in between.
    /// </summary>
    private bool InSight(BotOwner bot) =>
        Sees(bot) || (bot.Memory?.GoalEnemy is { IsVisible: true, CanShoot: true } enemy && enemy.Person?.ProfileId == _player.ProfileId);

    private bool Sees(BotOwner bot)
    {
        var solid = LayerMask.GetMask("Terrain", "HighPolyCollider", "LowPolyCollider");
        var eyes = bot.Position + Vector3.up * 1.5f;
        return !Physics.Linecast(eyes, _player.Position + Vector3.up * 1.2f, solid) || !Physics.Linecast(eyes, _player.Position + Vector3.up * 1.6f, solid);
    }

    /// <summary>Once per group, when they first see something worth taking.</summary>
    private void MaybeWish(BotOwner scav, ref Situation situation)
    {
        var group = GroupOf(scav);
        if (group.HasWished || !group.IsHostile || situation.Seen is not { } seen || (seen.Backpack ?? seen.SlungWeapon) == null)
        {
            return;
        }

        group.HasWished = true;
        var chance = Odds.ToWant(situation);
        var backpack = seen.Backpack != null;
        var item = backpack ? _kit.Backpack : _kit.Slung;
        if (item == null || Random.Shared.NextSingle() >= chance)
        {
            return;
        }

        group.Wish = new Wish(item.Id, backpack ? $"backpack ({seen.Backpack})" : $"other weapon, the one on their back ({seen.SlungWeapon})", backpack);
        situation = situation with { Wants = group.Wish.Name };
        Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} wants the player's {group.Wish.Name}, chance {chance:P0}");
    }

    private static Remark RemarkOf(Wish wish) => wish.IsBackpack ? Remark.WantBackpack : Remark.WantWeapon;

    private void AskFor(BotOwner scav, ScavGroup group, Wish wish)
    {
        if (!group.Talking)
        {
            BeginTalk(scav);
        }

        group.StopListening();
        if (!wish.Asked || group.Demand == null)
        {
            wish.Asked = true;
            group.Demand = new Demand(Time.time, Patience.Of(PanelSettings.Aggressiveness).ToLeaveSomething);
        }

        ShowDemand(scav, group.Demand, wish);
    }

    /// <summary>What was left to them is theirs, as long as they are there to see.</summary>
    private void WatchPaid(ScavGroup group)
    {
        if (group is { Truce: true, Paid: { } paid } && DistanceTo(group) < 40f && _kit.Carries(paid.Id) && group.Members.Any(Sees))
        {
            Hud.Sign.Fail("Ti sei ripreso quello che avevi lasciato: la tregua è finita.", Time.unscaledTime);
            Betrayed(group, "the player took back what they had left", false);
        }
    }

    private void FollowDemand(ScavGroup group)
    {
        var scav = group.Members.FirstOrDefault(bot => bot.ProfileId == group.Speaker) ?? group.Members.FirstOrDefault();
        if (scav == null || !group.Talking)
        {
            group.Demand = null;
            return;
        }

        // The clock of the demand is the one that counts, up to the longest a talk can be
        group.Listen(10f);
        var angle = AngleTo(group);
        var aiming = angle < 8f && _player.HandsController?.TryCast<Player.FirearmController>() is { IsAiming: true };
        var wish = group.Wish is { Asked: true } ? group.Wish : null;
        switch (group.Demand!.Tick(Time.time, wish == null ? _weapon.IsHarmless(angle) : !_kit.Carries(wish.Id), aiming, _holding || _waiting))
        {
            case DemandStep.Met when wish != null:
                Plugin.Logger.LogInfo($"The player has left the {wish.Name} to {scav.Profile.Info.Nickname}");
                Hud.Sign.Confirm("AFFARE FATTO", $"Tregua con {scav.Profile.Info.Nickname}. Non riprenderlo finché ti vede.", Time.unscaledTime);
                var before = Look(scav, 0f);
                var thanks = Pick(ParleyLines.For(Remark.WantPaid, PanelSettings.Language), scav);
                Remember(scav, "You", thanks);
                Say(scav, thanks, EPhraseTrigger.Cooperation);
                group.MakeTruce();
                group.Paid = wish;
                Settle(scav, Intent.Peace, before, Offer.Nothing, 0);
                return;
            case DemandStep.Met when WantsMore(scav, group) is { } more:
                var price = Pick(ParleyLines.For(RemarkOf(more), PanelSettings.Language), scav);
                Remember(scav, "You", price);
                Say(scav, price, EPhraseTrigger.HoldFire);
                AskFor(scav, group, more);
                return;
            case DemandStep.Met:
                Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} has seen the weapon go down");
                Hud.Sign.Confirm("ARMA ABBASSATA", $"{scav.Profile.Info.Nickname} l'ha vista: tregua.", Time.unscaledTime);
                var situation = Look(scav, 0f);
                var line = Pick(ParleyLines.For(Remark.Satisfied, PanelSettings.Language), scav);
                Remember(scav, "You", line);
                Say(scav, line, EPhraseTrigger.Cooperation);
                group.MakeTruce();
                Settle(scav, Intent.Peace, situation, OfferOf(scav, situation), 0);
                return;
            case DemandStep.Reminder:
                var reminder = Pick(ParleyLines.For(Remark.Reminder, PanelSettings.Language), scav);
                Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} tells the player not to aim at them, {group.Demand.Left:0} s left");
                Remember(scav, "You", reminder);
                Say(scav, reminder, EPhraseTrigger.HoldFire);
                // Not two complaints in a row
                group.NextHurry = Time.time + Patience.Pause;
                break;
            case DemandStep.LastWarning:
                Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} gives the last warning, aimed at {aiming}");
                var warning = Pick(ParleyLines.For(wish == null ? Remark.LastWarning : Remark.WantWarning, PanelSettings.Language), scav);
                Remember(scav, "You", warning);
                Say(scav, warning, EPhraseTrigger.HoldFire);
                break;
            case DemandStep.Expired:
                Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} is tired of waiting for the {(wish == null ? "weapon to go down" : wish.Name)}");
                GiveUp(group, true);
                Hud.Sign.StopAsking();
                Hud.Sign.Fail($"{(wish == null ? "Non hai abbassato l'arma" : wish.IsBackpack ? "Non hai lasciato lo zaino" : "Non hai lasciato l'arma")}: tra poco sparano. Mettiti al riparo.", Time.unscaledTime);
                return;
        }

        // One sign for all: the closest are the most urgent
        if (_groups.Values.Where(other => other.Demand != null).MinBy(DistanceTo) == group)
        {
            ShowDemand(scav, group.Demand, wish);
        }
    }

    private Wish? WantsMore(BotOwner scav, ScavGroup group)
    {
        var situation = Look(scav, 0f);
        MaybeWish(scav, ref situation);
        // It may be on the ground already
        return group.Wish is { } wish && _kit.Carries(wish.Id) ? wish : null;
    }

    private float DistanceTo(ScavGroup group) =>
        group.Members.Select(bot => Vector3.Distance(bot.Position, _player.Position)).DefaultIfEmpty(float.MaxValue).Min();

    private static void ShowDemand(BotOwner scav, Demand demand, Wish? wish = null)
    {
        var how = wish != null
            ? $"{(wish.IsBackpack ? "Gettalo a terra: di solito due volte Z. \"Togli\" dall'inventario non basta" : "Gettala a terra dall'inventario")}, o convincilo a voce."
            : PanelSettings.LowerKey == KeyCode.None
            ? "Non mirare e gira lo sguardo altrove, o metti via l'arma."
            : $"Premi {PanelSettings.LowerKey}, oppure non mirare e guarda altrove.";
        var name = scav.Profile.Info.Nickname.ToUpperInvariant();
        Hud.Sign.Ask(demand.Warned ? $"{name}: ULTIMO AVVISO" : $"{name}: {(wish == null ? "ABBASSA L'ARMA" : wish.IsBackpack ? "LASCIA LO ZAINO" : "LASCIA L'ALTRA ARMA")}", how, PanelSettings.Countdown ? $"Aspetta ancora {Mathf.CeilToInt(demand.Left)} secondi." : "", demand.Warned);
        if (!Hud.Works && demand.IsNew)
        {
            Subtitles.Note(how);
        }
    }

    /// <summary>Between the barrel and the closest of the group to that line.</summary>
    private float AngleTo(ScavGroup group) =>
        group.Members.Select(bot => Vector3.Angle(_weapon.Direction, bot.Position - _player.Position)).DefaultIfEmpty(180f).Min();

    // ---- Ending ----

    /// <param name="say">False when they have just refused in their own words.</param>
    private void GiveUp(ScavGroup group, bool say)
    {
        var answered = group.WasAnswered;
        group.CloseTalk();
        var speaker = group.Members.FirstOrDefault(bot => bot.ProfileId == group.Speaker) ?? group.Members.FirstOrDefault();
        if (say && speaker != null)
        {
            Say(speaker, Pick(ParleyLines.For(answered ? Remark.Over : Remark.NoAnswer, PanelSettings.Language), speaker), EPhraseTrigger.Negative);
        }
    }

    /// <summary>After an agreement: gifts, everyone on their way, or a trap.</summary>
    private void Settle(BotOwner scav, Intent intent, in Situation before, Offer offer, int chosen)
    {
        var group = GroupOf(scav);
        var gives = intent == Intent.Gift || (intent == Intent.Peace && offer.Generous);
        var gift = gives && offer.Things.Length > 0
            ? offer.Things[chosen >= 1 && chosen <= offer.Things.Length ? chosen - 1 : Random.Shared.Next(offer.Things.Length)]
            : null;

        // Only a new peace can be a lie: an old one has already been put to the test
        if (intent == Intent.Peace && !before.Truce && Random.Shared.NextSingle() < Odds.ToBluff(before))
        {
            Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} is lying");
            group.TrickFrom = Time.time + 6f;
            group.TrickUntil = Time.time + 75f;
            return;
        }

        var leaves = intent == Intent.Leave || (intent == Intent.Peace && !before.Truce && (before.Standoff || before.GroupKind == Kind.Pmc));
        foreach (var bot in group.Members)
        {
            if (_captives.ContainsKey(bot.ProfileId))
            {
                continue;
            }

            var isGiver = gift != null && bot.ProfileId == scav.ProfileId;
            if (!_talkers.TryGetValue(bot.ProfileId, out var talker))
            {
                if (!leaves && !isGiver)
                {
                    continue;
                }

                _talkers[bot.ProfileId] = talker = new Talker(bot, _player);
            }

            var name = bot.Profile.Info.Nickname;
            talker.Part(leaves, isGiver ? gift!.Item : null, isGiver ? () => Subtitles.Note($"{name} ti ha lasciato a terra: {gift!.Name}") : null);
        }
    }

    /// <summary>They wait for the player to come out and get close; if that never happens, the peace holds.</summary>
    private void TryTrick(ScavGroup group)
    {
        if (Time.time > group.TrickUntil)
        {
            group.TrickFrom = 0f;
            foreach (var bot in group.Members)
            {
                if (_talkers.TryGetValue(bot.ProfileId, out var talker))
                {
                    talker.Part(true);
                }
            }

            return;
        }

        var solid = LayerMask.GetMask("Terrain", "HighPolyCollider", "LowPolyCollider");
        var chest = _player.Position + Vector3.up * 1.2f;
        var liar = group.Members.FirstOrDefault(bot => !_captives.ContainsKey(bot.ProfileId)
            && Vector3.Distance(bot.Position, _player.Position) < 30f && !Physics.Linecast(bot.Position + Vector3.up * 1.4f, chest, solid));
        if (liar == null)
        {
            return;
        }

        Say(liar, Pick(ParleyLines.For(Remark.Trick, PanelSettings.Language), liar), EPhraseTrigger.OnFight);
        // The words come a moment before the bullets
        group.TrickFrom = 0f;
        Later(1.2f, () => Betrayed(group, "it was a trick", false));
    }

    // ---- Gifts ----

    private static Offer OfferOf(BotOwner scav, in Situation situation)
    {
        var all = Belongings.Of(scav);
        if (all.Count == 0)
        {
            return Offer.Nothing;
        }

        var lifeAtStake = situation.Disarmed || situation.Health < 0.5f;
        var things = Gifts.Offerable(all.Select(thing => thing.Value).ToArray(), situation.Kind, lifeAtStake).Select(i => all[i]).ToArray();
        return new Offer(things, !situation.Truce && Random.Shared.NextSingle() < Odds.ToBeGenerous(situation));
    }

    // ---- What was said ----

    /// <summary>The whole group has heard it, so whoever answers next knows what the others have said.</summary>
    private string[] SaidWith(BotOwner scav) => _said.TryGetValue(scav.BotsGroup.Id, out var said)
        ? said.Select(line => $"{(line.Who == null ? "Them" : line.Who == scav.ProfileId ? "You" : $"Your friend {line.Name}")}: {line.Text}").ToArray()
        : [];

    /// <param name="who">"You" for the one of the group, "Them" for the player.</param>
    private void Remember(BotOwner scav, string who, string? text, bool byTeammate = false)
    {
        text = text == null ? "" : Delivery.Strip(text);
        if (text.Length == 0 || scav.BotsGroup == null)
        {
            return;
        }

        if (!_said.TryGetValue(scav.BotsGroup.Id, out var said))
        {
            _said[scav.BotsGroup.Id] = said = [];
        }

        var isPlayer = who == "Them";
        if (isPlayer && !byTeammate)
        {
            GroupOf(scav).WasAnswered = true;
        }

        said.Add((isPlayer ? null : scav.ProfileId, scav.Profile.Info.Nickname, text));
        if (said.Count > MostRemembered)
        {
            said.RemoveAt(0);
        }
    }

    // ---- Teammates who get in the way ----

    /// <summary>After each exchange: a hot-headed one argues first, then turns to insults; a calm one may back the player.</summary>
    private void MaybeMeddle(BotOwner scav, float delay)
    {
        if (_meddling || !GroupOf(scav).Talking)
        {
            return;
        }

        var near = _squad.Listening.Where(mate => !mate.IsQuiet && mate.FromPlayer < 60f).ToArray();
        var hot = near.Where(mate => Random.Shared.NextSingle() < Manners.ChanceToMeddle(mate.Info.HotHeaded)).MaxBy(mate => mate.Info.HotHeaded);
        if (hot != null)
        {
            _meddling = true;
            Later(delay, () => Meddle(hot, scav));
        }
        else if (near.FirstOrDefault(mate => mate.Info.HotHeaded <= 25) is { } calm && Random.Shared.NextSingle() < 0.2f)
        {
            Later(delay, () =>
            {
                if (calm.IsAwake && !calm.IsQuiet && !IsBusy && GroupOf(scav).Talking)
                {
                    SayAsMate(calm, Pick(ParleyLines.For(Remark.Support, PanelSettings.Language), calm.Bot), EPhraseTrigger.Covering);
                }
            });
        }
    }

    private async void Meddle(Mate mate, BotOwner scav)
    {
        try
        {
            if (!CanMeddle(mate, scav))
            {
                _meddling = false;
                return;
            }

            var insult = _outbursts++ % 3 != 0;
            var voice = insult ? VoiceByThemselves(mate.Bot.GetPlayer) : VoiceToPlayer(mate.Bot.GetPlayer);
            var language = voice?.Language ?? PanelSettings.Language;
            var remark = insult ? Remark.Insult : Remark.Object;
            var i = Random.Shared.Next(ParleyLines.For(remark, language).Length);
            var outburst = new Outburst(ParleyLines.For(remark, language)[i], ParleyLines.For(remark, PanelSettings.Language)[i]);
            var ready = outburst;
            if (Plugin.Settings.UseAi.Value && !MustSave)
            {
                var prompt = MatePrompt.Meddle(Brief(mate, _squad.Listening), insult, language, PanelSettings.Voices.Expressive);
                var said = string.Join("\n", SaidWith(scav).Select(line => line.StartsWith("You: ", StringComparison.Ordinal) ? "Enemy: " + line[5..] : "Player: " + line[6..]));
                var answer = await _server.TalkAsync(prompt, said.Length > 0 ? said : "...", TimeSpan.FromSeconds(4)).ConfigureAwait(false);
                outburst = answer is { Ok: true, Text: not null } && Outburst.Parse(answer.Text) is { } parsed
                    ? new Outburst(ReadyChoice.WithoutNumbers(parsed.Say), ReadyChoice.WithoutNumbers(parsed.Subtitle)) : outburst;
            }

            MainThread.Run(() =>
            {
                _meddling = false;
                // The talk may be over by now, or the player may have silenced them
                if (_disposed || !CanMeddle(mate, scav))
                {
                    return;
                }

                Subtitles.Mate(mate.Info.Label, Delivery.Strip(outburst.Subtitle));
                if (insult)
                {
                    GroupOf(scav).Tension++;
                    Remember(scav, "Them", $"({mate.Info.Name}, their teammate) {outburst.Subtitle}", true);
                }

                SayAloud(mate.Bot, outburst.Say, voice, insult ? EPhraseTrigger.Toxic : EPhraseTrigger.Negative, !insult, once: outburst != ready);
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
            MainThread.Run(() => _meddling = false);
        }
    }

    private bool CanMeddle(Mate mate, BotOwner scav) =>
        // Not between the player's words and the answer: it would sound like the answer
        !IsBusy && mate.IsAwake && !mate.IsQuiet && scav != null && !scav.IsDead && GroupOf(scav).Talking && Vector3.Distance(mate.Bot.Position, scav.Position) <= TalkRange;

    private void Later(float seconds, Action action) => _later.Add((Time.time + seconds, action));

    /// <summary>One of them at random, but not one heard a moment ago if there is another.</summary>
    private string Pick(string[] lines, BotOwner who) =>
        _picker.Pick(lines, VoiceToPlayer(who.GetPlayer) is { } voice ? line => _bank.Has(PanelSettings.Voices.Phrase(voice, line, ParleyLines.StyleOf(line))) : null);
}
