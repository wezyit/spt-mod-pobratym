using EFT;
using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using UnityEngine;
using Random = System.Random;

namespace Pobratym.Client.Raid;

/// <summary>Words said with the hands: whoever sees them answers.</summary>
internal sealed partial class RaidSession
{
    /// <summary>Further away a hand is too small to read.</summary>
    private const float GestureRange = 40f;

    private float _nextGesture;

    private void OnGesture(BotReceiverGestus info)
    {
        try
        {
            if (_disposed || info.Player is not { IsYourPlayer: true })
            {
                return;
            }

            Report(info.Gesture, "event");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    private void Report(EInteraction interaction, string where)
    {
        var gesture = GestureIn(interaction);
        if (_disposed || gesture == Gesture.None)
        {
            return;
        }

        Plugin.Logger.LogInfo($"The game reports the player's gesture {interaction} ({where})");
        // Not inside the game's own code, which is still at it
        MainThread.Run(() => Show(gesture));
    }

    private static Gesture GestureIn(EInteraction interaction) => interaction switch
    {
        EInteraction.FriendlyGesture => Gesture.Greeting,
        EInteraction.GetOffGesture => Gesture.MiddleFinger,
        EInteraction.HoldGesture => Gesture.Stop,
        EInteraction.ComeWithMeGesture => Gesture.Come,
        EInteraction.ThereGesture => Gesture.There,
        EInteraction.OkGesture or EInteraction.AllRightGesture => Gesture.Yes,
        EInteraction.NoGesture => Gesture.No,
        _ => Gesture.None,
    };

    /// <summary>
    /// The player makes a gesture, from any source. Only for the main thread.
    /// It is for whoever sees it and is closest to where the player looks; a talk going on comes first.
    /// </summary>
    public void Show(Gesture gesture)
    {
        if (_disposed || !PanelSettings.Enabled || !Plugin.Settings.Gestures.Value || Time.time < _nextGesture)
        {
            return;
        }

        _nextGesture = Time.time + 1.5f;
        var watchers = new List<(Listener Who, float Angle)>();
        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active || bot.BotsGroup == null || KindOf(bot) == null
                || Vector3.Distance(bot.Position, _player.Position) > GestureRange || !Sees(bot))
            {
                continue;
            }

            var mate = _squad.Find(bot.ProfileId);
            var toPlayer = _player.Position - bot.Position;
            // A teammate keeps an eye on the player; a stranger must be turned this way
            if (mate == null && Vector3.Angle(bot.GetPlayer.LookDirection, toPlayer) > 80f)
            {
                continue;
            }

            watchers.Add((new Listener(bot, mate), Vector3.Angle(_player.LookDirection, -toPlayer)));
        }

        var strangers = watchers.Where(one => one.Who.Mate == null && !_disposed).OrderBy(one => one.Angle).ToArray();
        var talking = strangers.Where(one => GroupOf(one.Who.Bot).Talking).OrderBy(one => GroupOf(one.Who.Bot).Speaker == one.Who.Bot.ProfileId ? 0 : 1).ToArray();
        var mates = watchers.Where(one => one.Who.Mate != null).OrderBy(one => one.Angle).ToArray();
        // An insult or a greeting is for the stranger in front, even with a teammate in the way. An order is for the team, unless it is clear
        var wide = mates.Length == 0 || (Gestures.OrderOf(gesture) == Order.None && !(mates[0].Angle < 10f && strangers.Length > 0 && strangers[0].Angle > 25f));
        var stranger = talking.Length > 0 ? talking[0].Who.Bot
            : strangers.Length > 0 && strangers[0].Angle < (wide ? 50f : 20f) ? strangers[0].Who.Bot
            : null;
        Plugin.Logger.LogInfo($"Gesture {gesture}: {strangers.Length} strangers and {mates.Length} teammates see it, for {stranger?.Profile.Info.Nickname ?? (mates.Length > 0 ? "the teammates" : "nobody")}");
        if (stranger != null)
        {
            if (!_waiting)
            {
                ShowTo(stranger, gesture);
            }
        }
        else if (mates.Length > 0)
        {
            ShowToMates(mates.Select(one => one.Who.Mate!).ToArray(), gesture);
        }
    }

    private void ShowTo(BotOwner scav, Gesture gesture)
    {
        var group = GroupOf(scav);
        Remember(scav, "Them", Gestures.Describe(gesture));
        if (gesture == Gesture.MiddleFinger)
        {
            Provoke(scav, group);
            return;
        }

        if (gesture is Gesture.Greeting or Gesture.HandsUp)
        {
            group.Greeted = true;
        }

        var aimed = _kit.Gun != null && Look(scav, 0f).PlayerAimsAtMe;
        var intent = Gestures.IntentOf(gesture, group.IsHostile, aimed);
        if (intent != Intent.None)
        {
            Answer(scav, intent, null);
            if (group.Truce && gesture is Gesture.Greeting or Gesture.HandsUp)
            {
                Later(1f, () => Reply(scav, EInteraction.FriendlyGesture));
            }
        }
        else if (gesture == Gesture.Greeting)
        {
            // Nothing to agree on: only good manners
            var hello = Pick(ParleyLines.For(Remark.Hello, PanelSettings.Language), scav);
            Remember(scav, "You", hello);
            Say(scav, hello, EPhraseTrigger.Greetings);
            Later(0.6f, () => Reply(scav, EInteraction.FriendlyGesture));
        }
        else if (gesture is Gesture.Yes or Gesture.Come)
        {
            Later(0.6f, () => Reply(scav, gesture == Gesture.Yes ? EInteraction.OkGesture : EInteraction.NoGesture));
        }
    }

    private void Provoke(BotOwner scav, ScavGroup group)
    {
        var situation = Look(scav, 0f);
        var reaction = Gestures.Provoke(situation, Random.Shared.NextSingle());
        group.Tension++;
        Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} sees the middle finger: {reaction}, chance to shoot {Gestures.ToShoot(situation):P0}");
        var line = Pick(ParleyLines.For(reaction switch
        {
            Provoked.Laugh => Remark.FingerLaugh,
            Provoked.Fear => Remark.FingerFear,
            _ => Remark.FingerAnger,
        }, PanelSettings.Language), scav);
        Remember(scav, "You", line);
        Say(scav, line, reaction is Provoked.Laugh or Provoked.Fear ? EPhraseTrigger.MumblePhrase : EPhraseTrigger.OnFight);
        if (reaction == Provoked.Shoot && group.HoldsFire)
        {
            // The words come a moment before the bullets
            Later(1.5f, () =>
            {
                if (group.HoldsFire)
                {
                    Hud.Sign.StopAsking();
                    Betrayed(group, "the middle finger", false);
                }
            });
        }
        else if (reaction != Provoked.Fear && Random.Shared.NextSingle() < 0.5f)
        {
            Later(0.8f, () => Reply(scav, EInteraction.GetOffGesture));
        }
    }

    private void ShowToMates(IReadOnlyList<Mate> mates, Gesture gesture)
    {
        var order = Gestures.OrderOf(gesture);
        if (order != Order.None)
        {
            Command(mates, [], order, null);
            return;
        }

        var first = mates[0];
        switch (gesture)
        {
            case Gesture.Greeting:
                SayAsMate(first, Pick(ParleyLines.For(Remark.Hello, PanelSettings.Language), first.Bot), EPhraseTrigger.Greetings);
                Later(0.6f, () => Reply(first.Bot, EInteraction.FriendlyGesture));
                break;
            case Gesture.MiddleFinger:
                SayAsMate(first, Pick(ParleyLines.For(Remark.FingerLaugh, PanelSettings.Language), first.Bot), EPhraseTrigger.MumblePhrase);
                Later(0.6f, () => Reply(first.Bot, EInteraction.GetOffGesture));
                break;
            case Gesture.Yes:
                Later(0.6f, () => Reply(first.Bot, EInteraction.OkGesture));
                break;
        }
    }

    /// <summary>A gesture back, when their hands are free.</summary>
    private void Reply(BotOwner bot, EInteraction gesture)
    {
        try
        {
            if (bot != null && !bot.IsDead && !_captives.ContainsKey(bot.ProfileId))
            {
                bot.GetPlayer.ShowGesture(gesture);
            }
        }
        catch (Exception e)
        {
            // The words are enough
            Plugin.Logger.LogWarning($"{bot.Profile.Info.Nickname} can't make the gesture {gesture}: {e.Message}");
        }
    }
}
