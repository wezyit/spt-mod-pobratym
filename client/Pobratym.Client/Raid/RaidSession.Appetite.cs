using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Teammates who get thirsty and hungry in a long raid: they use what they carry, or ask the player, who can drop them something.</summary>
internal sealed partial class RaidSession
{
    private readonly Dictionary<string, Appetite> _appetites = [];
    private readonly HashSet<string> _handedOver = [];
    private float _nextAppetite;
    private float _nextComplaint;

    private void FollowAppetites()
    {
        if (Time.time < _nextAppetite || !PanelSettings.Enabled || !_squad.AnyoneListening)
        {
            return;
        }

        _nextAppetite = Time.time + 2f;
        var all = _squad.Listening;
        foreach (var mate in all)
        {
            if (!_appetites.ContainsKey(mate.Info.Id))
            {
                _appetites[mate.Info.Id] = new Appetite(Time.time, UnityEngine.Random.value);
            }
        }

        if (IsBusy || _groups.Values.Any(group => group.Talking) || all.Any(mate => mate.Fighting || mate.Attacked))
        {
            return;
        }

        try
        {
            foreach (var mate in all)
            {
                if (mate.IsQuiet || mate.IsEating)
                {
                    continue;
                }

                var appetite = _appetites[mate.Info.Id];
                foreach (var craving in new[] { Craving.Thirst, Craving.Hunger })
                {
                    if (appetite.HasAsked(craving) && Dropped(craving, mate) is { } gift)
                    {
                        _handedOver.Add(gift.ItemId);
                        Plugin.Logger.LogInfo($"{mate.Info.Name} takes {Kit.NameOf(gift.Item)} from the player ({craving})");
                        mate.EatFromGround(gift, () => Had(mate, craving, AppetiteLines.Thanks(craving, PanelSettings.Language)));
                        return;
                    }
                }

                var now = appetite.Now(Time.time);
                if (now == Craving.None || Time.time < _nextComplaint)
                {
                    continue;
                }

                if (new Kit(mate.Bot.GetPlayer).Food.FirstOrDefault(food => Kit.IsFor(now, food)) is { } own)
                {
                    _nextComplaint = Time.time + 60f;
                    Plugin.Logger.LogInfo($"{mate.Info.Name} has {Kit.NameOf(own)} ({now})");
                    SayAsMate(mate, AppetiteLines.Helps(now, PanelSettings.Language), EPhraseTrigger.Roger);
                    mate.Eat(own, () => Had(mate, now, null));
                    return;
                }

                if (appetite.Complains(now, Time.time))
                {
                    _nextComplaint = Time.time + 90f;
                    Plugin.Logger.LogInfo($"{mate.Info.Name} asks the player for something ({now})");
                    SayAsMate(mate, AppetiteLines.Asks(now, PanelSettings.Language), EPhraseTrigger.MumblePhrase);
                    return;
                }
            }
        }
        catch (Exception e)
        {
            // The raid goes on without lunch
            _nextAppetite = Time.time + 60f;
            Plugin.Logger.LogError(e);
        }
    }

    private void Had(Mate mate, Craving craving, string? line)
    {
        _appetites[mate.Info.Id].Satisfy(craving, Time.time);
        if (!_disposed && line != null && mate.IsAwake)
        {
            SayAsMate(mate, line, EPhraseTrigger.Roger);
        }
    }

    /// <summary>Something to eat or drink that the player has left on the ground near them. Never what was lying there, or what others have dropped.</summary>
    private LootItem? Dropped(Craving craving, Mate mate)
    {
        var loot = World.LootItems;
        for (var i = 0; i < loot.Count; i++)
        {
            if (loot.GetByIndex(i) is { } item && item != null && item.LastOwner?.ProfileId == _player.ProfileId && !_handedOver.Contains(item.ItemId)
                && Vector3.Distance(item.transform.position, mate.Bot.Position) < 12f
                && item.Item?.TryCast<FoodDrink>() is { } food && Kit.IsFor(craving, food))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>For the AI.</summary>
    private string NeedOf(Mate mate) => !_appetites.TryGetValue(mate.Info.Id, out var appetite) ? "" : appetite.Now(Time.time) switch
    {
        Craving.Thirst => "You are thirsty and have nothing left to drink. It is a nuisance, not a danger.",
        Craving.Hunger => "You are hungry and have nothing left to eat. It is a nuisance, not a danger.",
        _ => "",
    };
}
