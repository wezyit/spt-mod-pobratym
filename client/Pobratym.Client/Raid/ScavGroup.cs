using EFT;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Something the player carries that a group wants for itself.</summary>
internal sealed class Wish(string id, string name, bool isBackpack)
{
    public string Id => id;
    public string Name => name;
    public bool IsBackpack => isBackpack;
    /// <summary>They have told the player.</summary>
    public bool Asked { get; set; }
    /// <summary>The AI has been told of it, with the weapon already down: its "condition" line is about this.</summary>
    public bool InPrompt { get; set; }
}

/// <summary>
/// One group of scavs and what it thinks of the player. The game decides hostility for whole groups,
/// so a truce is always with the group.
/// </summary>
/// <param name="isMate">Whether that profile is one of the player's teammates: their bullets count as the player's.</param>
internal sealed class ScavGroup(BotsGroup group, Player player, Func<string, bool> isMate)
{
    private const string Reason = "Pobratym";
    private float _truceStart;
    private bool _wasEnemy;
    private float _nextNews;
    // How the game judged the player before the talk
    private (EWarnBehaviour, EWarnBehaviour, int)? _rule;

    public BotsGroup Group { get; } = group;
    public bool Truce { get; private set; }
    /// <summary>While the player is speaking the group may hold fire; this is when it stops waiting.</summary>
    public float ListenUntil { get; private set; }
    public float NextListen { get; set; }
    public float NextAnswer { get; set; }
    public int Refusals { get; set; }
    public int FriendsKilled { get; set; }
    public bool HoldsFire => Truce || ListenUntil > 0f;
    /// <summary>When they began to hold fire, or made the truce.</summary>
    public float HoldsSince => _truceStart;

    // ---- A talk of more than one sentence ----
    private const float TurnSeconds = 18f;
    private const float LongestTalk = 90f;
    private const float LastWordsSeconds = 4f;
    /// <summary>Seconds without seeing the player before seeing them again is a new meeting.</summary>
    public const float MeetingPause = 90f;
    private float _talkEnd;
    private int _turnsLeft;
    private bool _closing;

    /// <summary>They are all waiting to see where the talk leads.</summary>
    public bool Talking => _turnsLeft > 0 && ListenUntil > 0f && !_closing;
    /// <summary>Who does the talking for them.</summary>
    public string? Speaker { get; set; }
    /// <summary>How many times the player's teammates have insulted them.</summary>
    public int Tension { get; set; }
    /// <summary>The player has waved at them.</summary>
    public bool Greeted { get; set; }
    public int Openings { get; set; }
    /// <summary>When meeting the player will be a new meeting: until then they have already chosen between words and bullets.</summary>
    public float NextChallenge { get; set; }
    /// <summary>The same for a player too far away to speak to.</summary>
    public float NextNotice { get; set; }
    /// <summary>Whether they have ever had to choose between words and bullets.</summary>
    public bool HasMet => NextChallenge > 0f || NextNotice > 0f || HasSpoken || Truce || WasBetrayed;
    /// <summary>They have seen the player from afar and are waiting to see who it is, until then.</summary>
    public float WaryUntil { get; private set; }
    /// <summary>They are waiting only to be close enough to threaten the player before shooting.</summary>
    public bool MeansHarm { get; set; }
    /// <summary>For the log: why they are as they are with the player.</summary>
    public string Mood { get; set; } = "they had not met the player yet";
    public float NextShotNews { get; set; }
    /// <summary>They have spoken to the player: from then on they go on shouting in a fight too.</summary>
    public bool HasSpoken { get; set; }
    /// <summary>Who has just said something to the player, and when: what the player says next is the answer.</summary>
    public string? LastVoice { get; set; }
    public float LastVoiceAt { get; set; } = float.NegativeInfinity;
    public float NextTaunt { get; set; }
    /// <summary>Seconds in which bullets don't break an agreement made in the middle of a fight: they had already left, or almost.</summary>
    public float Grace { get; set; }
    private float _blastUntil;
    // By bot: when a grenade thrown before the agreement hit them
    private readonly Dictionary<string, float> _oldBlasts = [];

    /// <summary>They have agreed in the middle of a fight. A grenade that had already left the hand takes longer than a bullet.</summary>
    public void ExpectBlasts(float seconds) => _blastUntil = Time.time + seconds;

    /// <summary>Whether what has just killed one of them belongs to the fight before the agreement.</summary>
    public bool IsFromBefore(Player victim) => IsStopping || (HoldsFire && Time.time <= _blastUntil && IsBlast(victim));

    private static bool IsBlast(Player victim) => victim.LastDamageType is EDamageType.GrenadeFragment or EDamageType.Explosion;

    private bool WasOldBlast(BotOwner bot)
    {
        var at = bot.Memory.LastTimeHit;
        if (at <= _blastUntil && IsBlast(bot.GetPlayer))
        {
            // Kept, because bleeding would soon take the place of the grenade as their last damage
            _oldBlasts[bot.ProfileId] = at;
        }

        return _oldBlasts.TryGetValue(bot.ProfileId, out var known) && known == at;
    }

    /// <summary>Bullets of the fight that has just stopped are still flying.</summary>
    public bool IsStopping => HoldsFire && Time.time - _truceStart <= Grace;
    public int Taunts { get; set; }
    // They only waited: no word was said
    private bool _onlyWatched;
    public bool IsWary => WaryUntil > Time.time && ListenUntil > 0f && !Talking && !Truce;
    /// <summary>When the talk began.</summary>
    public float TalkSince { get; private set; }
    /// <summary>The player has said or shown something in this talk.</summary>
    public bool WasAnswered { get; set; }
    public float NextOpening { get; set; }
    /// <summary>The player shot at them after an agreement: no more talking in this raid.</summary>
    public bool WasBetrayed { get; private set; }
    /// <summary>When a false peace may show itself; 0 for an honest one.</summary>
    public float TrickFrom { get; set; }
    public float TrickUntil { get; set; }

    /// <summary>They don't shoot, but too far away to say so.</summary>
    public void Watch(float seconds)
    {
        WaryUntil = Time.time + seconds;
        MeansHarm = false;
        _onlyWatched = true;
        Listen(seconds);
    }

    /// <summary>They have the player in their sights and say so: the shots come with <see cref="Strike"/>.</summary>
    public void Threaten(float seconds)
    {
        WaryUntil = 0f;
        MeansHarm = false;
        _onlyWatched = false;
        HasSpoken = true;
        Listen(seconds);
    }

    /// <summary>From words to bullets, knowing where the player is.</summary>
    /// <param name="attacked">They know where the player is.</param>
    public void Strike(bool attacked = true)
    {
        if (!Truce && Group.MembersCount > 0)
        {
            EndTalk();
            ListenUntil = 0f;
            BackToWar(attacked);
        }
    }

    public void BeginTalk(int turns)
    {
        HasSpoken = true;
        _onlyWatched = MeansHarm = false;
        if (!Talking)
        {
            TalkSince = Time.time;
            WasAnswered = false;
        }

        WaryUntil = 0f;
        _turnsLeft = turns;
        _talkEnd = Time.time + LongestTalk;
        _closing = false;
        Listen(TurnSeconds);
    }

    /// <summary>One sentence of the player's has been answered without an agreement. False when it was the last.</summary>
    public bool UseTurn()
    {
        _turnsLeft = Math.Max(0, _turnsLeft - 1);
        return _turnsLeft > 0;
    }

    /// <summary>They would make peace if the player lowered the weapon.</summary>
    public Demand? Demand { get; set; }
    /// <summary>What they want the player to leave here before any peace.</summary>
    public Wish? Wish { get; set; }
    /// <summary>They have already chosen whether to want something: once per raid.</summary>
    public bool HasWished { get; set; }
    /// <summary>What the player left to them: taking it back in front of them ends the peace.</summary>
    public Wish? Paid { get; set; }
    /// <summary>They would be shooting at the player if it weren't for the talk.</summary>
    public bool IsHostile => !Truce && (Group.IsEnemy(player.Cast<IPlayer>()) || (ListenUntil > 0f && _wasEnemy));

    /// <summary>They said no: the player has a moment to take cover before the shooting starts.</summary>
    public void LastWords()
    {
        if (!Truce)
        {
            Listen(LastWordsSeconds);
            CloseTalk();
        }
    }

    /// <summary>Seconds before they do something about it.</summary>
    public float Patience => Demand?.Left ?? ListenUntil - Time.time;
    public float NextHurry { get; set; }

    public bool TalkHasExpired => Talking && Time.time > ListenUntil;

    /// <summary>Nothing came of it. The player gets a moment to hear so before the shooting starts again.</summary>
    public void CloseTalk()
    {
        _closing = true;
        WaryUntil = 0f;
        _turnsLeft = 0;
        Demand = null;
        Wish = null;
        ListenUntil = Time.time + LastWordsSeconds;
    }

    private void EndTalk()
    {
        Demand = null;
        _turnsLeft = 0;
        _closing = false;
    }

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
        if (Truce || _closing)
        {
            return;
        }

        if (ListenUntil <= 0f)
        {
            _wasEnemy = Group.IsEnemy(player);
            _truceStart = Time.time;
        }

        // Nobody can keep them waiting forever by pressing the key
        ListenUntil = _turnsLeft > 0 ? Math.Min(Time.time + seconds, _talkEnd) : Time.time + seconds;
        HoldFire();
    }

    public void StopListening()
    {
        if (ListenUntil <= 0f || (_closing && Time.time < ListenUntil))
        {
            return;
        }

        if (IsWary)
        {
            ListenUntil = WaryUntil;
            return;
        }

        if (Talking && Time.time < _talkEnd)
        {
            // It's the player's turn again
            ListenUntil = Math.Min(Time.time + TurnSeconds, _talkEnd);
            return;
        }

        EndTalk();
        ListenUntil = 0f;
        if (!Truce && Group.MembersCount > 0)
        {
            if (_wasEnemy)
            {
                var watched = _onlyWatched;
                BackToWar(false);
                if (watched)
                {
                    // Nobody has spoken yet: seeing the player again is a new meeting, not a reason to shoot without a word
                    NextChallenge = NextNotice = 0f;
                    Mood = "they waited, and the player never came close";
                }
            }
            else if (_rule is { } rule)
            {
                _rule = null;
                MateSquad.SetRule(Group, player.Side, rule);
            }
        }
    }

    public void MakeTruce()
    {
        EndTalk();
        Wish = null;
        WaryUntil = 0f;
        ListenUntil = 0f;
        Truce = true;
        _onlyWatched = MeansHarm = false;
        Mood = "they have a truce";
        _truceStart = Time.time;
        // Otherwise the game would soon remember that the player shot at them before the truce
        HitList(ids => ids.Remove(player.Id) | ids.Remove(player.RaidId));
        HoldFire();
        Plugin.Logger.LogInfo($"Truce with scav group {Group.Id}");
    }

    /// <param name="byPlayer">They shot. Otherwise it is the group that has had enough.</param>
    public void Betray(string why, bool byPlayer)
    {
        WasBetrayed |= byPlayer;
        TrickFrom = 0f;
        Wish = null;
        Paid = null;
        EndTalk();
        Plugin.Logger.LogInfo($"Scav group {Group.Id} is hostile again: {why}");
        Truce = false;
        Mood = why;
        ListenUntil = 0f;
        // A talk that ends in shots can start again in the middle of them; a broken word weighs more
        Refusals += byPlayer ? 2 : 1;
        if (Group.MembersCount > 0)
        {
            BackToWar(true);
        }
    }

    /// <summary>What has just hurt them was no doing of the player's, and nobody is left who could take it badly.</summary>
    public void Overlook()
    {
        if (Truce)
        {
            _truceStart = Time.time;
        }
    }

    /// <summary>Returns true when the player broke the truce.</summary>
    public bool Tick()
    {
        if (!HoldsFire || Group.MembersCount == 0)
        {
            return false;
        }

        if (WasHurtSince(_truceStart + Grace))
        {
            return true;
        }

        // The end of a talk is announced by the session: see TalkHasExpired
        if (!Truce && !Talking && Time.time > ListenUntil)
        {
            StopListening();
            return false;
        }

        return false;
    }

    /// <summary>
    /// At every frame, because one is enough to take aim: the game judges the player again on its own events,
    /// and each bot also has a memory of its own.
    /// </summary>
    public void Guard()
    {
        if (!HoldsFire || Group.MembersCount == 0)
        {
            return;
        }

        var person = player.Cast<IPlayer>();
        var turned = Group.IsEnemy(person) || Group.BotGroupHostility.Warns.ContainsKey(person);
        if (turned)
        {
            HoldFire();
        }
        else
        {
            foreach (var bot in Members)
            {
                if (bot.Memory.GoalEnemy?.Person?.ProfileId == player.ProfileId || bot.EnemiesController?.IsEnemy(person) == true)
                {
                    turned = true;
                    MateSquad.Forget(bot, player);
                }
            }
        }

        if (turned && Time.time >= _nextNews)
        {
            _nextNews = Time.time + 10f;
            Plugin.Logger.LogInfo($"The game had turned group {Group.Id} against the player during {(Truce ? "a truce" : "a talk")}; stopped");
        }
    }

    private void HoldFire()
    {
        // Also what the game decides from: otherwise it would come to the same conclusion again
        _rule ??= MateSquad.SetRule(Group, player.Side, (EWarnBehaviour.Neutral, EWarnBehaviour.Neutral, 0));
        SetHostility(BotHostilityStatus.Neutral);
        foreach (var bot in Members)
        {
            MateSquad.Forget(bot, player);
            bot.ShootData?.EndShoot();
        }
    }

    /// <param name="attacked">They know where the player is. Otherwise they must see them first.</param>
    private void BackToWar(bool attacked)
    {
        // They have just finished talking
        NextChallenge = NextNotice = Time.time + MeetingPause;
        // "Enough talk" and "let's talk" can't come one after the other
        NextOpening = Time.time + MeetingPause;
        WaryUntil = 0f;
        if (_rule is { } rule)
        {
            _rule = null;
            MateSquad.SetRule(Group, player.Side, rule);
        }

        SetHostility(BotHostilityStatus.Enemy);
        Remind(Group, player, attacked);
        Plugin.Logger.LogInfo($"Scav group {Group.Id} fights again: {Members.Count(bot => bot.EnemiesController?.IsEnemy(player.Cast<IPlayer>()) == true)} of {Members.Count()} know the player, "
            + $"{Members.Count(bot => bot.Memory.GoalEnemy != null)} have someone to fight");
    }

    /// <summary>
    /// While they held fire each of them forgot this person, and a bot's eyes only look for whoever is in its own memory:
    /// without this they would stand still under fire, although their group is at war.
    /// </summary>
    /// <param name="attacked">Who has just attacked them: they turn on them at once.</param>
    public static void Remind(BotsGroup group, Player who, bool attacked)
    {
        try
        {
            var person = who.Cast<IPlayer>();
            if (group.BotGroupHostility.Enemies is not { } enemies || !enemies.TryGetValue(person, out var info) || info == null)
            {
                Plugin.Logger.LogWarning($"Scav group {group.Id} doesn't have {who.Profile.Nickname} among its enemies");
                return;
            }

            BotOwner? closest = null;
            for (var i = 0; i < group.MembersCount; i++)
            {
                if (group.Member(i)?.TryCast<BotOwner>() is not { IsDead: false, Memory: not null } bot)
                {
                    continue;
                }

                if (bot.EnemiesController?.IsEnemy(person) == false)
                {
                    bot.Memory.AddEnemyInfo(person, info, false);
                }

                closest = closest == null || Vector3.Distance(bot.Position, who.Position) < Vector3.Distance(closest.Position, who.Position) ? bot : closest;
            }

            if (closest == null || !attacked)
            {
                return;
            }

            // The shot tells them where to look
            group.ReportAboutEnemy(person, EEnemyPartVisibleType.Sence, closest);
            for (var i = 0; i < group.MembersCount; i++)
            {
                if (group.Member(i)?.TryCast<BotOwner>() is not { IsDead: false, Memory.GoalEnemy: null } bot)
                {
                    continue;
                }

                group.CalcGoalForBot(bot);
                if (bot.Memory.GoalEnemy == null && bot.EnemiesController?.EnemyInfos is { } infos && infos.TryGetValue(person, out var known) && known != null)
                {
                    bot.Memory.GoalEnemy = known;
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Scav group {group.Id} can't be reminded of its enemy: {e}");
        }
    }

    private void SetHostility(BotHostilityStatus status) =>
        Group.BotGroupHostility.UpdatePlayerHostilityCollection(player.Cast<IPlayer>(), new HostilityEvaluationResult(status, Reason));

    private bool WasHurtSince(float time) =>
        Members.Any(bot => bot.Memory.LastTimeHit > time && !WasOldBlast(bot)
            && (bot.Memory.LastAgressorId == player.Id || bot.Memory.LastAgressorId == player.RaidId
                // The teammates need a moment to stop
                || (bot.Memory.LastTimeHit > time + 2.5f && bot.GetPlayer.LastAggressor?.ProfileId is { } id && isMate(id))));

    private bool HitList(Func<Il2CppSystem.Collections.Generic.HashSet<int>, bool> use)
    {
        var ids = Group.BotGroupHostility.InnerHostilityData?.EnemiesByHit;
        return ids != null && use(ids);
    }
}
