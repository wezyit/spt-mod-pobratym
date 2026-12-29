using EFT;
using Pobratym.Client.Talks;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Teammates who look after the player without being asked.</summary>
internal sealed partial class RaidSession
{
    private readonly Attention _attention = new();
    private float _nextWatch;

    private void WatchOverPlayer()
    {
        if (Time.time < _nextWatch || !PanelSettings.Enabled || !_squad.AnyoneListening)
        {
            return;
        }

        _nextWatch = Time.time + 1f;
        if (_kit.Now is not { } player)
        {
            return;
        }

        var all = _squad.Listening;
        var free = all.Where(mate => !mate.IsQuiet).ToArray();
        // Nobody hands out magazines in the middle of a fight, or talks over a negotiation
        var calm = !IsBusy && !_groups.Values.Any(group => group.Talking) && !all.Any(mate => mate.Fighting || mate.Attacked);
        var need = _attention.Look(player, calm && free.Length > 0, Time.time);
        if (need == Need.None)
        {
            return;
        }

        // Whoever was told to stay somewhere stays there
        var able = free.Where(mate => mate.Order == Order.Follow && mate.FromPlayer < 60f).ToArray();
        var language = PanelSettings.Language;
        Plugin.Logger.LogInfo($"The teammates notice: {need} ({player.Rounds} rounds, {player.SpareRounds} spare, health {player.Health})");
        if (need == Need.Wounds)
        {
            if (able.FirstOrDefault(mate => mate.CanTreat() == Remedy.Coming) is { } medic)
            {
                _squad.Obey(Order.Heal, [medic]);
                SayAsMate(medic, AttentionLines.Treating(language), EPhraseTrigger.Going, false);
            }
            else
            {
                SayAsMate(free[0], AttentionLines.Hurt(language), EPhraseTrigger.NeedMedkit, false);
            }

            return;
        }

        if (_kit.Gun is { } gun)
        {
            foreach (var mate in able)
            {
                // The last one is for their own weapon
                var magazines = new Kit(mate.Bot.GetPlayer).MagazinesFor(gun).ToArray();
                if (magazines.Length < 2)
                {
                    continue;
                }

                var magazine = magazines.MaxBy(magazine => magazine.Count)!;
                Plugin.Logger.LogInfo($"{mate.Info.Name} brings {Kit.NameOf(magazine)} with {magazine.Count} rounds");
                mate.Bring(magazine, () =>
                {
                    if (!_disposed && mate.IsAwake)
                    {
                        SayAsMate(mate, AttentionLines.Given(language), EPhraseTrigger.Roger, false);
                    }
                });
                SayAsMate(mate, AttentionLines.Bringing(language), EPhraseTrigger.Going, false);
                return;
            }
        }

        SayAsMate(free[0], AttentionLines.LowAmmo(language), EPhraseTrigger.NeedAmmo, false);
    }
}
