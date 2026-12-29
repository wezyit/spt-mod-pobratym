using EFT;
using Pobratym.Client.Lips;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Pobratym.Client.Voice;
using UnityEngine;
using Random = System.Random;
using Microphone = Pobratym.Client.Voice.Microphone;

namespace Pobratym.Client.Raid;

/// <summary>One raid: listens to the player, lets the nearest scav answer and makes the outcome happen.</summary>
internal sealed class RaidSession : IDisposable
{
    // The server refuses recordings over about 15 seconds, and closing the microphone adds a little
    private const int MaxSeconds = 14;
    private const float ListenPause = 45f;
    private const float AnswerPause = 3f;
    private static readonly TimeSpan TranscribeTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan TalkTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan SpeakTimeout = TimeSpan.FromSeconds(8);

    private readonly Player _player;
    private readonly Dictionary<int, ScavGroup> _groups = [];
    private readonly Dictionary<string, Captive> _captives = [];
    private readonly ServerLink _server = new();
    private readonly Microphone _microphone;
    private readonly SpeechCutter _cutter = new(() => Plugin.Settings.OpenMicThreshold.Value, MaxSeconds * 10);
    private readonly List<short[]> _held = [];
    private readonly Dictionary<string, ScavVoice> _voices = [];
    private readonly Dictionary<string, int> _sentences = [];
    private readonly GlobalEventDispatcher.PhraseDelegate _onPhrase;
    private readonly GlobalEventDispatcher.KillDelegate _onKill;
    private readonly MateSquad _squad;
    private GlobalEventDispatcher? _events;
    private bool _holding;
    private bool _toldNoVoice;
    private bool _waiting;
    private bool _disposed;
    private float _keyDownAt;
    private float _nextSlowTick;
    private float _nextProblem;

    public GameWorld World { get; }

    public RaidSession(GameWorld world, Player player)
    {
        World = world;
        _player = player;
        _microphone = new Microphone(
            chunk => MainThread.Run(() => Heard(chunk)),
            error => MainThread.Run(() => Problem(error)));

        _onPhrase = new Action<GlobalEventDispatcher.PhraseDelegateInfo>(OnPhrase);
        _onKill = new Action<IPlayer, IPlayer>(OnKill);
        _squad = new MateSquad(world, player, _server, (mate, _) => Bark(mate.Bot, EPhraseTrigger.OnPosition));
        Plugin.Logger.LogInfo("Raid started");
    }

    public void Tick()
    {
        ReadKey();
        FollowVoices();
        _squad.Tick(_groups.Values);
        foreach (var (id, captive) in _captives.ToArray())
        {
            if (captive.IsGone)
            {
                _captives.Remove(id);
            }
            else
            {
                try
                {
                    captive.Tick();
                }
                catch (Exception e)
                {
                    // Let this one go rather than fail again at every frame
                    Plugin.Logger.LogError($"{id} can't stay a captive: {e}");
                    _captives.Remove(id);
                }
            }
        }

        if (Time.time < _nextSlowTick)
        {
            return;
        }

        _nextSlowTick = Time.time + 0.15f;
        FollowEvents();
        foreach (var group in _groups.Values)
        {
            if (group.Tick())
            {
                Betrayed(group, "the player hit one of them");
            }
        }

        FollowOpenMic();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _microphone.Stop();
        _squad.Stop();
        foreach (var voice in _voices.Values)
        {
            voice.Dispose();
        }

        _voices.Clear();
        if (_events != null)
        {
            _events.remove_OnPhraseSay(_onPhrase);
            _events.remove_OnKill(_onKill);
        }
    }

    /// <summary>The game may create its event dispatcher after the player appears.</summary>
    private void FollowEvents()
    {
        if (_events != null || !Comfort.Common.Singleton<GlobalEventDispatcher>.Instantiated)
        {
            return;
        }

        _events = Comfort.Common.Singleton<GlobalEventDispatcher>.Instance;
        _events.add_OnPhraseSay(_onPhrase);
        _events.add_OnKill(_onKill);
        Plugin.Logger.LogInfo("Listening to in-game phrases and kills");
    }

    // ---- Hearing the player ----

    private void ReadKey()
    {
        if (Plugin.Settings.OpenMic.Value)
        {
            return;
        }

        var down = Input.GetKey(Plugin.Settings.TalkKey.Value);
        if (down && !_holding && !_waiting && !_microphone.IsRunning)
        {
            var scav = NearestListener();
            if (scav == null && !_squad.AnyoneListening)
            {
                return;
            }

            _holding = true;
            _keyDownAt = Time.unscaledTime;
            _held.Clear();
            _microphone.Start();
            if (scav != null)
            {
                MaybeListen(scav, MaxSeconds);
            }
        }
        else if (_holding && (!down || Time.unscaledTime - _keyDownAt > MaxSeconds))
        {
            // The sentence goes out when the microphone has delivered its last piece: see Heard
            _holding = false;
            _microphone.Stop();
        }
    }

    private void FollowOpenMic()
    {
        var wanted = Plugin.Settings.OpenMic.Value && (NearestListener() != null || _squad.AnyoneListening);
        if (wanted && !_microphone.IsRunning)
        {
            _cutter.Reset();
            _microphone.Start();
        }
        else if (!wanted && Plugin.Settings.OpenMic.Value && _microphone.IsRunning)
        {
            _microphone.Stop();
        }
    }

    /// <summary>An empty chunk means that the microphone has closed.</summary>
    private void Heard(short[] chunk)
    {
        if (_disposed)
        {
            return;
        }

        if (Plugin.Settings.OpenMic.Value)
        {
            var sentence = chunk.Length == 0 || _waiting ? null : _cutter.Add(chunk);
            if (sentence != null)
            {
                Send(sentence);
            }
        }
        else if (chunk.Length > 0)
        {
            _held.Add(chunk);
        }
        else
        {
            var sentence = _held.SelectMany(c => c).ToArray();
            _held.Clear();
            // Less than half a second is a key touched by mistake
            if (sentence.Length >= Wav.SampleRate / 2)
            {
                Send(sentence);
            }
            else
            {
                StopListening();
            }
        }
    }

    private async void Send(short[] samples)
    {
        try
        {
            var scav = NearestListener();
            var mates = _squad.Listening;
            if ((scav == null && mates.Count == 0) || _waiting)
            {
                StopListening();
                return;
            }

            _waiting = true;
            // Everything the answer needs from the game is read now: after the first await this is another thread
            var name = "";
            Situation situation = default;
            if (scav != null)
            {
                ScavMouth.Prepare(scav.GetPlayer);
                MaybeListen(scav, (float)(TranscribeTimeout + TalkTimeout).TotalSeconds);
                name = scav.Profile.Info.Nickname;
                situation = Look(scav, 0f);
            }

            var briefings = mates.Select(mate => Brief(mate, mates)).ToArray();
            var toMates = scav == null || LooksAtMate(mates);
            var atScav = scav != null && IsLookedAt(scav);
            var language = Plugin.Settings.Language.Value.Trim();
            var useAi = Plugin.Settings.UseAi.Value;

            var heard = await _server.TranscribeAsync(Wav.Encode(samples), language, TranscribeTimeout).ConfigureAwait(false);
            var text = heard.Text?.Trim() ?? "";
            if (!heard.Ok || text.Length == 0)
            {
                MainThread.Run(() => Finish(() =>
                {
                    if (!heard.Ok)
                    {
                        Problem(heard.Error ?? "Non ho potuto trascrivere la voce.");
                    }

                    StopListening();
                }));
                return;
            }

            MainThread.Run(() =>
            {
                if (!_disposed)
                {
                    Subtitles.Player(text);
                }
            });

            var order = OrderReader.Read(text, briefings.Select(b => b.Name));
            // With a scav around, the words are for the teammates when they say so, or when no scav could make sense of them
            if (briefings.Length > 0
                && (toMates || order.Name != null || (order.Order != Order.None && !atScav && IntentReader.Read(text) == Intent.None)))
            {
                await AnswerAsMate(mates, briefings, order, text, useAi).ConfigureAwait(false);
                return;
            }

            AiReply? reply = null;
            if (useAi)
            {
                var answer = await _server.TalkAsync(ScavPrompt.Build(name, situation), text, TalkTimeout).ConfigureAwait(false);
                reply = answer is { Ok: true, Text: not null } ? AiReply.Parse(answer.Text) : null;
                if (reply == null)
                {
                    Plugin.Logger.LogWarning($"No usable AI answer, reading the sentence without it: {answer.Error ?? answer.Text}");
                }
            }

            var intent = reply?.Intent ?? IntentReader.Read(text);
            MainThread.Run(() => Finish(() => Answer(scav!, intent, reply)));
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
            MainThread.Run(() => Finish(StopListening));
        }
    }

    private void Finish(Action action)
    {
        _waiting = false;
        if (!_disposed)
        {
            action();
        }
    }

    private void OnPhrase(GlobalEventDispatcher.PhraseDelegateInfo info)
    {
        try
        {
            if (_disposed || !Plugin.Settings.GamePhrases.Value || info.PlayerRequester is not { IsYourPlayer: true })
            {
                return;
            }

            if (OrderIn(info.phrase) is var order && order != Order.None && _squad.AnyoneListening)
            {
                // The same phrases can be for a scav, but only for one the player is looking at
                MainThread.Run(() =>
                {
                    if (_disposed)
                    {
                        return;
                    }

                    if (NearestListener() is { } scav && IsLookedAt(scav) && IntentIn(info.phrase) is var asked && asked != Intent.None)
                    {
                        if (!_waiting)
                        {
                            Answer(scav, asked, null);
                        }
                    }
                    else
                    {
                        Command(_squad.Listening, null, order, null);
                    }
                });
                return;
            }

            var intent = IntentIn(info.phrase);
            if (intent != Intent.None)
            {
                // Not inside the game's own event: it is still telling the other listeners
                MainThread.Run(() =>
                {
                    if (!_disposed && !_waiting && NearestListener() is { } scav)
                    {
                        Answer(scav, intent, null);
                    }
                });
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    private static Intent IntentIn(EPhraseTrigger phrase) =>
        phrase switch
        {
            EPhraseTrigger.HoldFire or EPhraseTrigger.Cooperation or EPhraseTrigger.Greetings => Intent.Peace,
            EPhraseTrigger.Stop or EPhraseTrigger.HoldPosition => Intent.Surrender,
            EPhraseTrigger.GetBack or EPhraseTrigger.OnYourOwn or EPhraseTrigger.Gogogo => Intent.Leave,
            EPhraseTrigger.Toxic or EPhraseTrigger.Provocation => Intent.Insult,
            _ => Intent.None,
        };

    private static Order OrderIn(EPhraseTrigger phrase) =>
        phrase switch
        {
            EPhraseTrigger.FollowMe or EPhraseTrigger.Regroup or EPhraseTrigger.CoverMe or EPhraseTrigger.GetBack or EPhraseTrigger.NeedHelp => Order.Follow,
            EPhraseTrigger.HoldPosition or EPhraseTrigger.Stop => Order.Hold,
            EPhraseTrigger.GoForward or EPhraseTrigger.Gogogo => Order.Go,
            _ => Order.None,
        };

    // ---- Teammates ----

    private MateSituation Brief(Mate mate, IReadOnlyList<Mate> all) => new(
        mate.Info.Name, mate.Info.Style, mate.Info.Temper, mate.Info.Language, mate.Info.Talkativeness, mate.FromPlayer,
        mate.Bot.GetPlayer.HealthController.GetBodyPartHealth(EBodyPart.Common, true).Normalized, mate.Fighting,
        all.Where(other => other != mate).Select(other => other.Info.Name).ToArray(), mate.Info.Origin);

    /// <summary>A plain order is carried out at once; anything else goes to the AI, which may find an order in it. Not on the main thread.</summary>
    private async Task AnswerAsMate(IReadOnlyList<Mate> mates, MateSituation[] briefings, HeardOrder heard, string text, bool useAi)
    {
        MateReply? reply = null;
        if (heard.Order == Order.None && useAi)
        {
            // Whoever was called answers, otherwise the closest
            var who = heard.Name == null ? 0 : Array.FindIndex(briefings, b => b.Name == heard.Name);
            var answer = await _server.TalkAsync(MatePrompt.Build(briefings[who]), text, TalkTimeout).ConfigureAwait(false);
            reply = answer is { Ok: true, Text: not null } ? MateReply.Parse(answer.Text) : null;
            if (reply == null)
            {
                Plugin.Logger.LogWarning($"No usable AI answer from a teammate: {answer.Error ?? answer.Text}");
            }
        }

        MainThread.Run(() => Finish(() =>
        {
            StopListening();
            Command(mates, heard.Name, reply?.Order ?? heard.Order, reply?.Say);
        }));
    }

    private void Command(IReadOnlyList<Mate> mates, string? name, Order order, string? say)
    {
        // Some may have died since the player spoke
        var called = mates.Where(mate => mate.IsAwake && (name == null || mate.Info.Name == name)).ToArray();
        if (called.Length == 0)
        {
            return;
        }

        if (order != Order.None)
        {
            Plugin.Logger.LogInfo($"{order} for {string.Join(", ", called.Select(mate => mate.Info.Name))}");
            _squad.Obey(order, called);
        }

        var speaker = called[0];
        SayAsMate(speaker, string.IsNullOrEmpty(say) ? MateLines.For(order, speaker.Info.Language) : say, order switch
        {
            Order.Go => EPhraseTrigger.Going,
            Order.None => EPhraseTrigger.DontKnow,
            _ => EPhraseTrigger.Roger,
        });
    }

    private void SayAsMate(Mate mate, string? text, EPhraseTrigger bark)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Subtitles.Mate(mate.Info.Name, text);
        }

        SayAloud(mate.Bot, text, mate.Info.Language, Voices.For(mate.Info.Language, 0) == null ? null : mate.Info.Voice, 1f, bark);
    }

    private bool LooksAtMate(IReadOnlyList<Mate> mates) => mates.Any(mate => mate.FromPlayer < 25f && IsLookedAt(mate.Bot));

    private bool IsLookedAt(BotOwner bot) => Vector3.Angle(_player.LookDirection, bot.Position - _player.Position) < 15f;

    // ---- Deciding ----

    private void Answer(BotOwner scav, Intent intent, AiReply? reply)
    {
        if (scav == null || scav.IsDead)
        {
            StopListening();
            return;
        }

        var group = GroupOf(scav);
        var name = scav.Profile.Info.Nickname;
        if (intent == Intent.None)
        {
            Say(scav, reply is { Yes.Length: > 0 } ? reply.Yes : null, EPhraseTrigger.MumblePhrase);
            group.StopListening();
            return;
        }

        if (Time.time < group.NextAnswer)
        {
            group.StopListening();
            return;
        }

        group.NextAnswer = Time.time + AnswerPause;
        var chance = Odds.Of(intent, Look(scav, reply?.Persuasion ?? 0f));
        // Whoever already agreed to a truce doesn't change their mind when asked again
        var agreed = (intent == Intent.Peace && group.Truce) || Random.Shared.NextSingle() < chance;
        Plugin.Logger.LogInfo($"{name}: {intent}, chance {chance:P0}, {(agreed ? "agreed" : "refused")}");

        var line = agreed ? reply?.Yes : reply?.No;
        Say(scav, string.IsNullOrEmpty(line) ? Lines.For(intent, agreed) : line, PhraseFor(intent, agreed));
        if (!agreed)
        {
            group.Refusals++;
            group.StopListening();
            if (intent == Intent.Insult && group.Truce && !_captives.ContainsKey(scav.ProfileId) && Random.Shared.NextSingle() < 0.3f)
            {
                Betrayed(group, "insulted");
            }

            return;
        }

        group.MakeTruce();
        switch (intent)
        {
            case Intent.Surrender:
                Capture(scav);
                break;
            case Intent.GiveLoot:
                Capture(scav).GiveLoot();
                break;
            case Intent.Leave when _captives.Remove(scav.ProfileId, out var captive):
                captive.Release();
                break;
        }
    }

    private Captive Capture(BotOwner scav)
    {
        if (!_captives.TryGetValue(scav.ProfileId, out var captive))
        {
            captive = new Captive(scav, _player);
            _captives[scav.ProfileId] = captive;
            captive.Begin();
        }

        return captive;
    }

    private Situation Look(BotOwner scav, float persuasion)
    {
        var group = GroupOf(scav);
        var toScav = scav.Position - _player.Position;
        return new Situation
        {
            PlayerIsScav = _player.Side == EPlayerSide.Savage,
            PlayerHurtUs = group.WasHurtByPlayer,
            FriendsKilled = group.FriendsKilled,
            FriendsAlive = Math.Max(0, group.Members.Count(bot => !_captives.ContainsKey(bot.ProfileId)) - 1),
            Health = scav.GetPlayer.HealthController.GetBodyPartHealth(EBodyPart.Common, true).Normalized,
            Distance = toScav.magnitude,
            PlayerAimsAtMe = Vector3.Angle(_player.LookDirection, toScav) < 8f,
            Refusals = group.Refusals,
            Disarmed = _captives.ContainsKey(scav.ProfileId),
            Courage = CourageOf(scav.ProfileId),
            Persuasion = persuasion,
            Leniency = Plugin.Settings.Leniency.Value,
        };
    }

    /// <summary>The same scav is always as brave and has the same voice: string.GetHashCode would change at every start.</summary>
    private static int NumberOf(string profileId) => profileId.Aggregate(17, (hash, c) => unchecked(hash * 31 + c) & 0xFFFF);

    private static float CourageOf(string profileId) => NumberOf(profileId) % 201 / 100f - 1f;

    private void MaybeListen(BotOwner scav, float seconds)
    {
        var group = GroupOf(scav);
        if (group.Truce)
        {
            return;
        }

        if (group.ListenUntil > 0f)
        {
            group.Listen(seconds);
            return;
        }

        if (Time.time < group.NextListen)
        {
            return;
        }

        // Without this pause the key would be a button to stop every fight
        group.NextListen = Time.time + ListenPause;
        if (Random.Shared.NextSingle() < Odds.Of(Intent.Peace, Look(scav, 0f)) + 0.2f)
        {
            Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} holds fire to listen");
            group.Listen(seconds);
        }
    }

    private void StopListening()
    {
        foreach (var group in _groups.Values)
        {
            group.StopListening();
        }
    }

    // ---- Scavs ----

    private BotOwner? NearestListener()
    {
        BotOwner? best = null;
        var bestScore = float.MaxValue;
        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active || bot.BotsGroup == null || !IsScav(bot))
            {
                continue;
            }

            var toScav = bot.Position - _player.Position;
            if (toScav.magnitude > Plugin.Settings.HearingRange.Value)
            {
                continue;
            }

            // Whoever the player is looking at counts as closer than someone behind them
            var score = toScav.magnitude * (1f + Vector3.Angle(_player.LookDirection, toScav) / 60f);
            if (score < bestScore)
            {
                (best, bestScore) = (bot, score);
            }
        }

        return best;
    }

    private static bool IsScav(BotOwner bot) =>
        bot.Profile.Info.Settings.Role is WildSpawnType.assault or WildSpawnType.assaultGroup or WildSpawnType.marksman;

    private ScavGroup GroupOf(BotOwner scav)
    {
        var group = scav.BotsGroup;
        if (!_groups.TryGetValue(group.Id, out var known))
        {
            known = new ScavGroup(group, _player);
            _groups[group.Id] = known;
        }

        return known;
    }

    private void OnKill(IPlayer killer, IPlayer target)
    {
        try
        {
            // Read now: the game takes the dead out of their group right after this event
            var victim = killer is { IsYourPlayer: true } ? target?.AIData?.BotOwner : null;
            if (_disposed || victim == null || victim.BotsGroup == null || !IsScav(victim))
            {
                return;
            }

            var group = GroupOf(victim);
            MainThread.Run(() =>
            {
                if (!_disposed)
                {
                    group.FriendsKilled++;
                    if (group.HoldsFire)
                    {
                        Betrayed(group, "the player killed one of them");
                    }
                }
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    private void Betrayed(ScavGroup group, string why)
    {
        group.Betray(why);
        foreach (var bot in group.Members)
        {
            if (_captives.Remove(bot.ProfileId, out var captive))
            {
                captive.Release();
            }
        }
    }

    // ---- Speaking ----

    private void Say(BotOwner scav, string? text, EPhraseTrigger bark)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Subtitles.Scav(scav.Profile.Info.Nickname, text);
        }

        var language = Plugin.Settings.Language.Value.Trim();
        var person = NumberOf(scav.ProfileId);
        SayAloud(scav, text, language, Voices.For(language, person), Voices.PitchFor(person), bark);
    }

    /// <summary>With the given voice, or with one of the game's phrases when there is no text or no voice.</summary>
    private void SayAloud(BotOwner bot, string? text, string language, string? voice, float pitch, EPhraseTrigger bark)
    {
        if (string.IsNullOrEmpty(text) || voice == null || !Plugin.Settings.Voices.Value)
        {
            Bark(bot, bark);
            return;
        }

        // The mouth takes a moment to get ready: the wait for the voice covers it
        ScavMouth.Prepare(bot.GetPlayer);
        var sentence = _sentences[bot.ProfileId] = _sentences.GetValueOrDefault(bot.ProfileId) + 1;
        Speak(bot, bot.ProfileId, sentence, text, language, voice, pitch, bark);
    }

    private async void Speak(BotOwner scav, string id, int sentence, string text, string language, string voice, float pitch, EPhraseTrigger bark)
    {
        try
        {
            var (sound, error) = await _server.SpeakAsync(text, language, voice, SpeakTimeout).ConfigureAwait(false);
            var track = sound == null ? null : new MouthTrack(sound.Samples, sound.SampleRate);
            MainThread.Run(() =>
            {
                // Too late if they have died or already said something else
                if (_disposed || scav == null || scav.IsDead || _sentences[id] != sentence)
                {
                    return;
                }

                if (_voices.Remove(id, out var before))
                {
                    before.Dispose();
                }

                if (sound == null || track == null)
                {
                    Plugin.Logger.LogWarning(error);
                    // Once is enough: they can play without voices
                    if (!_toldNoVoice)
                    {
                        _toldNoVoice = true;
                        Subtitles.Problem(error ?? "");
                    }

                    Bark(scav, bark);
                    return;
                }

                _voices[id] = new ScavVoice(scav, sound, track, pitch);
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    private void FollowVoices()
    {
        foreach (var (id, voice) in _voices.ToArray())
        {
            if (!voice.Tick())
            {
                _voices.Remove(id);
                voice.Dispose();
            }
        }
    }

    private static void Bark(BotOwner scav, EPhraseTrigger bark) => scav.GetPlayer.Say(bark, true, 0f, 0, 100, false, ETagFilter.None);

    private static EPhraseTrigger PhraseFor(Intent intent, bool agreed) =>
        (intent, agreed) switch
        {
            (Intent.Peace, true) => EPhraseTrigger.Cooperation,
            (Intent.Surrender or Intent.GiveLoot, true) => EPhraseTrigger.HoldFire,
            (Intent.Leave, true) => EPhraseTrigger.Going,
            (Intent.Insult, _) => EPhraseTrigger.OnFight,
            _ => EPhraseTrigger.Negative,
        };

    private void Problem(string text)
    {
        Plugin.Logger.LogWarning(text);
        if (!_disposed && Time.unscaledTime >= _nextProblem)
        {
            _nextProblem = Time.unscaledTime + 20f;
            Subtitles.Problem(text);
        }
    }
}
