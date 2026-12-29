using EFT;
using EFT.Interactive;
using EFT.Quests;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Pobratym.Client.Talks;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>The missions that the player has accepted, read live from the game so that the teammates can speak of them.</summary>
internal sealed partial class RaidSession
{
    private (float Until, IReadOnlyList<Mission> List) _missions = (0f, []);
    /// <summary>The points of the map where missions ask to go or to leave something, by the game's name for them.</summary>
    private ILookup<string, Vector3>? _missionPoints;
    private string _toldMissions = "";
    private readonly MissionWatch _missionWatch = new();
    private float _nextMissionWatch;
    /// <summary>What never changes of a goal, by the game's object: its words take the game some work each time.</summary>
    private readonly Dictionary<IntPtr, (string Text, bool Outside, List<string> Zones, List<string> Maps)> _knownGoals = [];

    /// <summary>One teammate recalls the mission at the start, and says a word when something of it gets done.</summary>
    private void WatchMissions()
    {
        if (Time.time < _nextMissionWatch || !PanelSettings.Enabled || !_squad.AnyoneListening)
        {
            return;
        }

        _nextMissionWatch = Time.time + 5f;
        var speaker = _squad.Listening.FirstOrDefault(mate => !mate.IsQuiet);
        if (_missionWatch.Look(OpenMissions(), IsCalm && speaker != null, Time.time) is { } remark
            && MissionLines.Say(remark, PanelSettings.Language) is { } line)
        {
            Plugin.Logger.LogInfo($"A teammate {(remark.AfterGoal ? "notices progress in" : "recalls")} the mission {remark.Mission.Name}");
            SayAsMate(speaker!, line, EPhraseTrigger.Roger, once: true);
        }
    }

    /// <summary>Read again at most every two seconds: every teammate who hears a sentence asks for them. Only on the main thread.</summary>
    private IReadOnlyList<Mission> OpenMissions()
    {
        if (Time.time >= _missions.Until)
        {
            _missions = (Time.time + 2f, ReadMissions());
        }

        return _missions.List;
    }

    private IReadOnlyList<Mission> ReadMissions()
    {
        var found = new List<Mission>();
        try
        {
            if (_player.QuestController is not { Quests: { } book } controller)
            {
                return found;
            }

            for (var i = 0; i < book.Count; i++)
            {
                try
                {
                    var quest = book[i];
                    // Those that the game keeps to itself would give the story away
                    if (quest is { QuestStatus: EQuestStatus.Started or EQuestStatus.AvailableForFinish, Template: { IsInvisible: false } template }
                        && controller.IsQuestForCurrentProfile(quest) && Words(quest.Name) is { Length: > 0 } name)
                    {
                        found.Add(new Mission(name, TraderName(template.TraderId), Words(template.Description), Goals(quest, template),
                            quest.QuestStatus == EQuestStatus.AvailableForFinish));
                    }
                }
                catch (Exception e)
                {
                    // The others may be fine
                    Plugin.Logger.LogWarning($"Can't read a mission: {e.Message}");
                }
            }

            var told = string.Join("; ", found.Select(mission => $"{mission.Name} ({(mission.IsForHere ? "here" : mission.CanBeDoneNow ? "any map" : "not here")}, {mission.Goals.Count(goal => goal.Done)}/{mission.Goals.Count})"));
            if (told != _toldMissions)
            {
                _toldMissions = told;
                Plugin.Logger.LogInfo($"The teammates know {found.Count} missions: {told}");
            }
        }
        catch (Exception e)
        {
            // Talking works without them
            Plugin.Logger.LogWarning($"Can't read the missions: {e}");
        }

        return found;
    }

    private Goal[] Goals(Quest quest, QuestTemplate template)
    {
        var goals = new List<Goal>();
        if (quest.Conditions is not { } all || !all.TryGetValue(EQuestStatus.AvailableForFinish, out var conditions) || conditions == null)
        {
            return [];
        }

        for (var i = 0; i < conditions.Count; i++)
        {
            var condition = conditions[i];
            // Some steps appear only after others: the player doesn't see them yet, so nobody speaks of them
            if (condition == null || !quest.CheckVisibilityStatus(condition))
            {
                continue;
            }

            if (!_knownGoals.TryGetValue(condition.Pointer, out var known))
            {
                var where = WhereOf(condition);
                _knownGoals[condition.Pointer] = known = (Words(condition.FormattedDescription), IsOutside(condition), where.Zones, where.Maps);
            }

            var (text, outside, zones, maps) = known;
            if (text.Length == 0)
            {
                continue;
            }

            var points = zones.SelectMany(zone => MissionPoints[zone]).ToArray();
            var place = MissionMaps.Place(outside, template.LocationId, maps, zones.Count > 0 && MissionPoints.Count > 0, points.Length > 0, World.LocationId);
            var nearest = points.OrderBy(point => Vector3.Distance(point, _player.Position)).Cast<Vector3?>().FirstOrDefault();
            goals.Add(new Goal(text, quest.IsConditionDone(condition), place, Progress(quest, condition), (int)condition.value,
                nearest is { } spot ? FromPlayer(spot) : null, nearest is { } there ? PlaceAt(there) : null, condition.id.ToString()));
        }

        return [.. goals];
    }

    private static int Progress(Quest quest, Condition condition) =>
        condition.value > 1f && quest.ProgressCheckers is { } checkers && checkers.TryGetValue(condition, out var checker) && checker != null && checker.HasGetter()
            ? (int)checker.CurrentValue
            : 0;

    /// <summary>What isn't done in a raid.</summary>
    private static bool IsOutside(Condition condition) =>
        condition.TryCast<ConditionHandoverItem>() != null || condition.TryCast<ConditionWeaponAssembly>() != null || condition.TryCast<ConditionTraderLoyalty>() != null
        || condition.TryCast<ConditionTraderStanding>() != null || condition.TryCast<ConditionQuest>() != null || condition.TryCast<ConditionSkill>() != null
        || condition.TryCast<ConditionHideoutArea>() != null || condition.TryCast<ConditionSellItemToTrader>() != null;

    /// <summary>The points and the maps that a goal names, also in the conditions inside it: "kill" and "at the dormitories" are two of them.</summary>
    private static (List<string> Zones, List<string> Maps) WhereOf(Condition condition)
    {
        var (zones, maps) = (new List<string>(), new List<string>());
        Add(condition);
        if (condition.TryCast<ConditionCounterCreator>()?.Conditions is { } inside)
        {
            for (var i = 0; i < inside.Count; i++)
            {
                Add(inside[i]);
            }
        }

        return (zones, maps);

        void Add(Condition one)
        {
            AddAll(zones, one.TryCast<ConditionZone>()?.zoneIds);
            AddAll(zones, one.TryCast<ConditionInZone>()?.zoneIds);
            AddAll(maps, one.TryCast<ConditionLocation>()?.target);
            foreach (var zone in new[] { one.TryCast<ConditionVisitPlace>()?.target, one.TryCast<ConditionLaunchFlare>()?.zoneID })
            {
                if (!string.IsNullOrEmpty(zone))
                {
                    zones.Add(zone);
                }
            }
        }

        static void AddAll(List<string> to, Il2CppStringArray? from)
        {
            for (var i = 0; i < (from?.Length ?? 0); i++)
            {
                if (!string.IsNullOrEmpty(from![i]))
                {
                    to.Add(from[i]);
                }
            }
        }
    }

    private ILookup<string, Vector3> MissionPoints => _missionPoints ??= Resources.FindObjectsOfTypeAll(Il2CppType.Of<TriggerWithId>())
        .Select(found => found.TryCast<TriggerWithId>()).OfType<TriggerWithId>()
        .Where(point => point.gameObject.scene.IsValid() && !string.IsNullOrEmpty(point.Id))
        .ToLookup(point => point.Id, point => point.transform.position);

    private string MapName => World.LocationId is { Length: > 0 } id ? Words(id.Localized()) is { Length: > 0 } name ? name : id : "unknown";

    private static string TraderName(string? id) => string.IsNullOrEmpty(id) ? "" : Words($"{id} Nickname".Localized());

    /// <summary>Empty when the game has no words for it and gives back the key instead.</summary>
    private static string Words(string? text) =>
        string.IsNullOrWhiteSpace(text) || (text.Length >= 24 && text[..24].All(char.IsAsciiHexDigit)) ? "" : text.Trim();
}
