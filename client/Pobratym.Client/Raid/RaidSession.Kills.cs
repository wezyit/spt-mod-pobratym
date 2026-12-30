using EFT;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using UnityEngine;
using Random = System.Random;

namespace Pobratym.Client.Raid;

/// <summary>Teammates who say when an enemy goes down, and when they see no other.</summary>
internal sealed partial class RaidSession
{
    private readonly KillCalls _kills = new();
    private string? _lastCaller;

    private void HearOfKill(string enemy, Mate? killer, IReadOnlyList<Mate> witnesses)
    {
        // The trigger-happy one has just fired at someone they should have spared: that is for the others to tell them off
        if (_slip?.Target is { } spared && spared.ProfileId == enemy)
        {
            return;
        }

        _kills.Fell(killer?.Bot.ProfileId, witnesses.Select(mate => mate.Bot.ProfileId), Time.time);
    }

    private void FollowKills()
    {
        if (!PanelSettings.Enabled)
        {
            return;
        }

        try
        {
            // Not over the player, a negotiation or another teammate
            var free = !IsBusy && !_groups.Values.Any(group => group.Talking);
            var able = _squad.Listening.Where(mate => !mate.IsQuiet).ToArray();
            var language = PanelSettings.Language;
            if (_kills.Next(free, able.Select(mate => mate.Bot.ProfileId).ToArray(), Time.time) is { } call)
            {
                var mate = able.First(one => one.Bot.ProfileId == call.Speaker);
                _lastCaller = call.Speaker;
                Plugin.Logger.LogInfo($"{mate.Info.Name} calls {call.Count} down, {(call.Own ? "their own" : "confirming")}, {mate.FromPlayer:0} m from the player");
                SayAsMate(mate, AnyOf(KillCalls.Lines(call.Count, call.Own, language)), EPhraseTrigger.OnEnemyDown, turn: false);
            }
            else if (able.Length > 0 && _kills.IsClear(free, Time.time - _lastPlayerShot < 5f || _squad.InTrouble, Time.time))
            {
                // A second voice, when there is one
                var mate = able.FirstOrDefault(one => one.Bot.ProfileId != _lastCaller) ?? able[0];
                Plugin.Logger.LogInfo($"{mate.Info.Name} sees no other enemy");
                SayAsMate(mate, AnyOf(KillCalls.ClearLines(language)), EPhraseTrigger.Clear, turn: false);
            }
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }
    }

    private static string? AnyOf(string[] lines) => lines.Length == 0 ? null : lines[Random.Shared.Next(lines.Length)];
}
