using EFT;
using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using UnityEngine;
using Random = System.Random;

namespace Pobratym.Client.Raid;

/// <summary>Scavs who give up by themselves: to the player, or to a PMC the player can see or hear.</summary>
internal sealed partial class RaidSession
{
    /// <summary>Metres from the player within which others surrender to each other: further away nobody would know.</summary>
    private const float SceneRange = 60f;
    private const float SceneFace = 35f;
    private const float ScenePause = 90f;
    private const float SecondsOnKnees = 25f;

    private readonly HashSet<string> _triedToYield = [];
    private Scene? _scene;
    private float _nextSceneLook;
    private float _nextScene;

    /// <summary>A scav on their knees in front of a PMC. One at a time.</summary>
    private sealed class Scene(BotOwner scav, BotOwner pmc)
    {
        public BotOwner Scav => scav;
        public BotOwner Pmc => pmc;
        public BotsGroup ScavGroup { get; } = scav.BotsGroup;
        public BotsGroup PmcGroup { get; } = pmc.BotsGroup;
        public string ScavId { get; } = scav.ProfileId;
        public string PmcId { get; } = pmc.ProfileId;
        public float JudgeAt { get; } = Time.time + 6f;
        public Fate? Verdict { get; set; }
        public float EndAt { get; set; }
    }

    /// <summary>Whoever has chosen words says "stop"; the most frightened come out with the hands up instead.</summary>
    private void SpeakFirst(BotOwner bot, ScavGroup group)
    {
        var chance = Odds.ToGiveUp(Look(bot, 0f));
        if (Random.Shared.NextSingle() >= chance)
        {
            Challenge(bot, group);
            return;
        }

        Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} gives up without being asked, chance {chance:P0}");
        group.HasSpoken = true;
        group.MakeTruce();
        var line = Pick(ParleyLines.For(Remark.GiveUp, PanelSettings.Language), bot);
        Remember(bot, "You", line);
        Say(bot, line, EPhraseTrigger.HoldFire);
        Capture(bot, true);
    }

    // ---- To other PMCs ----

    private void FollowSurrenders()
    {
        try
        {
            if (_scene is { } scene)
            {
                if (!FollowScene(scene))
                {
                    _scene = null;
                    _nextScene = Time.time + ScenePause;
                }
            }
            else if (Time.time >= _nextSceneLook)
            {
                _nextSceneLook = Time.time + 1f;
                LookForScene();
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The surrender to a PMC is over: {e}");
            if (_scene is { } broken)
            {
                _scene = null;
                _nextScene = Time.time + ScenePause;
                Quarter.End(broken.ScavGroup, broken.PmcGroup);
                SetFree(broken, false);
            }
        }
    }

    private void LookForScene()
    {
        if (Time.time < _nextScene || !PanelSettings.Enabled || !Plugin.Settings.SurrenderToOthers.Value || IsBusy || _groups.Values.Any(group => group.Talking))
        {
            return;
        }

        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var scav = players[i]?.AIData?.BotOwner;
            if (scav == null || scav.IsDead || scav.BotState != EBotState.Active || scav.BotsGroup == null || KindOf(scav) != Kind.Scav
                || RoleOf(scav) == "marksman" || _squad.Find(scav.ProfileId) != null || _captives.ContainsKey(scav.ProfileId)
                || _talkers.ContainsKey(scav.ProfileId) || Vector3.Distance(scav.Position, _player.Position) > SceneRange
                || scav.Memory?.GoalEnemy is not { IsVisible: true } enemy || enemy.Person?.AIData?.BotOwner is not { } pmc
                || pmc.IsDead || pmc.BotsGroup == null || KindOf(pmc) != Kind.Pmc || _squad.Find(pmc.ProfileId) != null
                || _talkers.ContainsKey(pmc.ProfileId) || Vector3.Distance(scav.Position, pmc.Position) > SceneFace)
            {
                continue;
            }

            var group = GroupOf(scav);
            // Not in the middle of something between the player and one of the two
            if (group.HoldsFire || IsInFight(group) || IsInFight(GroupOf(pmc)) || !_triedToYield.Add(scav.ProfileId))
            {
                continue;
            }

            // What the player has done to them is of no matter here
            var chance = Odds.ToYield(Look(scav, 0f));
            if (Random.Shared.NextSingle() >= chance || !Quarter.Prepare())
            {
                Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} won't surrender to {pmc.Profile.Info.Nickname}, chance {chance:P0}");
                continue;
            }

            Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} surrenders to {pmc.Profile.Info.Nickname}, {Vector3.Distance(scav.Position, pmc.Position):0} m between them, "
                + $"{Vector3.Distance(scav.Position, _player.Position):0} m from the player, chance {chance:P0}");
            _scene = new Scene(scav, pmc);
            Quarter.Give(scav.BotsGroup, pmc.BotsGroup);
            // The player's team has no quarrel with someone on their knees either
            group.MakeTruce();
            var toPmc = pmc.GetPlayer;
            Capture(scav, Random.Shared.NextSingle() < Odds.ToComeForward(Look(scav, 0f)), toPmc);
            _talkers[pmc.ProfileId] = new Talker(pmc, scav.GetPlayer);
            SayToOthers(scav, Remark.GiveUp, EPhraseTrigger.HoldFire);
            return;
        }
    }

    /// <returns>False when it is over.</returns>
    private bool FollowScene(Scene scene)
    {
        if (scene.Scav == null || scene.Scav.IsDead)
        {
            Quarter.End(scene.ScavGroup, scene.PmcGroup);
            Dismiss(scene);
            return false;
        }

        var pmcIsGone = scene.Pmc == null || scene.Pmc.IsDead;
        if (!_captives.ContainsKey(scene.ScavId))
        {
            // The player has let them go, or has shot at them
            Dismiss(scene);
            return false;
        }

        if (scene.Verdict == null)
        {
            if (pmcIsGone || scene.Pmc!.Memory?.GoalEnemy is { IsVisible: true })
            {
                Plugin.Logger.LogInfo($"{scene.Scav.Profile.Info.Nickname} runs: the PMC {(pmcIsGone ? "is dead" : "has someone else to think about")}");
                Dismiss(scene);
                SetFree(scene, true);
                return false;
            }

            if (Time.time >= scene.JudgeAt && !IsBusy)
            {
                Judge(scene);
            }

            return true;
        }

        if (Time.time < scene.EndAt)
        {
            return true;
        }

        // Even a PMC who meant to shoot may not have managed
        SetFree(scene, true);
        return false;
    }

    private void Judge(Scene scene)
    {
        var verdict = Odds.ToPrisoner(CourageOf(scene.PmcId), PanelSettings.Aggressiveness, Random.Shared.NextSingle());
        scene.Verdict = verdict;
        Plugin.Logger.LogInfo($"{scene.Pmc.Profile.Info.Nickname} decides about {scene.Scav.Profile.Info.Nickname}: {verdict}");
        SayToOthers(scene.Pmc, verdict switch { Fate.Shoot => Remark.NoMercy, Fate.SendAway => Remark.LetGo, _ => Remark.StayDown }, EPhraseTrigger.OnFight);
        scene.EndAt = Time.time + (verdict switch { Fate.Shoot => 12f, Fate.SendAway => 1.5f, _ => SecondsOnKnees });
        if (verdict == Fate.Shoot)
        {
            // Time for the player to do something about it
            Later(2f, () =>
            {
                if (_scene != scene || scene.Scav == null || scene.Scav.IsDead || scene.Pmc == null || scene.Pmc.IsDead || !_captives.ContainsKey(scene.ScavId))
                {
                    return;
                }

                Dismiss(scene);
                Quarter.End(scene.ScavGroup, scene.PmcGroup);
                ScavGroup.Remind(scene.PmcGroup, scene.Scav.GetPlayer, true);
            });
        }
        else
        {
            Later(3f, () => Dismiss(scene));
        }
    }

    /// <summary>The PMC goes back to their own business.</summary>
    private void Dismiss(Scene scene)
    {
        if (!_talkers.Remove(scene.PmcId, out var talker) || talker.IsGone)
        {
            return;
        }

        if (GroupOf(talker.Bot).Talking)
        {
            // In the meantime they have begun to talk with the player
            _talkers[scene.PmcId] = new Talker(talker.Bot, _player);
        }
        else
        {
            talker.Release();
        }
    }

    /// <param name="runs">Away from the PMC. Otherwise the game decides.</param>
    private void SetFree(Scene scene, bool runs)
    {
        if (!_captives.Remove(scene.ScavId, out var captive) || captive.IsGone)
        {
            return;
        }

        captive.Release();
        _leaving.Add(captive);
        if (runs && !_talkers.ContainsKey(scene.ScavId))
        {
            var talker = new Talker(captive.Bot, scene.Pmc != null && !scene.Pmc.IsDead ? scene.Pmc.GetPlayer : _player);
            talker.Part(true);
            _talkers[scene.ScavId] = talker;
        }
    }

    /// <summary>In their own language, with the player's in the subtitles. Always ready-made lines: they are kept and paid only once.</summary>
    private void SayToOthers(BotOwner who, Remark remark, EPhraseTrigger bark)
    {
        var voice = VoiceByThemselves(who.GetPlayer);
        var language = voice?.Language ?? PanelSettings.Language;
        var i = Random.Shared.Next(ParleyLines.For(remark, language).Length);
        Subtitles.Scav(who.Profile.Info.Nickname, ParleyLines.For(remark, PanelSettings.Language)[i]);
        SayAloud(who, ParleyLines.For(remark, language)[i], voice, bark, false);
    }
}
