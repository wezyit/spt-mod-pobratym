using EFT;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using UnityEngine;
using Random = System.Random;

namespace Pobratym.Client.Raid;

/// <summary>Teammates whom the player has shot: they complain at once, remember it, and tease the player about it in later raids.</summary>
internal sealed partial class RaidSession
{
    private readonly string _raidId = Guid.NewGuid().ToString("N");
    // Of this raid, by the teammate's id
    private readonly Dictionary<string, (string Name, Grudge Grudge)> _shot = [];
    private readonly HashSet<string> _untold = [];
    private float _tellAt;
    private float _nextOuch;
    private float _teaseAt;
    private bool _teased;

    /// <summary>A bullet of the player's has reached a teammate.</summary>
    private void ShotByPlayer(Mate mate, string part)
    {
        Resent(mate.Info, part, 1, false);
        if (Time.time < _nextOuch || !PanelSettings.Enabled || mate.IsQuiet)
        {
            return;
        }

        _nextOuch = Time.time + 8f;
        SayAsMate(mate, GrudgeLines.Hit(PanelSettings.Language), EPhraseTrigger.FriendlyFire);
    }

    /// <summary>From the game's event for each kill.</summary>
    private void KilledByPlayer(MateInfo info)
    {
        Resent(info, "", 0, true);
        if (PanelSettings.Enabled && _squad.Listening.FirstOrDefault(mate => mate.Info.Id != info.Id && !mate.IsQuiet) is { } witness)
        {
            _nextOuch = Time.time + 8f;
            SayAsMate(witness, GrudgeLines.Killed(info.Name, PanelSettings.Language), EPhraseTrigger.FriendlyFire);
        }
    }

    private void Resent(MateInfo info, string part, int hits, bool killed)
    {
        var before = _shot.TryGetValue(info.Id, out var known) ? known.Grudge : new Grudge(_raidId, -1, "", 0, false, "");
        var now = before with { Hits = Math.Max(1, before.Hits + hits), Killed = before.Killed || killed, Part = part.Length > 0 ? part : before.Part };
        _shot[info.Id] = (info.Name, now);
        if (_untold.Add(info.Id))
        {
            // A burst is told once, when it is over
            _tellAt = Time.time + 3f;
        }

        Plugin.Logger.LogInfo($"The player has {(killed ? "killed" : "shot")} {info.Name}, {now.Hits} hits in this raid. They will remember it");
    }

    private void FollowGrudges()
    {
        if (_untold.Count > 0 && Time.time >= _tellAt)
        {
            TellGrudges();
        }

        if (_teased || !PanelSettings.Enabled || !_squad.AnyoneListening)
        {
            return;
        }

        if (_teaseAt == 0f)
        {
            // Once they are on their way
            _teaseAt = Time.time + UnityEngine.Random.Range(40f, 120f);
        }

        if (Time.time < _teaseAt || IsBusy || _groups.Values.Any(group => group.Talking) || _squad.Listening.Any(mate => mate.Fighting || mate.Attacked))
        {
            return;
        }

        _teased = true;
        // Only of the raids before this one: what has just happened is no joke yet
        if (GrudgeBook.Pick(_squad.Victims, Random.Shared.NextDouble()) is not { } joke)
        {
            return;
        }

        var free = _squad.Listening.Where(mate => !mate.IsQuiet).ToArray();
        // Mostly the one who took the bullet, sometimes a friend who enjoys it
        var speaker = free.FirstOrDefault(mate => mate.Info.Id == joke.Victim.Id);
        if (speaker == null || (free.Length > 1 && Random.Shared.Next(4) == 0))
        {
            speaker = free.FirstOrDefault(mate => mate.Info.Id != joke.Victim.Id);
        }

        if (speaker != null)
        {
            Tease(speaker, joke.Victim, joke.Grudge);
        }
    }

    private async void Tease(Mate mate, Victim victim, Grudge grudge)
    {
        try
        {
            var mine = mate.Info.Id == victim.Id;
            var line = GrudgeLines.Tease(victim.Name, mine, grudge.Killed, PanelSettings.Language);
            var ready = line;
            Plugin.Logger.LogInfo($"{mate.Info.Name} teases the player: {GrudgeBook.Fact(mine ? "you" : victim.Name, grudge)}");
            if (Plugin.Settings.UseAi.Value && !MustSave)
            {
                var prompt = MatePrompt.Tease(Brief(mate, _squad.Listening), GrudgeBook.Fact(mine ? "you" : victim.Name, grudge), PanelSettings.Voices.Expressive);
                var answer = await _server.TalkAsync(prompt, "...", TalkTimeout).ConfigureAwait(false);
                line = answer is { Ok: true, Text: not null } && MateReply.Parse(answer.Text) is { Say.Length: > 0 } reply ? reply.Say : line;
            }

            MainThread.Run(() =>
            {
                // A fight may have started in the meantime
                if (_disposed || line == null || IsBusy || !mate.IsAwake || mate.IsQuiet || mate.Fighting)
                {
                    return;
                }

                SayAsMate(mate, line, EPhraseTrigger.MumblePhrase, once: line != ready);
                _ = _server.TeasedAsync(victim.Id, grudge.Raid);
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    /// <summary>Also at the end of the raid, for what is still untold.</summary>
    private void TellGrudges()
    {
        var map = "";
        try
        {
            map = $"{World.LocationId} Name".Localized() is { } name && !name.EndsWith(" Name", StringComparison.Ordinal) ? name : "";
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }

        foreach (var id in _untold)
        {
            var grudge = _shot[id].Grudge;
            _ = _server.RememberAsync(id, grudge with { Map = map });
        }

        _untold.Clear();
    }

    /// <summary>What they have against the player, from this raid and the ones before, for the AI.</summary>
    private string[] GrudgesFor(Mate mate) =>
        [.. GrudgeBook.Facts(_shot.Select(one => new Victim(one.Key, one.Value.Name, [one.Value.Grudge])), mate.Info.Name), .. GrudgeBook.Facts(_squad.Victims, mate.Info.Name)];
}
