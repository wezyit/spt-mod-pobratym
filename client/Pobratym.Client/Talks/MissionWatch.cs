namespace Pobratym.Client.Talks;

/// <summary>What a teammate says about a mission without being asked.</summary>
/// <param name="Next">What to do now; null when nothing of it is left for this raid.</param>
/// <param name="AfterGoal">False for the reminder at the start of the raid.</param>
public sealed record MissionRemark(Mission Mission, Goal? Next, bool AfterGoal);

/// <summary>
/// When a teammate speaks of a mission: once at the start of the raid, then each time something of it gets done.
/// No game object here, so it can be tested.
/// </summary>
public sealed class MissionWatch
{
    /// <summary>Seconds before the reminder, so that everyone is there, and after which it is too late for it.</summary>
    public const float Settling = 20f, StartIsOver = 240f;
    /// <summary>How long what has been done stays worth a word, and the pause between two.</summary>
    public const float Fresh = 90f, Pause = 30f;

    private readonly HashSet<string> _open = [];
    private float? _began;
    private bool _reminded;
    private (string Mission, float At)? _done;
    private float _last = float.MinValue;

    /// <summary>The player has asked: there is nothing left to remind them of.</summary>
    public void Asked() => _reminded = true;

    /// <param name="canSpeak">False in a fight or while someone is talking: what is still fresh by the end is said then.</param>
    /// <returns>What to say now, or null. It counts as said.</returns>
    public MissionRemark? Look(IReadOnlyList<Mission> missions, bool canSpeak, float now)
    {
        _began ??= now;
        foreach (var mission in missions)
        {
            foreach (var goal in mission.Goals.Where(goal => goal.Id.Length > 0 && goal.Place != GoalPlace.Outside))
            {
                // Those already done when first seen are from another raid
                if (!goal.Done)
                {
                    _open.Add(goal.Id);
                }
                else if (_open.Remove(goal.Id))
                {
                    _done = (mission.Name, now);
                }
            }
        }

        if (_done is { } old && now > old.At + Fresh)
        {
            _done = null;
        }

        if (!canSpeak || now < _last + Pause)
        {
            return null;
        }

        if (_done is { } done)
        {
            _done = null;
            if (missions.FirstOrDefault(mission => mission.Name == done.Mission) is { } mission)
            {
                _reminded = true;
                _last = now;
                return new MissionRemark(mission, MissionLines.NextGoal(mission), true);
            }
        }

        if (!_reminded && now >= _began + Settling && now <= _began + StartIsOver && missions.FirstOrDefault(mission => mission.IsForHere) is { } today)
        {
            _reminded = true;
            _last = now;
            return new MissionRemark(today, MissionLines.NextGoal(today), false);
        }

        return null;
    }
}
