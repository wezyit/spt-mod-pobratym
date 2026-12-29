using EFT;
using Pobratym.Client.Lips;
using Pobratym.Client.Talks;
using Pobratym.Client.Voice;
using UnityEngine;
using Random = System.Random;
using ToldAction = Il2CppSystem.Action<EPhraseTrigger, TaggedClip, TagBank, EFT.BaseSpeaker>;

namespace Pobratym.Client.Raid;

/// <summary>
/// Follows what the game's characters say by themselves: when our version is ready, silences theirs and plays ours.
/// Otherwise theirs stays, so nobody goes mute.
/// </summary>
internal sealed class GameVoices(
    GameWorld world,
    Player listener,
    PhraseBank bank,
    Func<Player, VoiceOf?> voiceOf,
    Func<Player, bool> isAnswering,
    Func<Player, string?> mateName,
    Func<Player, string, bool> mayShout,
    Func<Player, bool> hasTalked,
    Action<Player, PcmSound, MouthTrack, float, Loudness?> play) : IDisposable
{
    private const float Earshot = 120f;
    private readonly Dictionary<string, (Player Player, BaseSpeaker Speaker, ToldAction Told)> _followed = [];
    private readonly Dictionary<string, Muted> _muted = [];
    private bool _disposed;
    private float _nextLook;

    public void Tick()
    {
        foreach (var (id, muted) in _muted.ToArray())
        {
            if (!muted.Hold())
            {
                _muted.Remove(id);
            }
        }

        if (Time.time < _nextLook)
        {
            return;
        }

        _nextLook = Time.time + 1f;
        foreach (var (id, followed) in _followed.ToArray())
        {
            if (followed.Player == null || followed.Player.HealthController is not { IsAlive: true })
            {
                _followed.Remove(id);
            }
        }

        var players = world.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var player = players[i];
            if (player == null || player.Speaker == null || _followed.ContainsKey(player.ProfileId) || !HasWords(player))
            {
                continue;
            }

            ToldAction told = new Action<EPhraseTrigger, TaggedClip, TagBank, BaseSpeaker>((trigger, clip, _, _) => Told(player, trigger, clip));
            player.Speaker.add_OnPhraseTold(told);
            _followed[player.ProfileId] = (player, player.Speaker, told);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var muted in _muted.Values)
        {
            muted.Release();
        }

        _muted.Clear();
        foreach (var (_, speaker, told) in _followed.Values)
        {
            speaker.remove_OnPhraseTold(told);
        }

        _followed.Clear();
    }

    /// <summary>Cuts short what the game's voice is saying: they have something else to say to the player.</summary>
    public void Hush(Player player)
    {
        if (player != null && player.Speaker is { Speaking: true } && !_muted.ContainsKey(player.ProfileId))
        {
            _muted[player.ProfileId] = new Muted(player);
        }
    }

    /// <summary>The infected growl: words would be wrong.</summary>
    private static bool HasWords(Player player) =>
        player.IsYourPlayer || player.AIData?.BotOwner is not { } bot || Characters.KindOf(bot.Profile.Info.Settings.Role.ToString()) != null;

    /// <summary>The game has just started to play a phrase, inside its own code.</summary>
    private void Told(Player player, EPhraseTrigger trigger, TaggedClip? clip)
    {
        try
        {
            if (_disposed || player == null)
            {
                return;
            }

            // A scream must be heard even right after a silenced phrase
            var id = player.ProfileId;
            if (_muted.Remove(id, out var before))
            {
                before.Release();
            }

            if (!mayShout(player, trigger.ToString()))
            {
                // Not even in the game's own voice
                _muted[id] = new Muted(player);
                return;
            }

            if (!PanelSettings.MuteGameVoices || !Plugin.Settings.Voices.Value || voiceOf(player) is not { } voice)
            {
                return;
            }

            var lines = Phrases.For(trigger.ToString(), voice.Language, voice.Character);
            if (lines.Length == 0 || Vector3.Distance(player.Position, listener.Position) > Earshot)
            {
                return;
            }

            if (isAnswering(player))
            {
                // They are talking with the player: one line at a time, and that one comes first
                _muted[id] = new Muted(player);
                return;
            }

            var phrases = lines.Select(line => PanelSettings.Voices.Phrase(voice, line, Phrases.StyleOf(trigger.ToString()))).ToArray();
            var ready = phrases.Where(bank.Has).ToArray();
            // When each one costs money: a few for what is heard in every fight, or everybody shouts the same words,
            // and otherwise one, only from those the player knows by our voice
            var enough = !PanelSettings.Voices.AreOnline ? phrases.Length
                : Phrases.IsFight(trigger.ToString()) ? Math.Min(mateName(player) != null ? 3 : PanelSettings.Thrift switch { Thrift.Never => 3, Thrift.WhenTheyFit => 2, _ => 1 }, phrases.Length)
                : hasTalked(player) || mateName(player) != null ? 1 : 0;
            if (ready.Length < enough)
            {
                var missing = phrases.Where(phrase => !bank.Has(phrase)).ToArray();
                bank.Want(missing[Random.Shared.Next(missing.Length)]);
            }

            if (ready.Length == 0)
            {
                // The player knows this one's voice by now: another would be another person
                if (hasTalked(player))
                {
                    _muted[id] = new Muted(player);
                }

                return;
            }

            _muted[id] = new Muted(player);
            bank.Tally.ShoutReused();
            ScavMouth.Prepare(player);
            var chosen = ready[Random.Shared.Next(ready.Length)];
            // As loud as the phrase it replaces
            Play(player, bank.PathOf(chosen), chosen.Engine, voice.Pitch, clip is { Volume: > 0f, Falloff: > 0 } ? new Loudness(clip.Volume, clip.Falloff) : null);
            Translate(player, trigger, voice, Array.IndexOf(phrases, chosen));
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    /// <summary>What they said, for a player who doesn't speak their language: only from those near enough to make out the words.</summary>
    private void Translate(Player player, EPhraseTrigger trigger, VoiceOf voice, int line)
    {
        if (player.IsYourPlayer || voice.Language == PanelSettings.Language || Vector3.Distance(player.Position, listener.Position) > 40f)
        {
            return;
        }

        var lines = Phrases.For(trigger.ToString(), PanelSettings.Language, voice.Character);
        // Our words exist in few languages: English is better than nothing
        lines = lines.Length > 0 ? lines : Phrases.For(trigger.ToString(), "en", voice.Character);
        if (line < lines.Length)
        {
            var (name, text) = (mateName(player), lines[line]);
            MainThread.Run(() => Subtitles.Overheard(name, text));
        }
    }

    private async void Play(Player player, string path, string engine, float pitch, Loudness? loudness)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            if (PcmSound.Decode(bytes) is not { } sound)
            {
                Plugin.Logger.LogWarning($"Not a sound, I delete it: {path}");
                File.Delete(path);
                return;
            }

            var track = new MouthTrack(sound.Samples, sound.SampleRate);
            MainThread.Run(() =>
            {
                if (!_disposed && player != null && player.HealthController is { IsAlive: true } && !isAnswering(player))
                {
                    play(player, sound with { Engine = engine }, track, pitch, loudness);
                }
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    /// <summary>Keeps one phrase of the game silent until it ends. The game lends the same sources to everybody, so each one is given back as it was.</summary>
    private sealed class Muted
    {
        private readonly Player _player;
        private readonly float _start = Time.time;
        private BetterSource? _source;

        public Muted(Player player)
        {
            _player = player;
            Hold();
        }

        /// <summary>False when the phrase is over.</summary>
        public bool Hold()
        {
            // At the very start the game may not have marked them as speaking yet
            if (_player == null || _player.Speaker == null || (!_player.Speaker.Speaking && Time.time - _start > 0.3f) || Time.time - _start > 15f)
            {
                Release();
                return false;
            }

            var source = _player.SpeechSource;
            if (_source != null && (source == null || source.Pointer != _source.Pointer))
            {
                Release();
            }

            if (source != null)
            {
                _source = source;
                source.Mute(true);
                ScavVoice.Learn(_player, source);
            }

            return true;
        }

        public void Release()
        {
            if (_source != null)
            {
                _source.Mute(false);
            }

            _source = null;
        }
    }
}
