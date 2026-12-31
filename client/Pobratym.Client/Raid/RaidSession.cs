using System.Text.Json;
using EFT;
using Pobratym.Client.Lips;
using Pobratym.Client.Map;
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
    /// <summary>Let go before they had thrown everything away: they finish while they leave.</summary>
    private readonly List<Captive> _leaving = [];
    private readonly Senses _senses;
    private readonly Census _census;
    private float _nextArrival;
    private float _nextGrenade;
    private readonly ServerLink _server = new();
    private readonly Microphone _microphone;
    private readonly SpeechCutter _cutter = new(() => Plugin.Settings.OpenMicThreshold.Value, MaxSeconds * 10);
    private readonly List<short[]> _held = [];
    private readonly Dictionary<string, ScavVoice> _voices = [];
    private readonly Dictionary<string, int> _sentences = [];
    private readonly GlobalEventDispatcher.PhraseDelegate _onPhrase;
    private readonly GlobalEventDispatcher.KillDelegate _onKill;
    private readonly GlobalEventDispatcher.GestusDelegate _onGesture;
    private readonly MateSquad _squad;
    private readonly GameVoices _gameVoices;
    private readonly List<(float At, string Who, string Text)> _teamSaid = [];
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
    private readonly RaidMap _map;
    private readonly MateTags _tags;
    private readonly PhraseBank _bank;
    private readonly LoweredWeapon _weapon;
    /// <summary>What the player is carrying, read again at most once a second.</summary>
    private readonly Kit _kit;
    // What each one has to say once their current word is over
    private readonly Dictionary<string, ScavVoice> _next = [];
    private readonly Dictionary<string, float> _lastTalked = [];
    private readonly Dictionary<string, float> _barked = [];
    private Timing _timing = new();
    private (string Title, string Text)? _farewell;
    private int _exchange;

    public GameWorld World { get; }

    /// <summary>True while the player is speaking or waiting for an answer.</summary>
    public bool IsBusy => _holding || _waiting || _speaking > 0;

    public RaidSession(GameWorld world, Player player, PhraseBank bank)
    {
        World = world;
        _player = player;
        _bank = bank;
        _bank.Tally.Reset();
        _weapon = new LoweredWeapon(player);
        _kit = new Kit(player);
        _microphone = new Microphone(
            chunk => MainThread.Run(() => Heard(chunk)),
            error => MainThread.Run(() => Problem(error)));

        _onPhrase = new Action<GlobalEventDispatcher.PhraseDelegateInfo>(OnPhrase);
        _onKill = new Action<IPlayer, IPlayer>(OnKill);
        _onGesture = new Action<BotReceiverGestus>(OnGesture);
        _senses = new Senses(world);
        Gaze.Begin(player);
        GestureHook.Begin();
        GestureHook.Seen = Report;
        _squad = new MateSquad(world, player, _server, Finished) { Report = ReportContact, Shot = ShotByPlayer, Grenade = ShoutGrenade, Called = ShoutDrill, Told = SayAboutRoom, Fell = SayFallen, Downed = HearOfKill };
        _census = new Census(world, id => _squad.Find(id) != null);
        _gameVoices = new GameVoices(world, player, bank, VoiceByThemselves,
            IsTalking,
            who => _squad.Find(who.ProfileId)?.Info.Name,
            MayShout,
            who => _lastTalked.ContainsKey(who.ProfileId),
            (who, sound, track, pitch, loudness) => PlayWhole(who, sound, track, pitch, false, false, false, loudness));
        _map = new RaidMap(world, player, () => _squad.Listening.Select(mate => (mate.Info.Name, mate.Bot.Position)));
        _tags = new MateTags(player);
        GameKey.Begin();
        Departure.Begin();
        Departure.Ended = how => _farewell = _squad.Leave(how) ?? _farewell;
        _menu = new RaidMenu(this, _map.OpenLarge);
        PanelSettings.Greet("POBRATYM ATTIVO", $"Radio {PanelSettings.RadioKey} · Voce {PanelSettings.TalkKey} · Menu {PanelSettings.MenuKey} · Mappa {PanelSettings.MapKey}");
        Plugin.Logger.LogInfo("Raid started");
    }

    public void Tick()
    {
        _senses.Tick();
        _census.Tick();
        if (!_map.IsLarge)
        {
            _menu.Tick();
        }

        _map.Tick(PanelSettings.Enabled && !_menu.IsOpen && !Cursor.visible);
        _weapon.Tick(PanelSettings.Enabled && !_menu.IsOpen && !_map.IsLarge && !Cursor.visible);
        _tags.Tick(_squad.Listening, PanelSettings.Enabled && PanelSettings.MateNames && !_menu.IsOpen && !_map.IsLarge && !Cursor.visible);
        ReadKey();
        FollowPlayerShots();
        LookForMeetings();
        LookForBystanders();
        FollowSurrenders();
        FollowSummons();
        FollowVoices();
        foreach (var group in _groups.Values)
        {
            group.Guard();
        }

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
                    RaisedHands.Lower(captive.Bot.GetPlayer);
                }
            }
        }

        for (var i = _leaving.Count - 1; i >= 0; i--)
        {
            try
            {
                if (_leaving[i].IsGone || !_leaving[i].Finish())
                {
                    _leaving.RemoveAt(i);
                }
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"Someone who surrendered keeps what is left: {e}");
                _leaving.RemoveAt(i);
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
            if (IsSlipOn(group))
            {
                continue;
            }

            if (group.Tick())
            {
                Betrayed(group, "the player or a teammate hit one of them", group.Truce);
            }
        }

        FollowParleys();
        FollowKills();
        WatchOverPlayer();
        LeaveTogether();
        FollowGrudges();
        FollowAppetites();
        WatchMissions();
        FollowOpenMic();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Plugin.Logger.LogInfo(_bank.Tally.ToString());
        _menu.Dispose();
        _map.Dispose();
        _tags.Dispose();
        Departure.Ended = null;
        Hud.Sign.Clear();
        if (_farewell is { } farewell && PanelSettings.Enabled)
        {
            Hud.Sign.Tell(farewell.Title, farewell.Text, "", Time.unscaledTime);
        }

        _weapon.Raise();
        _microphone.Stop();
        StopParleys();
        Gaze.End();
        RaisedHands.Clear();
        Quarter.Clear();
        GestureHook.Seen = null;
        TellGrudges();
        _squad.Stop();
        _gameVoices.Dispose();
        foreach (var voice in _voices.Values.Concat(_next.Values))
        {
            voice.Dispose();
        }

        _voices.Clear();
        _next.Clear();
        if (_events != null)
        {
            _events.remove_OnPhraseSay(_onPhrase);
            _events.remove_OnKill(_onKill);
            _events.remove_OnGestusShow(_onGesture);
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
        _events.add_OnGestusShow(_onGesture);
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
                Attend(listener.Bot, MaxSeconds);
                WantFillers(listener.Bot);
            }
        }
        else if (_holding && (!down || Time.unscaledTime - _keyDownAt > MaxSeconds))
        {
            // The sentence goes out when the microphone has delivered its last piece: see Heard
            _holding = false;
            _timing = new Timing();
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
            var inFront = byRadio ? null : NearestListener();
            // Even with a teammate in front, some words can only be for the stranger behind them
            var lookingAtMate = inFront?.Mate != null;
            var listener = lookingAtMate ? NearestListener(true) ?? inFront : inFront;
            var mates = byRadio ? _squad.Listening : _squad.Listening.Where(mate => mate.FromPlayer <= Plugin.Settings.HearingRange.Value).ToArray();
            if ((listener == null && mates.Count == 0) || _waiting)
            {
                Hud.Sign.Fail(_waiting ? "Un attimo: sto ancora rispondendo a prima." : "Chi ti sentiva non c'è più.", Time.unscaledTime);
                StopListening();
                return;
            }

            _waiting = true;
            var exchange = ++_exchange;
            var timing = Plugin.Settings.OpenMic.Value ? new Timing() : _timing;
            Hud.Sign.Transcribe(byRadio, Time.unscaledTime);
            // Everything the answer needs from the game is read now: after the first await this is another thread
            var stranger = listener is { Mate: null } ? listener.Bot : null;
            var name = "";
            var role = "";
            Situation situation = default;
            var offer = Offer.Nothing;
            string[] said = [];
            var farAway = !byRadio && stranger == null ? StrangerInSight() : null;
            if (inFront is { Mate: { Fighting: false } mateSpokenTo })
            {
                Gaze.Face(mateSpokenTo.Bot, 4f);
            }

            if (stranger != null)
            {
                ScavMouth.Prepare(stranger.GetPlayer);
                MaybeListen(stranger, (float)(TranscribeTimeout + TalkTimeout).TotalSeconds);
                Attend(stranger, 10f);
                name = stranger.Profile.Info.Nickname;
                role = RoleOf(stranger);
                situation = Look(stranger, 0f);
                MaybeWish(stranger, ref situation);
                if (GroupOf(stranger).Wish is { } wish)
                {
                    wish.InPrompt = situation.WeaponDown;
                }

                offer = OfferOf(stranger, situation);
                said = SaidWith(stranger);
            }

            // The one the player is speaking to comes first, and answers
            mates = mates.OrderBy(mate => mate == inFront?.Mate ? 0 : 1).ToArray();
            var briefings = mates.Select(mate => Brief(mate, mates)).ToArray();
            // Also those who are too far to hear, to tell the player that they didn't
            var team = _squad.Listening.Select(TeamMember.Of).ToArray();
            var language = PanelSettings.Language;
            var useAi = Plugin.Settings.UseAi.Value;
            // What they could answer with, among the lines that are paid only once
            var readyMates = mates.Select((mate, i) => ReadyFor(mate.Bot, "mate", ReadyLines.MomentsOf(briefings[i]))).ToArray();
            var readyStranger = stranger == null ? ReadyChoice.None
                : ReadyFor(stranger, Characters.VoiceRole(role), ReadyLines.MomentsOf(situation), GroupOf(stranger).Wish is { InPrompt: true } asked ? RemarkOf(asked) : Remark.Demand);

            var heard = await _server.TranscribeAsync(Wav.Encode(samples), language, TranscribeTimeout).ConfigureAwait(false);
            var spoken = heard.Text?.Trim() ?? "";
            var text = Mishearing.Repair(spoken, language, team.SelectMany(one => new[] { one.Call.Name, one.Call.Nick }));
            if (text != spoken)
            {
                Plugin.Logger.LogInfo($"Heard \"{spoken}\", taken as \"{text}\"");
            }

            timing.Mark("words");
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
                    if (useAi)
                    {
                        // Only if the answer isn't here by then
                        Later(0.45f, () => Fill(exchange, (lookingAtMate ? null : stranger) ?? mates.FirstOrDefault()?.Bot));
                    }
                }
            });

            var order = OrderReader.Read(text, []).Order;
            // To a stranger "three" alone is an answer: there a number only calls someone together with an order
            var called = CallReader.Read(text, team.Select(one => stranger != null && order == Order.None ? one.Call with { Number = 0 } : one.Call).ToArray());
            var to = byRadio ? Addressee.Team : AddresseeReader.Read(text, order, called.Length > 0, stranger != null, lookingAtMate);
            if (to == Addressee.Team && called.Length == 0 && mates.Count == 0 && stranger != null)
            {
                // Nobody of the team can hear
                to = Addressee.Stranger;
            }

            if (!byRadio)
            {
                Plugin.Logger.LogInfo($"Said aloud, for {to}: heard by {(stranger != null ? name : "no stranger")}{(lookingAtMate ? $", looking at {inFront!.Mate!.Info.Name}" : "")}, {mates.Count} teammates near");
            }

            if (to == Addressee.Nobody)
            {
                timing.Mark("line");
                MainThread.Run(() => Finish(() =>
                {
                    StopListening();
                    if (mates.FirstOrDefault(mate => mate.IsAwake) is { } honest)
                    {
                        SayAsMate(honest, MateLines.Unheard(farAway != null, PanelSettings.Language) is { Length: > 0 } lines ? Pick(lines, honest.Bot) : null, EPhraseTrigger.Negative, timing);
                    }
                    else
                    {
                        Hud.Sign.Fail("Non ti sente nessuno.", Time.unscaledTime);
                    }
                }));
                return;
            }

            if (to == Addressee.Team && farAway != null && order == Order.HoldFire && called.Length == 0 && !AddresseeReader.CallsTeam(text))
            {
                // About the one over there, who can't hear: not an order for the whole raid
                timing.Mark("line");
                MainThread.Run(() => Finish(() =>
                {
                    StopListening();
                    HoldBack(farAway, mates);
                    if (mates.FirstOrDefault(mate => mate.IsAwake) is { } first)
                    {
                        SayAsMate(first, MateLines.For(Order.HoldFire, PanelSettings.Language), EPhraseTrigger.Roger, timing);
                    }
                }));
                return;
            }

            if (to == Addressee.Team || stranger == null)
            {
                await AnswerAsMate(mates, briefings, readyMates, team, called, order, text, useAi, timing).ConfigureAwait(false);
                return;
            }

            if (order == Order.HoldFire)
            {
                MainThread.Run(() => HoldBack(stranger, mates));
            }

            // The rules decide as soon as the AI has said what the player wants, then only one of its lines is needed
            var fields = new Dictionary<string, JsonElement>();
            Verdict? verdict = null;
            var decided = false;
            async Task DecideAsync()
            {
                decided = true;
                var read = AiReply.From(fields);
                verdict = await MainThread.Ask(() =>
                {
                    if (_disposed || stranger.IsDead)
                    {
                        return null;
                    }

                    if (read.Intent == Intent.Peace)
                    {
                        // The same words in any language
                        HoldBack(stranger, mates);
                    }

                    return Decide(stranger, read.Intent, read, offer);
                }).ConfigureAwait(false);
                timing.Mark("decision");
            }

            if (useAi)
            {
                var prompt = ScavPrompt.Build(name, role, language, situation, offer.Things.Select(thing => thing.Name).ToArray(), offer.Generous, said, PanelSettings.Voices.Expressive, readyStranger.Prompt(false));
                var answer = await _server.TalkFieldsAsync(prompt, text, async (field, value) =>
                {
                    timing.Mark("AI");
                    fields[field] = value;
                    if (!decided && AiReply.CanDecide(fields))
                    {
                        await DecideAsync().ConfigureAwait(false);
                    }

                    return decided && (verdict == null || fields.ContainsKey(AiReply.LineOf(verdict.Outcome)));
                }, TalkTimeout).ConfigureAwait(false);
                if (!decided && fields.ContainsKey("intent"))
                {
                    await DecideAsync().ConfigureAwait(false);
                }

                if (!decided)
                {
                    AiFailed($"No usable AI answer, reading the sentence without it: {answer.Error ?? answer.Text}");
                }
            }

            timing.Mark("line");
            MainThread.Run(() => Finish(() =>
            {
                Remember(stranger, "Them", text);
                if (!decided)
                {
                    Answer(stranger, IntentReader.Read(text), null, offer, timing);
                }
                else if (verdict != null)
                {
                    Deliver(verdict, readyStranger.Resolve(AiReply.From(fields).For(verdict.Outcome), AiReply.LineOf(verdict.Outcome)), timing);
                }
                else
                {
                    Plugin.Logger.LogInfo($"No answer to \"{text}\": {(stranger.IsDead ? $"{name} is dead" : $"{name} had just answered")}");
                    StopListening();
                }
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

    public void CommandByRadio(string? name, Order order) => Command(_squad.Listening, name == null ? [] : [name], order, null);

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
                        Command(_squad.Listening, [], order, null);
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
            EPhraseTrigger.CoverMe => Order.Guard,
            EPhraseTrigger.FollowMe => Order.Follow,
            EPhraseTrigger.Regroup or EPhraseTrigger.GetBack => Order.Come,
            EPhraseTrigger.NeedHelp => Order.Help,
            EPhraseTrigger.HoldPosition or EPhraseTrigger.Stop => Order.Hold,
            EPhraseTrigger.GoForward or EPhraseTrigger.Gogogo => Order.Go,
            EPhraseTrigger.Silence => Order.Quiet,
            EPhraseTrigger.NeedMedkit => Order.Heal,
            EPhraseTrigger.GetInCover => Order.Cover,
            _ => Order.None,
        };

    // ---- Teammates ----

    private MateSituation Brief(Mate mate, IReadOnlyList<Mate> all) => new(
        mate.Info.Name, mate.Info.Style, mate.Info.Temper, PanelSettings.Language, mate.Info.Talkativeness, mate.FromPlayer,
        mate.Bot.GetPlayer.HealthController.GetBodyPartHealth(EBodyPart.Common, true).Normalized, mate.Fighting,
        all.Where(other => other != mate).Select(other => other.Info.Name).ToArray(), mate.Info.Origin, mate.Info.HotHeaded,
        mate.Info.Background, _groups.Values.Any(group => group.Talking), mate.Info.Medic, mate.Info.Scav,
        _teamSaid.Where(line => Time.time - line.At < 180f).Select(line => $"{(line.Who == mate.Info.Name ? "You" : line.Who)}: {line.Text}").ToArray(),
        Surroundings(mate), CallsFor(mate), new[] { mate }.Concat(all.Where(other => other != mate)).Select(one => $"{one.Info.Name}: {Carried(one)}").ToArray(),
        GrudgesFor(mate), NeedOf(mate), MissionFacts.For(OpenMissions(), MapName));

    /// <summary>What was said on the radio or among them, so that an answer follows from the one before.</summary>
    private void RememberInTeam(string who, string text)
    {
        _teamSaid.Add((Time.time, who, text));
        if (_teamSaid.Count > MostRemembered)
        {
            _teamSaid.RemoveAt(0);
        }
    }

    /// <summary>A plain order is carried out at once; anything else goes to the AI, which may find an order in it. Not on the main thread.</summary>
    private async Task AnswerAsMate(IReadOnlyList<Mate> mates, MateSituation[] briefings, ReadyChoice[] choices, TeamMember[] team, string[] called, Order heard, string text, bool useAi, Timing timing)
    {
        string? excuse = null;
        if (called.Length == 0 && SpecialityReader.Read(text) is var kind && kind != Speciality.None)
        {
            // Whoever has what it takes. Asking for a medic has its own answers when there is none
            called = SpecialityReader.Best(kind, [.. team.Select(one => (one.Call.Name, one.Arms, one.Medic, one.Style))]);
            excuse = called.Length == 0 && kind is not (Speciality.Medic or Speciality.Assault) ? SpecialityReader.Nobody(PanelSettings.Language) : null;
        }

        var near = called.Where(name => briefings.Any(briefing => briefing.Name == name)).ToArray();
        if (briefings.Length == 0 || (called.Length > 0 && near.Length == 0))
        {
            MainThread.Run(() => Finish(() =>
            {
                Hud.Sign.Fail($"{(called.Length > 1 ? "Sono" : "È")} troppo lontano: usa la radio ({PanelSettings.RadioKey}).", Time.unscaledTime);
                StopListening();
            }));
            return;
        }

        called = near;
        MateReply? reply = null;
        // Where things are is known without asking the AI, in the languages that have lines for it
        var aboutMissions = heard == Order.None && excuse == null && MissionReader.Asks(text);
        var question = heard == Order.None && !aboutMissions && excuse == null && PlaceLines.NoEnemies(PanelSettings.Language) != null ? QuestionReader.Read(text) : Question.None;
        // The same few shouts in every raid: their answers are recorded once
        var shout = (heard is Order.None or Order.Contact) && !aboutMissions && question == Question.None && excuse == null ? QuickCalls.Read(text, team.Select(one => one.Call.Name)) : QuickCall.None;
        var ready = QuickCalls.Answers(shout, PanelSettings.Language);
        if (ready.Length > 0)
        {
            heard = QuickCalls.OrderFor(shout);
        }
        else if (heard == Order.None && question == Question.None && excuse == null && useAi)
        {
            // Whoever was called answers, otherwise the closest
            var who = called.Length == 0 ? 0 : Array.FindIndex(briefings, b => called.Contains(b.Name));
            var answer = await _server.TalkAsync(MatePrompt.Build(briefings[who], PanelSettings.Voices.Expressive, choices[who].Prompt(true)), text, TalkTimeout).ConfigureAwait(false);
            reply = answer is { Ok: true, Text: not null } ? MateReply.Parse(answer.Text) : null;
            if (reply == null)
            {
                AiFailed($"No usable AI answer from a teammate: {answer.Error ?? answer.Text}");
            }
            else
            {
                reply = reply with { Say = choices[who].Resolve(reply.Say, null) };
                if (reply is { Say.Length: 0, Order: Order.None })
                {
                    // Not one of the numbers: anything is better than silence
                    ready = ReadyLines.Of("mate", PanelSettings.Language).GetValueOrDefault(Moment.Repeat) ?? [];
                }
            }
        }

        timing.Mark("line");
        MainThread.Run(() => Finish(() =>
        {
            StopListening();
            RememberInTeam("The player", text);
            if (excuse != null && mates.FirstOrDefault(mate => mate.IsAwake) is { } honest)
            {
                SayAsMate(honest, excuse, EPhraseTrigger.Negative, timing);
                return;
            }

            if (question != Question.None)
            {
                var asked = mates.Where(mate => mate.IsAwake && (called.Length == 0 || called.Contains(mate.Info.Name))).ToArray();
                if (asked.Length > 0)
                {
                    Plugin.Logger.LogInfo($"Asked where: {question}");
                    SayAsMate(asked[0], AnswerWhere(question, asked), EPhraseTrigger.DontKnow, timing, once: true);
                }

                return;
            }

            if (aboutMissions)
            {
                Plugin.Logger.LogInfo("Asked about the missions");
                _missionWatch.Asked();
            }

            Command(mates, called, reply?.Order ?? heard, reply?.Say ?? (aboutMissions ? MissionLines.Say(OpenMissions(), PanelSettings.Language) : null), timing, ready);
        }));
    }

    /// <param name="names">Who it is for; none is everyone.</param>
    /// <param name="ready">Ready-made answers that fit better than the ones for the order.</param>
    private void Command(IReadOnlyList<Mate> mates, IReadOnlyCollection<string> names, Order order, string? say, Timing? timing = null, string[]? ready = null)
    {
        // Some may have died since the player spoke
        var called = mates.Where(mate => mate.IsAwake && (names.Count == 0 || names.Contains(mate.Info.Name))).ToArray();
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
                SayAsMate(medic, MateLines.For(remedy, PanelSettings.Language), EPhraseTrigger.Negative, timing);
                return;
            }

            called = [medic];
        }

        if (MateSquad.IsFormation(order))
        {
            // A formation is for everyone, also for whoever is too far to hear: the others pass it on by radio
            called = [.. called, .. _squad.Listening.Where(mate => called.All(other => other.Info.Id != mate.Info.Id))];
        }

        if (order == Order.Grenade)
        {
            Plugin.Logger.LogInfo($"{order} for {string.Join(", ", called.Select(mate => mate.Info.Name))}");
            // Whoever throws shouts it
            if (!_squad.ThrowOnOrder(called))
            {
                SayAsMate(called[0], MateLines.For(order, PanelSettings.Language), EPhraseTrigger.Negative, timing);
            }

            return;
        }

        if (MateSquad.IsCloseQuarters(order))
        {
            Plugin.Logger.LogInfo($"{order} for {string.Join(", ", called.Select(mate => mate.Info.Name))}");
            if (_squad.CloseQuarters(order, called) is { } problem)
            {
                SayAsMate(called[0], MateLines.For(problem, PanelSettings.Language), EPhraseTrigger.Negative, timing);
                return;
            }

            // Whoever covers or closes the line is the one who says so
            SayAsMate(called.FirstOrDefault(mate => mate.IsRear && order == Order.Rear) ?? called[0], string.IsNullOrEmpty(say) ? MateLines.For(order, PanelSettings.Language) : say,
                EPhraseTrigger.Roger, timing, IsNew(say, !string.IsNullOrEmpty(say)));
            return;
        }

        var drill = order is Order.Drill or Order.Flank or Order.Right or Order.Left;
        IReadOnlyList<Mate> refused = [];
        if (order != Order.None)
        {
            Plugin.Logger.LogInfo($"{order} for {string.Join(", ", called.Select(mate => mate.Info.Name))}");
            refused = _squad.Obey(order, called);
        }

        var isAi = !string.IsNullOrEmpty(say);
        if (drill && _squad.InDrill)
        {
            // Whoever goes around has already said so
            return;
        }

        // Whoever refuses is the one with something to say. Called back, it is the furthest one that the player wants to hear about
        var speaker = refused.FirstOrDefault() ?? ((order is Order.Come or Order.Follow) && !isAi ? called.MaxBy(mate => mate.FromPlayer)! : called[0]);
        if (refused.Count > 0)
        {
            SayAsMate(speaker, Pick(ParleyLines.For(Remark.NotYet, PanelSettings.Language), speaker.Bot), EPhraseTrigger.Negative, timing);
            return;
        }

        if (isAi && (order is Order.Come or Order.Follow or Order.Help) && speaker.FromPlayer > MateLines.Near && MateLines.ClaimsToBeThere(say!))
        {
            Plugin.Logger.LogInfo($"{speaker.Info.Name} would have said \"{say}\" from {speaker.FromPlayer:0} m away");
            (say, isAi) = (null, false);
        }

        // Under orders not to shoot, what they say about a contact is that
        var fits = ready is { Length: > 0 } && !(order == Order.Contact && speaker.HoldsFire);
        SayAsMate(speaker, isAi ? say : fits ? Pick(ready!, speaker.Bot) : MateLines.For(order, PanelSettings.Language, speaker.FromPlayer, speaker.HoldsFire), order switch
        {
            Order.Go => EPhraseTrigger.Going,
            Order.None => EPhraseTrigger.DontKnow,
            _ => EPhraseTrigger.Roger,
        }, timing, IsNew(say, isAi));
    }

    /// <summary>Aloud when the player can hear them, by radio from farther away, whichever way they were called.</summary>
    /// <param name="once">True for words that are not ready-made: nobody will say them again.</param>
    /// <param name="turn">False when their eyes are needed elsewhere.</param>
    private void SayAsMate(Mate mate, string? text, EPhraseTrigger bark, Timing? timing = null, bool once = false, bool turn = true)
    {
        if (!string.IsNullOrEmpty(text))
        {
            var words = Delivery.Strip(text);
            Subtitles.Mate(mate.Info.Label, words);
            Hud.Sign.Answer(mate.Info.Label, words, Time.unscaledTime);
            RememberInTeam(mate.Info.Name, words);
        }

        // Whoever stands guard keeps their eyes on their side
        if (turn && !mate.Fighting && mate.FromPlayer < 15f && mate.Order != Order.Guard && !mate.OnTask)
        {
            Gaze.Face(mate.Bot, 3f);
        }

        SayAloud(mate.Bot, text, VoiceToPlayer(mate.Bot.GetPlayer), bark, IsOutOfEarshot(mate.Bot), timing, once);
    }

    private bool IsOutOfEarshot(BotOwner bot) => Vector3.Distance(bot.Position, _player.Position) > Plugin.Settings.HearingRange.Value;

    /// <summary>One shout is enough for everyone.</summary>
    private void ShoutGrenade(Mate mate)
    {
        if (Time.time >= _nextGrenade)
        {
            _nextGrenade = Time.time + 4f;
            SayAsMate(mate, MateLines.Grenade(PanelSettings.Language), EPhraseTrigger.OnEnemyGrenade);
        }
    }

    private void SayFallen(Mate witness, string who) => SayAsMate(witness, MateLines.Fallen(who, PanelSettings.Language), EPhraseTrigger.OnFriendlyDown);

    private void ShoutDrill(Mate mate, DrillCall call, bool right) =>
        SayAsMate(mate, MateLines.For(call, right, PanelSettings.Language), call == DrillCall.Flank ? EPhraseTrigger.Going : EPhraseTrigger.OnGrenade);

    private void SayAboutRoom(Mate mate, RoomCall call) => SayAsMate(mate, MateLines.For(call, PanelSettings.Language), call switch
    {
        RoomCall.Contact or RoomCall.Someone => EPhraseTrigger.OnFirstContact,
        RoomCall.Clear => EPhraseTrigger.Clear,
        RoomCall.Ready => EPhraseTrigger.OnPosition,
        RoomCall.Going => EPhraseTrigger.Going,
        RoomCall.Come => EPhraseTrigger.Roger,
        _ => EPhraseTrigger.Negative,
    });

    private void Finished(Mate mate, Order order)
    {
        if (order == Order.Heal)
        {
            SayAsMate(mate, MateLines.Treated(PanelSettings.Language), EPhraseTrigger.Roger);
            return;
        }

        if (order == Order.Come)
        {
            Plugin.Logger.LogInfo($"{mate.Info.Name} has come to the player");
            // They arrive one after the other, and one voice is enough
            if (Time.time >= _nextArrival)
            {
                _nextArrival = Time.time + 8f;
                SayAsMate(mate, MateLines.Here(PanelSettings.Language), EPhraseTrigger.OnPosition);
            }

            return;
        }

        var lines = Phrases.For(nameof(EPhraseTrigger.OnPosition), PanelSettings.Language);
        SayAsMate(mate, lines.Length == 0 ? null : lines[Random.Shared.Next(lines.Length)], EPhraseTrigger.OnPosition);
    }

    private bool IsLookedAt(BotOwner bot) => Vector3.Angle(_player.LookDirection, bot.Position - _player.Position) < 15f;

    // ---- Deciding ----

    /// <summary>What someone has decided about the player's words, before finding theirs.</summary>
    private sealed record Verdict(BotOwner Scav, Intent Intent, Outcome Outcome, Situation Situation, Offer Offer, int Gift);

    private void Answer(BotOwner? scav, Intent intent, AiReply? reply, Offer? offer = null, Timing? timing = null)
    {
        if (scav != null && !scav.IsDead && Decide(scav, intent, reply, offer) is { } verdict)
        {
            Deliver(verdict, reply?.For(verdict.Outcome), timing);
        }
        else
        {
            StopListening();
        }
    }

    /// <summary>Null when they have just answered and won't again so soon.</summary>
    private Verdict? Decide(BotOwner scav, Intent intent, AiReply? reply, Offer? offer)
    {
        var group = GroupOf(scav);
        var situation = Look(scav, reply?.Persuasion ?? 0f);
        MaybeWish(scav, ref situation);
        offer ??= OfferOf(scav, situation);
        if (intent == Intent.Trade && !group.IsHostile)
        {
            // Among people at peace a trade is about what they can spare
            intent = Intent.Gift;
        }

        if (intent == Intent.None)
        {
            return new Verdict(scav, intent, Outcome.Chat, situation, offer, 0);
        }

        if (Time.time < group.NextAnswer)
        {
            return null;
        }

        group.NextAnswer = Time.time + AnswerPause;
        var roll = Random.Shared.NextSingle();
        // Whoever already agreed to a truce doesn't change their mind when asked again
        var outcome = intent == Intent.Peace && group.Truce ? Outcome.Agreed
            // Even the kindest can't give what they don't have
            : intent == Intent.Gift && offer.Things.Length == 0 ? Outcome.Refused
            : Odds.Judge(intent, situation, roll);
        if (outcome == Outcome.Refused && group.Demand != null && intent != Intent.Insult)
        {
            // They have already said what they want: more words don't make them forget it
            outcome = Outcome.Conditional;
        }

        if (intent == Intent.Trade)
        {
            if (outcome != Outcome.Refused && WishFromOffer(group) is { } offered)
            {
                group.Wish = offered;
                group.HasWished = true;
                outcome = Outcome.Conditional;
            }
            else if (outcome != Outcome.Refused)
            {
                Plugin.Logger.LogInfo("The player offers something, but carries neither a backpack nor a second weapon: only peace");
                intent = Intent.Peace;
            }
        }

        if (group.Wish is { } wish && intent is Intent.Peace or Intent.Leave)
        {
            outcome = Odds.WithWish(intent, outcome, situation, wish.Asked, roll);
        }

        Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname}: {intent}, chance {Odds.Of(intent, situation):P0}, {outcome}{(situation.WeaponDown ? ", weapon down" : "")}{(situation.InFight ? ", in the fight" : "")}");
        return new Verdict(scav, intent, outcome, situation, offer, reply?.Gift ?? 0);
    }

    private void Deliver(Verdict verdict, string? line, Timing? timing)
    {
        var (scav, intent, outcome, situation, offer, gift) = verdict;
        if (scav == null || scav.IsDead)
        {
            StopListening();
            return;
        }

        var group = GroupOf(scav);
        group.Speaker = scav.ProfileId;
        group.HasSpoken = true;
        group.NextTaunt = Time.time + 15f;
        // As it is now: the shots may have begun, or ended, while they were thinking
        var inFight = IsInFight(group);
        group.Grace = inFight ? TimeToStop : group.IsStopping ? group.Grace : 0f;
        var wish = outcome == Outcome.Conditional && situation.WeaponDown ? group.Wish : null;
        if (outcome == Outcome.Conditional && (wish != null) != (group.Wish is { InPrompt: true }))
        {
            // The weapon went up or down while they were thinking: the AI's line asks for the wrong thing
            line = null;
        }

        var isAi = !string.IsNullOrEmpty(line);
        if (!isAi)
        {
            line = outcome switch
            {
                Outcome.Chat => ReadyLines.Of(CharacterOf(scav.GetPlayer), PanelSettings.Language).GetValueOrDefault(Moment.Unclear) is { } unclear ? Pick(unclear, scav) : null,
                Outcome.Conditional => Pick(ParleyLines.For(wish == null ? Remark.Demand : RemarkOf(wish), PanelSettings.Language), scav),
                _ => Lines.For(intent, outcome == Outcome.Agreed),
            };
        }

        Remember(scav, "You", line);
        Say(scav, line, outcome == Outcome.Chat ? EPhraseTrigger.MumblePhrase : PhraseFor(intent, outcome == Outcome.Agreed), timing, IsNew(line, isAi));
        if (inFight && outcome is Outcome.Agreed or Outcome.Conditional)
        {
            Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} stops the fight: {intent}");
            group.ExpectBlasts(8f);
            Hud.Sign.Confirm("CESSATE IL FUOCO", $"{scav.Profile.Info.Nickname} e i suoi smettono di sparare.", Time.unscaledTime);
            if (outcome == Outcome.Conditional)
            {
                // What they want takes the place of the sign at once
                Subtitles.Note($"{scav.Profile.Info.Nickname} e i suoi smettono di sparare, ma vogliono qualcosa.");
            }
        }
        else if (inFight)
        {
            // An answer thrown between two bursts
            group.Refusals += outcome == Outcome.Refused ? 1 : 0;
            return;
        }

        switch (outcome)
        {
            case Outcome.Chat:
                if (group is { IsHostile: true, Talking: false, WasBetrayed: false })
                {
                    // Whoever answers is talking, and doesn't shoot in the middle of it
                    BeginTalk(scav);
                }

                EndTurn(scav, group);
                return;
            case Outcome.Conditional when wish != null:
                AskFor(scav, group, wish);
                return;
            case Outcome.Conditional:
                AskToLower(scav, group);
                return;
            case Outcome.Refused:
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
            case Intent.Surrender when _captives.TryGetValue(scav.ProfileId, out var prisoner):
                prisoner.Kneel();
                break;
            case Intent.Surrender:
                Capture(scav, Random.Shared.NextSingle() < Odds.ToComeForward(situation));
                break;
            case Intent.GiveLoot:
            case Intent.Gift when _captives.ContainsKey(scav.ProfileId):
                Capture(scav).GiveLoot();
                break;
            case Intent.Leave when _captives.Remove(scav.ProfileId, out var captive):
                captive.Release();
                _leaving.Add(captive);
                break;
        }

        Settle(scav, intent, situation, offer, gift);
    }

    /// <summary>No agreement yet: they go on talking, or the time for words is over.</summary>
    private void EndTurn(BotOwner scav, ScavGroup group)
    {
        if (group.Talking && !group.UseTurn())
        {
            GiveUp(group, false);
            return;
        }

        if (group is { Talking: false, IsHostile: true, WasBetrayed: false, Refusals: <= 2 })
        {
            // Not a word and a bullet in the same breath
            group.LastWords();
            return;
        }

        group.StopListening();
        MaybeMeddle(scav, 4f);
    }

    /// <param name="comes">With the hands up, to whoever they surrendered to.</param>
    /// <param name="to">The player, if not given.</param>
    private Captive Capture(BotOwner scav, bool comes = false, Player? to = null)
    {
        if (!_captives.TryGetValue(scav.ProfileId, out var captive))
        {
            _talkers.Remove(scav.ProfileId);
            captive = new Captive(scav, to ?? _player, comes);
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
            PlayerAimsAtMe = !_weapon.IsLowered && Vector3.Angle(_weapon.Direction, toScav) < 8f,
            WeaponDown = _weapon.IsHarmless(AngleTo(group)),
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
            Aggressiveness = PanelSettings.Aggressiveness,
            Seen = WhatSees(scav),
            Wants = group.Wish?.Name,
            Greeted = group.Greeted,
            InFight = IsInFight(group),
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

        if (IsInFight(group))
        {
            // They hear the player all the same, and go on shooting while they do
            Plugin.Logger.LogInfo($"{scav.Profile.Info.Nickname} listens without stopping the fight");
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
    /// <param name="onlyStrangers">As if the teammates weren't there.</param>
    private Listener? NearestListener(bool onlyStrangers = false)
    {
        Listener? best = null;
        var bestScore = float.MaxValue;
        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active || bot.BotsGroup == null || KindOf(bot) == null
                || (_squad.Find(bot.ProfileId) is var mate && mate != null && onlyStrangers))
            {
                continue;
            }

            var toBot = bot.Position - _player.Position;
            var talking = _groups.TryGetValue(bot.BotsGroup.Id, out var known) && known.Talking;
            // In a fight they shout to each other through the walls
            var fighting = known is { HasSpoken: true } && IsInFight(known);
            // Also whoever is after the player: "don't shoot" is for them, not for the teammate next door
            // "Allora si spara!": the player answers them, not the teammate in front
            var answered = known != null && known.LastVoice == bot.ProfileId && Time.time - known.LastVoiceAt < TimeToAnswer;
            var shouting = talking || bot.Memory?.GoalEnemy?.Person?.ProfileId == _player.ProfileId;
            // Whoever is in plain view can be shouted at
            var aimedAt = mate == null && IsLookedAt(bot) && toBot.magnitude <= ShoutRange && Sees(bot);
            var reach = Math.Max(talking || answered ? TalkRange : shouting || aimedAt ? ShoutRange : 0f, Plugin.Settings.HearingRange.Value);
            // Walls swallow words, unless they are already talking or it is a teammate
            if (toBot.magnitude > reach || (toBot.magnitude > reach / 2f && !talking && !answered && !fighting && !aimedAt && mate == null && !Sees(bot)))
            {
                continue;
            }

            // Any stranger in front comes before the teammates, who are always around, get in the way and have the radio
            var angle = Vector3.Angle(_player.LookDirection, toBot);
            var score = toBot.magnitude * (1f + angle / 60f)
                + (mate == null ? IsLookedAt(bot) ? 0f : angle < 60f ? 500f : 1500f : IsLookedAt(bot) ? 1000f : 2000f)
                // Whoever is negotiating is in cover, so the player can't look at them
                - (answered && !talking ? 7000f : 0f)
                - (!talking ? 0f : known!.Speaker == bot.ProfileId ? 9000f : 8000f);
            if (score < bestScore)
            {
                (best, bestScore) = (new Listener(bot, mate), score);
            }
        }

        return best;
    }

    /// <summary>The teammates who heard it don't fire first at them: see <see cref="NoFirstShot"/>.</summary>
    private void HoldBack(BotOwner stranger, IEnumerable<Mate> mates)
    {
        if (!_disposed && stranger != null && !stranger.IsDead && stranger.BotsGroup != null)
        {
            // Known from now on, so that their shots are watched
            GroupOf(stranger);
            _squad.DontShootFirst(stranger, mates.Where(mate => mate.IsAwake).ToArray());
        }
    }

    /// <summary>A stranger in view, though too far to hear.</summary>
    private BotOwner? StrangerInSight()
    {
        var players = World.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var bot = players[i]?.AIData?.BotOwner;
            if (bot != null && !bot.IsDead && KindOf(bot) != null && _squad.Find(bot.ProfileId) == null
                && Vector3.Distance(bot.Position, _player.Position) <= FarthestLook && Vector3.Angle(_player.LookDirection, bot.Position - _player.Position) < 40f && Sees(bot))
            {
                return bot;
            }
        }

        return null;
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
            known = new ScavGroup(group, _player, id => _squad.Find(id) != null);
            _groups[group.Id] = known;
        }

        return known;
    }

    private void OnKill(IPlayer killer, IPlayer target)
    {
        try
        {
            // Read now: the game takes the dead out of their group right after this event
            if (!_disposed && killer is { IsYourPlayer: true } && target != null && _squad.InfoOf(target.ProfileId) is { } friend)
            {
                MainThread.Run(() =>
                {
                    if (!_disposed)
                    {
                        KilledByPlayer(friend);
                    }
                });
                return;
            }

            var victim = killer != null && (killer.IsYourPlayer || _squad.Find(killer.ProfileId) != null) ? target?.AIData?.BotOwner : null;
            if (_disposed || victim == null || victim.BotsGroup == null || KindOf(victim) == null || _squad.Find(victim.ProfileId) != null)
            {
                return;
            }

            var group = GroupOf(victim);
            var before = group.IsFromBefore(victim.GetPlayer);
            // The player had nothing to do with it
            var slip = _slip?.Target.ProfileId == victim.ProfileId;
            MainThread.Run(() =>
            {
                if (!_disposed)
                {
                    group.FriendsKilled++;
                    if (slip && group.Truce && group.Members.All(bot => _captives.ContainsKey(bot.ProfileId)))
                    {
                        // The others are on their knees too
                        group.Overlook();
                    }
                    else if (group.HoldsFire && !before)
                    {
                        Betrayed(group, slip ? "a teammate killed one who had surrendered" : "the player or a teammate killed one of them", group.Truce && !slip);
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
        foreach (var bot in group.Members.ToArray())
        {
            if (_captives.Remove(bot.ProfileId, out var captive))
            {
                captive.Release();
                _leaving.Add(captive);
                if (!captive.IsGone)
                {
                    // Nothing to fight with: they run for their life
                    Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname}, who had surrendered, runs away holding {Kit.InHands(bot.GetPlayer)}");
                    var runner = new Talker(bot, _player, true);
                    runner.Part(true);
                    _talkers[bot.ProfileId] = runner;
                }
            }
        }
    }

    // ---- Speaking ----

    /// <param name="once">True for words that are not ready-made: nobody will say them again.</param>
    private void Say(BotOwner scav, string? text, EPhraseTrigger bark, Timing? timing = null, bool once = false)
    {
        if (!string.IsNullOrEmpty(text))
        {
            var words = Delivery.Strip(text);
            Subtitles.Scav(scav.Profile.Info.Nickname, words);
            Hud.Sign.Answer(scav.Profile.Info.Nickname, words, Time.unscaledTime);
        }

        if (scav.BotsGroup != null)
        {
            var group = GroupOf(scav);
            (group.LastVoice, group.LastVoiceAt) = (scav.ProfileId, Time.time);
        }

        Attend(scav, 5f);
        SayAloud(scav, text, VoiceToPlayer(scav.GetPlayer), bark, false, timing, once);
    }

    /// <summary>How they speak to the player: in the player's language, with their own accent.</summary>
    private VoiceOf? VoiceToPlayer(Player who)
    {
        var person = NumberOf(who.ProfileId);
        var mate = _squad.Find(who.ProfileId);
        return PanelSettings.Voices.ToPlayer(OriginOf(who), PanelSettings.Language, person, mate?.Info.Voice) is { } voice
            ? new VoiceOf(voice, PanelSettings.Language, mate == null ? PanelSettings.Voices.PitchFor(person) : 1f, mate == null ? CharacterOf(who) : "mate")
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
        return PanelSettings.Voices.ByThemselves(OriginOf(who), person, mate?.Info.Voice, PanelSettings.Language) is var (voice, language)
            ? new VoiceOf(voice, language, mate == null ? PanelSettings.Voices.PitchFor(person) : 1f, mate == null ? CharacterOf(who) : "mate")
            : null;
    }

    /// <summary>
    /// While someone talks with the player, or is at peace with them, nobody of their group says anything else, neither in the
    /// game's voice nor in ours. Teammates keep quiet too while the player speaks or listens. A fight with others is another matter.
    /// </summary>
    private bool MayShout(Player who, string trigger)
    {
        var id = who.ProfileId;
        if (who.AIData?.BotOwner is not { } bot || Phrases.IsPain(trigger) || (_barked.TryGetValue(id, out var asked) && Time.time - asked < 1f))
        {
            return true;
        }

        if (_squad.Find(id) is { } mate)
        {
            return _squad.MayShout(who, trigger) && (mate.Fighting || !(_waiting || _holding || _groups.Values.Any(group => group.Talking)));
        }

        var inTalk = _talkers.ContainsKey(id) || (bot.BotsGroup != null && _groups.TryGetValue(bot.BotsGroup.Id, out var known) && known.HoldsFire);
        return !inTalk || (bot.Memory?.GoalEnemy is { IsVisible: true, Person: { } enemy } && enemy.ProfileId != _player.ProfileId && _squad.Find(enemy.ProfileId) == null);
    }

    private static string CharacterOf(Player who) =>
        who.AIData?.BotOwner is { } bot ? Characters.VoiceRole(RoleOf(bot))
        : who.Side == EPlayerSide.Bear ? "pmcBEAR"
        : who.Side == EPlayerSide.Usec ? "pmcUSEC"
        : "assault";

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
    /// <param name="once">True for words that nobody will say again: the others are kept, and paid only once.</param>
    private void SayAloud(BotOwner bot, string? text, VoiceOf? voice, EPhraseTrigger bark, bool byRadio, Timing? timing = null, bool once = false)
    {
        _lastTalked[bot.ProfileId] = Time.time;
        Heard(text);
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
        var spoken = PanelSettings.Voices.Phrase(voice.Value, text, ParleyLines.StyleOf(text) ?? Phrases.StyleOf(bark.ToString()));
        var isRecorded = _bank.Has(spoken);
        Plugin.Logger.LogInfo($"Voice: {(isRecorded ? "from the recordings" : once ? "new, this time only" : "new, recorded for the next times")}, {bot.Profile.Info.Nickname}, {text.Length} characters");
        if (isRecorded)
        {
            _bank.Tally.Reused();
            SpeakReady(bot, spoken, voice.Value.Pitch, byRadio, false, () => _sentences[bot.ProfileId] == sentence, timing);
        }
        else
        {
            _bank.Tally.New(!once);
            Speak(bot, bot.ProfileId, sentence, spoken, voice.Value.Pitch, bark, byRadio, timing, !once);
        }
    }

    private async void Speak(BotOwner bot, string id, int sentence, Spoken spoken, float pitch, EPhraseTrigger bark, bool byRadio, Timing? timing, bool keep)
    {
        _speaking++;
        // Only for the main thread
        ScavVoice? voiced = null;
        // Only for the thread that reads the voice
        RadioEffect? radio = null;
        var whole = new List<short>();
        var rate = 0;
        // An actor takes breaths and pauses
        var longest = MathF.Max(12f, spoken.Text.Length * 0.3f);
        // Too late if they have died or already said something else
        bool IsCurrent() => !_disposed && bot != null && !bot.IsDead && _sentences[id] == sentence;
        void Hand(PcmSound piece, MouthTrack? track) => MainThread.Run(() =>
        {
            if (!IsCurrent())
            {
                return;
            }

            if (voiced == null)
            {
                voiced = new ScavVoice(bot.GetPlayer, piece.SampleRate, longest, pitch, byRadio, true, engine: piece.Engine);
                voiced.Add(piece, track);
                Play(id, voiced);
                timing?.Mark("sound");
                if (timing != null)
                {
                    Plugin.Logger.LogInfo(timing.ToString());
                }
            }
            else
            {
                voiced.Add(piece, track);
            }
        });

        string? error;
        try
        {
            error = await _server.SpeakAsync(spoken, piece =>
            {
                timing?.Mark("voice");
                whole.AddRange(piece.Samples);
                // Another engine took over: kept on disk, it would go on sounding like that for ever
                keep &= piece.Engine == spoken.Engine;
                rate = piece.SampleRate;
                if (byRadio)
                {
                    radio ??= new RadioEffect(piece.SampleRate, Random.Shared);
                    Hand(piece with { Samples = radio.Add(piece.Samples) }, null);
                }
                else
                {
                    Hand(piece, new MouthTrack([.. whole], piece.SampleRate));
                }
            }, SpeakTimeout).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
            error = "Una battuta non è riuscita. I dettagli sono nel log.";
        }

        MainThread.Run(() =>
        {
            _speaking--;
            if (keep && error == null && rate > 0)
            {
                _bank.Keep(spoken, [.. whole], rate);
            }

            if (voiced != null)
            {
                if (radio != null)
                {
                    voiced.Add(new PcmSound(radio.End(), voiced.SampleRate), null);
                }

                voiced.Complete();
                if (error != null)
                {
                    Plugin.Logger.LogWarning($"A sentence was cut short: {error}");
                }
            }
            else if (IsCurrent())
            {
                ServerProblem(() => NoVoice(error ?? "Il server non ha dato la voce."));
                Bark(bot, bark);
            }
        });
    }

    /// <summary>A sentence that was made in advance.</summary>
    private async void SpeakReady(BotOwner bot, Spoken spoken, float pitch, bool byRadio, bool isFiller, Func<bool> isCurrent, Timing? timing)
    {
        try
        {
            var sound = PcmSound.Decode(await File.ReadAllBytesAsync(_bank.PathOf(spoken)).ConfigureAwait(false));
            if (sound == null)
            {
                return;
            }

            sound = sound with { Engine = spoken.Engine };
            sound = byRadio ? RadioEffect.Apply(sound, Random.Shared) : sound;
            var track = byRadio ? null : new MouthTrack(sound.Samples, sound.SampleRate);
            MainThread.Run(() =>
            {
                if (!_disposed && bot != null && !bot.IsDead && isCurrent())
                {
                    PlayWhole(bot.GetPlayer, sound, track, pitch, byRadio, true, isFiller);
                    timing?.Mark("sound");
                    if (timing != null)
                    {
                        Plugin.Logger.LogInfo(timing.ToString());
                    }
                }
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
    }

    // ---- Filling the wait ----

    private void WantFillers(BotOwner bot)
    {
        if (VoiceToPlayer(bot.GetPlayer) is { } voice)
        {
            foreach (var text in ParleyLines.Quick(PanelSettings.Language, PanelSettings.Voices.AreOnline))
            {
                _bank.Want(PanelSettings.Voices.Phrase(voice, text, ParleyLines.StyleOf(text)));
            }
        }
    }

    private readonly Fillers _fillers = new();

    /// <summary>"Listen..." while the answer is on its way.</summary>
    private void Fill(int exchange, BotOwner? bot)
    {
        bool IsWaiting() => exchange == _exchange && (_waiting || (_speaking > 0 && !_voices.ContainsKey(bot!.ProfileId)));
        if (bot == null || bot.IsDead || !Plugin.Settings.Voices.Value || !IsWaiting() || VoiceToPlayer(bot.GetPlayer) is not { } voice)
        {
            return;
        }

        Spoken PhraseOf(string text) => PanelSettings.Voices.Phrase(voice, text, ParleyLines.StyleOf(text));
        var all = ParleyLines.For(Remark.Thinking, PanelSettings.Language);
        // One more at each wait: they are paid once, and only for whoever the player talks with
        if (all.FirstOrDefault(text => !_bank.Has(PhraseOf(text))) is { } missing)
        {
            _bank.Want(PhraseOf(missing));
        }

        if (_fillers.Next(bot.ProfileId, all.Where(text => _bank.Has(PhraseOf(text))), Time.time, Random.Shared) is { } filler)
        {
            Plugin.Logger.LogInfo($"{bot.Profile.Info.Nickname} fills the wait: {filler}");
            SpeakReady(bot, PhraseOf(filler), voice.Pitch, IsOutOfEarshot(bot), true, IsWaiting, null);
        }
    }

    /// <summary>In a conversation with the player: nothing else comes out of their mouth.</summary>
    private bool IsTalking(Player who)
    {
        var id = who.ProfileId;
        return (_voices.TryGetValue(id, out var voice) && voice.IsAnswer)
            || (_lastTalked.TryGetValue(id, out var last) && Time.time - last < 6f)
            || (who.AIData?.BotOwner is { BotsGroup: not null } bot && _groups.TryGetValue(bot.BotsGroup.Id, out var group) && group.Talking && group.Speaker == id);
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

    private void PlayWhole(Player who, PcmSound sound, MouthTrack? track, float pitch, bool byRadio, bool isAnswer, bool isFiller = false, Loudness? loudness = null)
    {
        var voice = new ScavVoice(who, sound.SampleRate, sound.Samples.Length / (float)sound.SampleRate, pitch, byRadio, isAnswer, isFiller, loudness, sound.Engine);
        voice.Add(sound, track);
        voice.Complete();
        Play(who.ProfileId, voice);
    }

    private void Play(string id, ScavVoice voice)
    {
        if (_next.Remove(id, out var waiting))
        {
            waiting.Dispose();
        }

        if (_voices.TryGetValue(id, out var before))
        {
            if (before.IsFiller && !voice.IsFiller)
            {
                // It lasts an instant: cutting it would sound broken
                _next[id] = voice;
                return;
            }

            before.Dispose();
        }

        _voices[id] = voice;
        voice.Start();
    }

    private void FollowVoices()
    {
        foreach (var (id, voice) in _voices.ToArray())
        {
            if (!voice.Tick())
            {
                _voices.Remove(id);
                voice.Dispose();
                if (_next.Remove(id, out var next))
                {
                    _voices[id] = next;
                    next.Start();
                }
            }
        }
    }

    private void Bark(BotOwner scav, EPhraseTrigger bark)
    {
        // This one is wanted: see MayShout
        _barked[scav.ProfileId] = Time.time;
        scav.GetPlayer.Say(bark, true, 0f, 0, 100, false, ETagFilter.None);
    }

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
