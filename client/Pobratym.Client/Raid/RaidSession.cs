using EFT;
using Pobratym.Client.Lips;
using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Pobratym.Client.Voice;
using UnityEngine;
using Random = System.Random;
using Microphone = Pobratym.Client.Voice.Microphone;

namespace Pobratym.Client.Raid;

/// <summary>One raid: listens to the player, lets whoever is near or the teammates answer and makes the outcome happen.</summary>
internal sealed partial class RaidSession : IDisposable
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
    private readonly GameVoices _gameVoices;
    private GlobalEventDispatcher? _events;
    private bool _holding;
    private bool _byRadio;
    private bool _keyRefused;
    private int _speaking;
    private bool _toldNoVoice;
    private bool _waiting;
    private bool _disposed;
    private float _keyDownAt;
    private float _nextSlowTick;
    private float _nextProblem;
    private readonly RaidMenu _menu;

    public GameWorld World { get; }

    /// <summary>True while the player is speaking or waiting for an answer.</summary>
    public bool IsBusy => _holding || _waiting || _speaking > 0;

    public RaidSession(GameWorld world, Player player, PhraseBank bank)
    {
        World = world;
        _player = player;
        _microphone = new Microphone(
            chunk => MainThread.Run(() => Heard(chunk)),
            error => MainThread.Run(() => Problem(error)));

        _onPhrase = new Action<GlobalEventDispatcher.PhraseDelegateInfo>(OnPhrase);
        _onKill = new Action<IPlayer, IPlayer>(OnKill);
        _squad = new MateSquad(world, player, _server, Finished);
        _gameVoices = new GameVoices(world, player, bank, VoiceByThemselves,
            who => _voices.TryGetValue(who.ProfileId, out var voice) && voice.IsAnswer,
            who => _squad.Find(who.ProfileId)?.Info.Name,
            _squad.MayShout,
            (who, sound, track, pitch) => Play(who, sound, track, pitch, false, false));
        _menu = new RaidMenu(this);
        Hud.Sign.Tell("POBRATYM ATTIVO", $"Radio {PanelSettings.RadioKey} · Voce {PanelSettings.TalkKey} · Menu {PanelSettings.MenuKey}", PanelSettings.Troubles(), Time.unscaledTime);
        Plugin.Logger.LogInfo("Raid started");
    }

    public void Tick()
    {
        _menu.Tick();
        ReadKey();
        FollowPlayerShots();
        FollowVoices();
        _gameVoices.Tick();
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
                Betrayed(group, "the player hit one of them", true);
            }
        }

        FollowParleys();
        FollowOpenMic();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _menu.Dispose();
        Hud.Sign.Hide();
        _microphone.Stop();
        StopParleys();
        _squad.Stop();
        _gameVoices.Dispose();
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
        if (!PanelSettings.Enabled)
        {
            if (_holding)
            {
                // Turned off in the middle of a sentence: nobody would answer it
                _holding = false;
                _held.Clear();
                _microphone.Stop();
                Hud.Sign.Hide();
            }

            return;
        }

        var radio = Input.GetKey(PanelSettings.RadioKey);
        if (Plugin.Settings.OpenMic.Value)
        {
            // Held at any moment of the sentence
            _byRadio |= radio;
            return;
        }

        var down = _holding ? Input.GetKey(_byRadio ? PanelSettings.RadioKey : PanelSettings.TalkKey) : radio || Input.GetKey(PanelSettings.TalkKey);
        if (down && !_holding && !_keyRefused && !_waiting && !_microphone.IsRunning)
        {
            if (!CanAnyoneHear(radio))
            {
                // Once for each press
                _keyRefused = true;
                Hud.Sign.Fail(radio ? "Nessun compagno in ascolto via radio." : "Nessuno è abbastanza vicino da sentirti.", Time.unscaledTime);

                return;
            }

            _holding = true;
            _byRadio = radio;
            _keyDownAt = Time.unscaledTime;
            _held.Clear();
            Hud.Sign.Listen(radio);
            if (radio)
            {
                Hud.Click(true);
            }

            _microphone.Start();
            if (!radio && NearestListener() is { Mate: null } listener)
            {
                MaybeListen(listener.Bot, MaxSeconds);
            }
        }
        else if (_holding && (!down || Time.unscaledTime - _keyDownAt > MaxSeconds))
        {
            // The sentence goes out when the microphone has delivered its last piece: see Heard
            _holding = false;
            _microphone.Stop();
            if (_byRadio)
            {
                Hud.Click(false);
            }
        }

        _keyRefused &= down;
    }

    private bool CanAnyoneHear(bool radio) => radio ? _squad.AnyoneListening : NearestListener() != null;

    private void FollowOpenMic()
    {
        var wanted = PanelSettings.Enabled && Plugin.Settings.OpenMic.Value && (CanAnyoneHear(false) || _squad.AnyoneListening);
        if (wanted && !_microphone.IsRunning)
        {
            _cutter.Reset();
            _byRadio = false;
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
            var sentence = chunk.Length == 0 || _waiting || !PanelSettings.Enabled ? null : _cutter.Add(chunk);
            if (sentence != null)
            {
                Send(sentence, _byRadio);
                _byRadio = false;
            }
        }
        else if (chunk.Length > 0)
        {
            _held.Add(chunk);
            Hud.Sign.Hear(chunk);
        }
        else
        {
            var sentence = _held.SelectMany(c => c).ToArray();
            _held.Clear();
            if (sentence.Length < Wav.SampleRate / 2)
            {
                // A key touched by mistake, unless the sign already says what else went wrong
                if (Hud.Sign.State == SignState.Listening)
                {
                    Hud.Sign.Fail("Tieni premuto il tasto mentre parli.", Time.unscaledTime);
                }

                StopListening();
            }
            else if (!Hud.Sign.HeardSomething)
            {
                Hud.Sign.Fail("Il microfono non sente niente. Controlla quello predefinito di Windows.", Time.unscaledTime);
                StopListening();
            }
            else
            {
                Send(sentence, _byRadio);
            }
        }
    }

    private async void Send(short[] samples, bool byRadio)
    {
        try
        {
            var listener = byRadio ? null : NearestListener();
            var mates = byRadio ? _squad.Listening : _squad.Listening.Where(mate => mate.FromPlayer <= Plugin.Settings.HearingRange.Value).ToArray();
            if ((listener == null && mates.Count == 0) || _waiting)
            {
                Hud.Sign.Fail(_waiting ? "Un attimo: sto ancora rispondendo a prima." : "Chi ti sentiva non c'è più.", Time.unscaledTime);
                StopListening();
                return;
            }

            _waiting = true;
            Hud.Sign.Transcribe(byRadio, Time.unscaledTime);
            // Everything the answer needs from the game is read now: after the first await this is another thread
            var stranger = listener is { Mate: null } ? listener.Bot : null;
            var name = "";
            var role = "";
            Situation situation = default;
            var offer = Offer.Nothing;
            string[] said = [];
            if (stranger != null)
            {
                ScavMouth.Prepare(stranger.GetPlayer);
                MaybeListen(stranger, (float)(TranscribeTimeout + TalkTimeout).TotalSeconds);
                name = stranger.Profile.Info.Nickname;
                role = RoleOf(stranger);
                situation = Look(stranger, 0f);
                offer = OfferOf(stranger, situation);
                said = SaidWith(stranger);
            }

            // The one the player is speaking to comes first, and answers
            mates = mates.OrderBy(mate => mate == listener?.Mate ? 0 : 1).ToArray();
            var briefings = mates.Select(mate => Brief(mate, mates)).ToArray();
            var language = PanelSettings.Language;
            var useAi = Plugin.Settings.UseAi.Value;

            var heard = await _server.TranscribeAsync(Wav.Encode(samples), language, TranscribeTimeout).ConfigureAwait(false);
            var text = heard.Text?.Trim() ?? "";
            if (!heard.Ok || text.Length == 0)
            {
                MainThread.Run(() => Finish(() =>
                {
                    if (!heard.Ok)
                    {
                        ServerProblem(() => Problem(heard.Error ?? "Non ho potuto trascrivere la voce."));
                    }
                    else
                    {
                        Hud.Sign.Fail("Non ho capito le parole. Riprova più vicino al microfono.", Time.unscaledTime);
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
                    Hud.Sign.Understood(text, Time.unscaledTime);
                }
            });

            var order = OrderReader.Read(text, briefings.Select(b => b.Name));
            // Aloud, a teammate's name is enough to speak to them while somebody else is closer
            if (stranger == null || order.Name != null || (order.Order == Order.Quiet && mates.Count > 0))
            {
                await AnswerAsMate(mates, briefings, order, text, useAi, byRadio).ConfigureAwait(false);
                return;
            }

            AiReply? reply = null;
            if (useAi)
            {
                var answer = await _server.TalkAsync(ScavPrompt.Build(name, role, language, situation, offer.Things.Select(thing => thing.Name).ToArray(), offer.Generous, said), text, TalkTimeout).ConfigureAwait(false);
                reply = answer is { Ok: true, Text: not null } ? AiReply.Parse(answer.Text) : null;
                if (reply == null)
                {
                    AiFailed($"No usable AI answer, reading the sentence without it: {answer.Error ?? answer.Text}");
                }
            }

            var intent = reply?.Intent ?? IntentReader.Read(text);
            MainThread.Run(() => Finish(() =>
            {
                if (stranger != null)
                {
                    Remember(stranger, "Them", text);
                }

                Answer(stranger, intent, reply, offer);
            }));
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
            MainThread.Run(() => Finish(StopListening));
        }
    }

    private static void AiFailed(string details)
    {
        Plugin.Logger.LogWarning(details);
        MainThread.Run(() => Hud.Sign.Warn(PanelSettings.AiReady ? "L'AI non risponde: uso le risposte pronte." : "Manca la chiave dell'AI: uso le risposte pronte."));
    }

    /// <summary>The awake teammates, for the menu.</summary>
    public IReadOnlyList<Mate> Mates => _squad.Listening;

    public void CommandByRadio(string? name, Order order) => Command(_squad.Listening, name, order, null, true);

    private void Finish(Action action)
    {
        _waiting = false;
        if (!_disposed)
        {
            action();
            if (Hud.Sign.State == SignState.Working)
            {
                // They only grunted
                Hud.Sign.Hide();
            }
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

                    if (NearestListener() is { Mate: null, Bot: var scav } && (IsLookedAt(scav) || GroupOf(scav).Talking) && IntentIn(info.phrase) is var asked && asked != Intent.None)
                    {
                        if (!_waiting)
                        {
                            Answer(scav, asked, null);
                        }
                    }
                    else
                    {
                        Command(_squad.Listening, null, order, null, false);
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
                    if (!_disposed && !_waiting && NearestListener() is { Mate: null, Bot: var scav })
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
            EPhraseTrigger.Silence => Order.Quiet,
            EPhraseTrigger.NeedMedkit => Order.Heal,
            _ => Order.None,
        };

    // ---- Teammates ----

    private MateSituation Brief(Mate mate, IReadOnlyList<Mate> all) => new(
        mate.Info.Name, mate.Info.Style, mate.Info.Temper, PanelSettings.Language, mate.Info.Talkativeness, mate.FromPlayer,
        mate.Bot.GetPlayer.HealthController.GetBodyPartHealth(EBodyPart.Common, true).Normalized, mate.Fighting,
        all.Where(other => other != mate).Select(other => other.Info.Name).ToArray(), mate.Info.Origin, mate.Info.HotHeaded,
        mate.Info.Background, _groups.Values.Any(group => group.Talking), mate.Info.Medic, mate.Info.Scav);

    /// <summary>A plain order is carried out at once; anything else goes to the AI, which may find an order in it. Not on the main thread.</summary>
    private async Task AnswerAsMate(IReadOnlyList<Mate> mates, MateSituation[] briefings, HeardOrder heard, string text, bool useAi, bool byRadio)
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
                AiFailed($"No usable AI answer from a teammate: {answer.Error ?? answer.Text}");
            }
        }

        MainThread.Run(() => Finish(() =>
        {
            StopListening();
            Command(mates, heard.Name, reply?.Order ?? heard.Order, reply?.Say, byRadio);
        }));
    }

    private void Command(IReadOnlyList<Mate> mates, string? name, Order order, string? say, bool byRadio)
    {
        // Some may have died since the player spoke
        var called = mates.Where(mate => mate.IsAwake && (name == null || mate.Info.Name == name)).ToArray();
        if (called.Length == 0)
        {
            return;
        }

        if (order == Order.Heal)
        {
            // The one who can, even if everyone was asked
            var medic = called.OrderByDescending(mate => mate.CanTreat() == Remedy.Coming).ThenByDescending(mate => mate.Info.Medic).First();
            var remedy = medic.CanTreat();
            if (remedy != Remedy.Coming)
            {
                SayAsMate(medic, MateLines.For(remedy, PanelSettings.Language), EPhraseTrigger.Negative, byRadio);
                return;
            }

            called = [medic];
        }

        IReadOnlyList<Mate> refused = [];
        if (order != Order.None)
        {
            Plugin.Logger.LogInfo($"{order} for {string.Join(", ", called.Select(mate => mate.Info.Name))}");
            refused = _squad.Obey(order, called);
        }

        // Whoever refuses is the one with something to say
        var speaker = refused.FirstOrDefault() ?? called[0];
        if (refused.Count > 0)
        {
            SayAsMate(speaker, Pick(ParleyLines.For(Remark.NotYet, PanelSettings.Language)), EPhraseTrigger.Negative, byRadio);
            return;
        }

        SayAsMate(speaker, string.IsNullOrEmpty(say) ? MateLines.For(order, PanelSettings.Language) : say, order switch
        {
            Order.Go => EPhraseTrigger.Going,
            Order.None => EPhraseTrigger.DontKnow,
            _ => EPhraseTrigger.Roger,
        }, byRadio);
    }

    private void SayAsMate(Mate mate, string? text, EPhraseTrigger bark, bool byRadio)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Subtitles.Mate(mate.Info.Name, text);
            Hud.Sign.Answer(mate.Info.Name, text, Time.unscaledTime);
        }

        // Too far to be heard without a radio, whichever way they were called
        SayAloud(mate.Bot, text, VoiceToPlayer(mate.Bot.GetPlayer), bark, byRadio || mate.FromPlayer > Plugin.Settings.HearingRange.Value);
    }

    private void Finished(Mate mate, Order order)
    {
        if (order == Order.Heal)
        {
            SayAsMate(mate, MateLines.Treated(PanelSettings.Language), EPhraseTrigger.Roger, false);
            return;
        }

        var lines = Phrases.For(nameof(EPhraseTrigger.OnPosition), PanelSettings.Language);
        SayAsMate(mate, lines.Length == 0 ? null : lines[Random.Shared.Next(lines.Length)], EPhraseTrigger.OnPosition, false);
    }

    private bool IsLookedAt(BotOwner bot) => Vector3.Angle(_player.LookDirection, bot.Position - _player.Position) < 15f;

    // ---- Deciding ----

    private void Answer(BotOwner? scav, Intent intent, AiReply? reply, Offer? offer = null)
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
            Remember(scav, "You", reply?.Yes);
            Say(scav, reply is { Yes.Length: > 0 } ? reply.Yes : null, EPhraseTrigger.MumblePhrase);
            EndTurn(scav, group);
            return;
        }

        if (Time.time < group.NextAnswer)
        {
            group.StopListening();
            return;
        }

        group.NextAnswer = Time.time + AnswerPause;
        group.Speaker = scav.ProfileId;
        var situation = Look(scav, reply?.Persuasion ?? 0f);
        offer ??= OfferOf(scav, situation);

        var chance = Odds.Of(intent, situation);
        // Even the kindest can't give what they don't have.
        // Whoever already agreed to a truce doesn't change their mind when asked again
        var agreed = (intent == Intent.Peace && group.Truce) || (intent != Intent.Gift || offer.Things.Length > 0) && Random.Shared.NextSingle() < chance;
        Plugin.Logger.LogInfo($"{name}: {intent}, chance {chance:P0}, {(agreed ? "agreed" : "refused")}");

        var line = agreed ? reply?.Yes : reply?.No;
        line = string.IsNullOrEmpty(line) ? Lines.For(intent, agreed) : line;
        Remember(scav, "You", line);
        Say(scav, line, PhraseFor(intent, agreed));
        if (!agreed)
        {
            group.Refusals++;
            EndTurn(scav, group);
            if (intent == Intent.Insult && group.Truce && !_captives.ContainsKey(scav.ProfileId) && Random.Shared.NextSingle() < 0.3f)
            {
                Betrayed(group, "insulted", false);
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
            case Intent.Gift when _captives.ContainsKey(scav.ProfileId):
                Capture(scav).GiveLoot();
                break;
            case Intent.Leave when _captives.Remove(scav.ProfileId, out var captive):
                captive.Release();
                break;
        }

        Settle(scav, intent, situation, offer, reply?.Gift ?? 0);
    }

    /// <summary>No agreement yet: they go on talking, or the time for words is over.</summary>
    private void EndTurn(BotOwner scav, ScavGroup group)
    {
        if (group.Talking && !group.UseTurn())
        {
            GiveUp(group, false);
            return;
        }

        group.StopListening();
        MaybeMeddle(scav, 4f);
    }

    private Captive Capture(BotOwner scav)
    {
        if (!_captives.TryGetValue(scav.ProfileId, out var captive))
        {
            _talkers.Remove(scav.ProfileId);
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
            Kind = KindOf(scav) ?? Kind.Scav,
            GroupKind = group.Members.Select(KindOf).Max() ?? Kind.Scav,
            SameFaction = _player.Side != EPlayerSide.Savage && scav.GetPlayer.Side == _player.Side,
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
            Standoff = IsStandoff(scav),
            Tension = group.Tension,
            Betrayed = group.WasBetrayed,
            Truce = group.Truce,
            // Another number than courage: the brave are not all liars
            Cunning = NumberOf(scav.ProfileId) / 7 % 101 / 100f,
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
        if (group.Truce || group.WasBetrayed)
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
            if (group.Group.IsEnemy(_player.Cast<IPlayer>()))
            {
                // It was a fight: now it is a negotiation
                BeginTalk(scav);
            }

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

    // ---- Who is around ----

    /// <summary>Whoever would answer now if the player spoke aloud. Mate is null for a stranger.</summary>
    private Listener? NearestListener()
    {
        Listener? best = null;
        var bestScore = float.MaxValue;
        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active || bot.BotsGroup == null || KindOf(bot) == null)
            {
                continue;
            }

            var toBot = bot.Position - _player.Position;
            var talking = _groups.TryGetValue(bot.BotsGroup.Id, out var known) && known.Talking;
            if (toBot.magnitude > Plugin.Settings.HearingRange.Value * (talking ? ShoutRange : 1f))
            {
                continue;
            }

            // First whoever the player is looking at, then strangers: teammates are always around, and have the radio
            var mate = _squad.Find(bot.ProfileId);
            var score = toBot.magnitude * (1f + Vector3.Angle(_player.LookDirection, toBot) / 60f)
                + (IsLookedAt(bot) ? 0f : mate == null ? 1000f : 2000f)
                // Whoever is negotiating is in cover, so the player can't look at them
                - (!talking ? 0f : known!.Speaker == bot.ProfileId ? 9000f : 8000f);
            if (score < bestScore)
            {
                (best, bestScore) = (new Listener(bot, mate), score);
            }
        }

        return best;
    }

    private static string RoleOf(BotOwner bot) => bot.Profile.Info.Settings.Role.ToString();

    /// <summary>Null for whoever doesn't speak.</summary>
    private static Kind? KindOf(BotOwner bot) => Characters.KindOf(RoleOf(bot));

    private sealed record Listener(BotOwner Bot, Mate? Mate);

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
            if (_disposed || victim == null || victim.BotsGroup == null || KindOf(victim) == null || _squad.Find(victim.ProfileId) != null)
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
                        Betrayed(group, "the player killed one of them", true);
                    }
                }
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    private void Betrayed(ScavGroup group, string why, bool byPlayer)
    {
        SendAway(group);
        group.Betray(why, byPlayer);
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
            Hud.Sign.Answer(scav.Profile.Info.Nickname, text, Time.unscaledTime);
        }

        SayAloud(scav, text, VoiceToPlayer(scav.GetPlayer), bark, false);
    }

    /// <summary>How they speak to the player: in the player's language, with their own accent.</summary>
    private VoiceOf? VoiceToPlayer(Player who)
    {
        var person = NumberOf(who.ProfileId);
        var mate = _squad.Find(who.ProfileId);
        return PanelSettings.Voices.ToPlayer(OriginOf(who), PanelSettings.Language, person, mate?.Info.Voice) is { } voice
            ? new VoiceOf(voice, PanelSettings.Language, mate == null ? Voices.PitchFor(person) : 1f)
            : null;
    }

    /// <summary>How they speak by themselves and in a fight: in their own language. The player's character speaks the player's.</summary>
    private VoiceOf? VoiceByThemselves(Player who)
    {
        if (who.IsYourPlayer)
        {
            return VoiceToPlayer(who);
        }

        var person = NumberOf(who.ProfileId);
        var mate = _squad.Find(who.ProfileId);
        return PanelSettings.Voices.ByThemselves(OriginOf(who), person, mate?.Info.Voice) is var (voice, language)
            ? new VoiceOf(voice, language, mate == null ? Voices.PitchFor(person) : 1f)
            : null;
    }

    private Origin OriginOf(Player who)
    {
        if (_squad.Find(who.ProfileId) is { } mate)
        {
            return Enum.TryParse<Origin>(mate.Info.Origin, true, out var origin) ? origin : Origin.Ukrainian;
        }

        // The player's own character sounds like nobody else around
        return who.AIData?.BotOwner is { } bot ? Characters.OriginOf(RoleOf(bot), NumberOf(who.ProfileId)) : Origin.American;
    }

    /// <summary>With the given voice, or with one of the game's phrases when there is no text or no voice.</summary>
    private void SayAloud(BotOwner bot, string? text, VoiceOf? voice, EPhraseTrigger bark, bool byRadio)
    {
        if (string.IsNullOrEmpty(text) || voice == null || !Plugin.Settings.Voices.Value)
        {
            if (PanelSettings.Enabled && Plugin.Settings.Voices.Value && !PanelSettings.Voices.AnyReady)
            {
                NoVoice("Mancano le voci dei personaggi. Scaricale dal pannello di Pobratym.");
            }

            Bark(bot, bark);
            return;
        }

        // The mouth takes a moment to get ready: the wait for the voice covers it
        ScavMouth.Prepare(bot.GetPlayer);
        var sentence = _sentences[bot.ProfileId] = _sentences.GetValueOrDefault(bot.ProfileId) + 1;
        Speak(bot, bot.ProfileId, sentence, text, voice.Value, bark, byRadio);
    }

    private async void Speak(BotOwner bot, string id, int sentence, string text, VoiceOf voice, EPhraseTrigger bark, bool byRadio)
    {
        _speaking++;
        PcmSound? sound = null;
        MouthTrack? track = null;
        string? error;
        try
        {
            (sound, error) = await _server.SpeakAsync(text, voice.Language, voice.Voice, SpeakTimeout).ConfigureAwait(false);
            if (sound != null && byRadio)
            {
                sound = RadioEffect.Apply(sound, Random.Shared);
            }
            else if (sound != null)
            {
                track = new MouthTrack(sound.Samples, sound.SampleRate);
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
            error = "Una battuta non è riuscita. I dettagli sono nel log.";
        }

        MainThread.Run(() =>
        {
            _speaking--;
            // Too late if they have died or already said something else
            if (_disposed || bot == null || bot.IsDead || _sentences[id] != sentence)
            {
                return;
            }

            if (sound != null)
            {
                Play(bot.GetPlayer, sound, track, voice.Pitch, byRadio, true);
                return;
            }

            ServerProblem(() => NoVoice(error ?? "Il server non ha dato la voce."));
            Bark(bot, bark);
        });
    }

    /// <summary>Tells the player once: they can play without voices.</summary>
    private void NoVoice(string why)
    {
        Plugin.Logger.LogWarning(why);
        if (!_toldNoVoice)
        {
            _toldNoVoice = true;
            Subtitles.Problem(why);
        }
    }

    private void Play(Player who, PcmSound sound, MouthTrack? track, float pitch, bool byRadio, bool isAnswer)
    {
        if (_voices.Remove(who.ProfileId, out var before))
        {
            before.Dispose();
        }

        _voices[who.ProfileId] = new ScavVoice(who, sound, track, pitch, byRadio, isAnswer);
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

    /// <summary>Tells the player only if Pobratym is still on: turned off, it refuses everything and that is fine.</summary>
    private void ServerProblem(Action tell) => PanelSettings.WhenFresh(() =>
    {
        if (!_disposed && PanelSettings.Enabled)
        {
            tell();
        }
    });

    private void Problem(string text)
    {
        Plugin.Logger.LogWarning(text);
        if (_disposed)
        {
            return;
        }

        Hud.Sign.Fail(text, Time.unscaledTime);
        if (!Hud.Works && Time.unscaledTime >= _nextProblem)
        {
            _nextProblem = Time.unscaledTime + 20f;
            Subtitles.Problem(text);
        }
    }
}
