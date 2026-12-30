using System.Globalization;
using System.Text.Json;
using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using UnityEngine;

namespace Pobratym.Client;

/// <summary>As in the server's team library.</summary>
internal enum MapRule { Full, NoPositions, None }

/// <summary>The settings that the player changes in the control panel. The server passes them on, also during a raid.</summary>
internal static class PanelSettings
{
    private const float Pause = 5f;
    private static readonly ServerLink Server = new();
    private static RaidSettings _latest = new("K", "J", true);
    private static float _next;
    private static bool _asking;
    private static int _changing;
    private static string? _fingerprint;
    private static List<Action> _whenFresh = [];

    public static KeyCode RadioKey { get; private set; } = KeyCode.K;
    public static KeyCode TalkKey { get; private set; } = KeyCode.J;
    public static KeyCode MenuKey { get; private set; } = KeyCode.F8;
    public static KeyCode MapKey { get; private set; } = KeyCode.M;
    /// <summary>Lowers the weapon to show that the player means no harm.</summary>
    public static KeyCode LowerKey { get; private set; } = KeyCode.U;
    /// <summary>Saves the weapon in the player's hands among the builds of the panel.</summary>
    public static KeyCode CopyWeaponKey { get; private set; } = KeyCode.F9;

    /// <summary>Null until the server has been asked for the first time.</summary>
    public static bool? ServerAnswers { get; private set; }

    /// <summary>False when the AI has no key.</summary>
    public static bool AiReady => _latest.AiReady;
    /// <summary>False while the player has turned Pobratym off to free memory, which can happen during a raid.</summary>
    public static bool Enabled => _latest.Enabled;
    public static bool Subtitles => _latest.Subtitles;
    /// <summary>0 for those who talk first, 100 for those who shoot on sight.</summary>
    public static int Aggressiveness => Math.Clamp(_latest.Aggressiveness, 0, 100);
    /// <summary>What the level of difficulty lets the player see on the map.</summary>
    public static MapRule Map => Enum.TryParse<MapRule>(_latest.Map, out var map) ? map : MapRule.Full;
    /// <summary>The name of the level of difficulty. Empty if the server doesn't say.</summary>
    public static string Level => _latest.Level ?? "";
    /// <summary>How much the recorded lines take the place of new ones, which cost money.</summary>
    public static Thrift Thrift => (Thrift)Math.Clamp(_latest.SavedLines, 0, 2);
    /// <summary>The seconds left before a stranger loses patience, on screen. Otherwise only their voice tells.</summary>
    public static bool Countdown => _latest.Countdown;
    /// <summary>Who each teammate is, above the head of the ones the player looks at.</summary>
    public static bool MateNames => _latest.MateNames;
    /// <summary>Who the player wants to meet in raid.</summary>
    public static Pobratym.Team.Population Spawns => _latest.Spawns ?? new();
    public static bool MuteGameVoices => _latest.MuteGameVoices;

    /// <summary>The one the player speaks and wants to hear: two letters.</summary>
    public static string Language { get; private set; } = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName;

    public static Voices Voices { get; private set; } = Voices.None;

    /// <summary>Changes every time that the voices do.</summary>
    public static int VoicesVersion { get; private set; }

    /// <summary>
    /// Runs the action after asking the server again. When a request fails, Pobratym may have just been turned off:
    /// this way nobody is told about an error that isn't one.
    /// </summary>
    public static void WhenFresh(Action action)
    {
        _whenFresh.Add(action);
        _next = 0f;
    }

    /// <summary>From the menu in raid: it shows at once, and the server keeps it.</summary>
    public static async void Change(SettingsChange change)
    {
        _latest = _latest with
        {
            MuteGameVoices = change.MuteGameVoices ?? _latest.MuteGameVoices,
            Subtitles = change.Subtitles ?? _latest.Subtitles,
            Enabled = change.Enabled ?? _latest.Enabled,
            Aggressiveness = change.Aggressiveness ?? _latest.Aggressiveness,
            Level = change.Aggressiveness is { } level && level != _latest.Aggressiveness ? "Personalizzato" : _latest.Level,
        };
        _changing++;
        var reply = await Server.ChangeSettingsAsync(change, TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        MainThread.Run(() =>
        {
            _changing--;
            // The truth is what the server has now
            WhenFresh(() => { });
            if (!reply.Ok)
            {
                Overlay.Hud.Sign.Fail(reply.Error ?? "Il server non ha salvato l'impostazione.", Time.unscaledTime);
            }
        });
    }

    public static void Tick()
    {
        if (_asking || Time.unscaledTime < _next)
        {
            return;
        }

        _asking = true;
        var waiting = _whenFresh;
        _whenFresh = [];
        Ask(waiting);
    }

    private static async void Ask(List<Action> waiting)
    {
        var settings = await Server.SettingsAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
        var voices = await Server.VoicesAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
        var fingerprint = JsonSerializer.Serialize(new { voices?.Voices, voices?.Engine, voices?.Expressive, voices?.Accent });
        MainThread.Run(() =>
        {
            _asking = false;
            ServerAnswers = settings != null;
            // Someone may have asked for a newer answer meanwhile
            _next = _whenFresh.Count > 0 ? 0f : Time.unscaledTime + Pause;
            if (voices is { Language.Length: > 0, Voices: not null })
            {
                Language = voices.Language.ToLowerInvariant();
                if (fingerprint != _fingerprint)
                {
                    _fingerprint = fingerprint;
                    Voices = new Voices(voices.Voices, voices.Engine, voices.Expressive, voices.Accent);
                    VoicesVersion++;
                    Plugin.Logger.LogInfo($"{voices.Voices.Count(voice => voice.Ready)} voices ready out of {voices.Voices.Length}; the player speaks {Language}; engine {voices.Engine ?? "local"}{(voices.Expressive ? ", expressive" : "")}");
                }
            }

            // No answer: keep the last ones
            // An answer from before a change just made here would undo it for a moment
            if (settings != null && settings != _latest && _changing == 0)
            {
                Use(settings);
            }

            waiting.ForEach(action => action());
        });
    }

    private static void Use(RaidSettings settings)
    {
        if (settings.Enabled != _latest.Enabled)
        {
            Plugin.Logger.LogInfo(settings.Enabled ? "Pobratym is on again" : "Pobratym has been turned off from the panel");
        }

        _latest = settings;
        RadioKey = Read(settings.RadioKey);
        TalkKey = Read(settings.TalkKey);
        MenuKey = Read(settings.MenuKey);
        LowerKey = Read(settings.LowerKey);
        MapKey = Read(settings.MapKey);
        CopyWeaponKey = Read(settings.CopyWeaponKey);
        Plugin.Logger.LogInfo($"Keys from the panel: radio {RadioKey}, aloud {TalkKey}, map {MapKey}, copy weapon {CopyWeaponKey}; game voices {(MuteGameVoices ? "replaced" : "kept")}; level {Level}, aggressiveness {Aggressiveness}, map {Map}, names above teammates {(MateNames ? "on" : "off")}");
    }

    /// <summary>The start message, which without the AI's key is all about that.</summary>
    public static void Greet(string title, string text)
    {
        if (Enabled && ServerAnswers != false && !AiReady)
        {
            Plugin.Logger.LogWarning("The AI's key is missing: nobody can answer");
            Hud.Sign.Alert("MANCA LA CHIAVE DELL'AI", "Compagni e NPC non possono risponderti.", "Aggiungila dal pannello, pagina Intelligenza artificiale.", Time.unscaledTime);
        }
        else
        {
            Hud.Sign.Tell(title, text, Troubles(), Time.unscaledTime);
        }
    }

    /// <summary>What the player should know before speaking. Empty when all is well.</summary>
    public static string Troubles() =>
        !Enabled ? ""
        : ServerAnswers == false ? "Il server non risponde."
        : !AiReady ? "Manca la chiave dell'AI: aggiungila dal pannello."
        : !Voices.AnyReady ? "Mancano le voci: scaricale dal pannello."
        : "";

    private static KeyCode Read(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return KeyCode.None;
        }

        if (Enum.TryParse<KeyCode>(name.Trim(), true, out var key) && Enum.IsDefined(key))
        {
            return key;
        }

        Plugin.Logger.LogWarning($"Unknown key in the panel settings: {name}");
        return KeyCode.None;
    }
}
