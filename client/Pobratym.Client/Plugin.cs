using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using Pobratym.Client.Overlay;
using Pobratym.Client.Raid;
using Pobratym.Client.Talks;
using Pobratym.Client.Voice;
using UnityEngine;

namespace Pobratym.Client;

[BepInDependency(Team.Minds.BigBrain, BepInDependency.DependencyFlags.SoftDependency)]
[BepInPlugin("com.wezyit.pobratym", "Pobratym", "0.31.0")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static Settings Settings { get; private set; } = null!;

    public override void Load()
    {
        Logger = Log;
        Settings = new Settings(Config);
        ClassInjector.RegisterTypeInIl2Cpp<Runner>();
        AddComponent<Runner>();
        Team.Minds.Connect();
        Strangers.Begin();
    }
}

/// <summary>Forwards the game's frames to the current raid. The only patches of the plugin are in <see cref="Team.Loyalty"/>.</summary>
public sealed class Runner(IntPtr pointer) : MonoBehaviour(pointer)
{
    private static RaidSession? _raid;
    private static float _nextError;
    private static int _bankVersion;
    private static bool _greeted;
    private static readonly ServerLink Server = new();
    private static readonly PhraseBank Bank = new(
        Path.Combine(BepInEx.Paths.CachePath, "Pobratym"),
        phrase => Server.SpeakWavAsync(phrase, TimeSpan.FromSeconds(30), true),
        MainThread.Run);

    private static Settings Settings => Plugin.Settings;

    private void Update()
    {
        try
        {
            PanelSettings.Tick();
            FollowRaid();
            MainThread.RunWaiting();
            Greet();
            _raid?.Tick();
            Menu.Dressing.Tick(Server, _raid != null);
            WeaponCopy.Tick();
            Hud.Tick();
            PrepareVoices();
        }
        catch (Exception e)
        {
            // One broken frame must not stop the mod, nor fill the log
            if (Time.unscaledTime >= _nextError)
            {
                _nextError = Time.unscaledTime + 5f;
                Plugin.Logger.LogError(e);
            }
        }
    }

    [HideFromIl2Cpp]
    private static void FollowRaid()
    {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        var player = world == null ? null : world.MainPlayer;
        var playing = player != null && world!.TryCast<HideoutGameWorld>() == null && player.HealthController is { IsAlive: true };
        if (_raid != null && (!playing || _raid.World.Pointer != world!.Pointer))
        {
            _raid.Dispose();
            _raid = null;
        }

        if (_raid == null && playing && Singleton<IBotGame>.Instantiated)
        {
            _raid = new RaidSession(world!, player!, Bank);
        }
    }

    /// <summary>Tells once that the plugin is alive, and whether the server is: otherwise a mod that didn't start looks like a quiet one.</summary>
    [HideFromIl2Cpp]
    private static void Greet()
    {
        if (_greeted || !Hud.Works || PanelSettings.ServerAnswers is not { } answers)
        {
            return;
        }

        // The game connects to the server a while after the plugin starts
        if (!answers && Time.unscaledTime < 90f)
        {
            return;
        }

        _greeted = true;
        if (answers)
        {
            PanelSettings.Greet("POBRATYM", PanelSettings.Enabled ? "Attivo." : "Spento. Si riaccende dalla sua icona o dal menu in raid.");
        }
        else
        {
            Hud.Sign.Fail("Il server non risponde: voci e risposte non funzioneranno.", Time.unscaledTime);
        }

        Hud.Sign.Welcome();
    }

    /// <summary>The menu is the time to make voices; in a raid only what somebody has just needed, and never while an answer is on its way.</summary>
    [HideFromIl2Cpp]
    private static void PrepareVoices()
    {
        if (!Settings.Voices.Value)
        {
            return;
        }

        if (_bankVersion != PanelSettings.VoicesVersion)
        {
            _bankVersion = PanelSettings.VoicesVersion;
            // One language after the other, so the server doesn't switch between them at each sentence
            var voices = PanelSettings.Voices;
            var usual = voices.Usual().ToArray();
            // What fills the silence of a talk comes before the shouts: without it every answer starts later
            var talks = ParleyLines.Quick(PanelSettings.Language, voices.AreOnline).SelectMany(text =>
                usual.Select(who => voices.Phrase(who with { Language = PanelSettings.Language }, text, ParleyLines.StyleOf(text))));
            var shouts = usual.GroupBy(who => who.Language).SelectMany(group =>
                group.SelectMany(who => Phrases.Essential(group.Key, voices.AreOnline, who.Character).Select((line, i) => (Turn: i, Phrase: voices.Phrase(who, line.Text, line.Style))))
                    .OrderBy(one => one.Turn).Select(one => one.Phrase));
            Bank.WantLater(PanelSettings.MuteGameVoices ? talks.Concat(shouts) : talks);
        }

        if (_raid is not { IsBusy: true })
        {
            Bank.Tick(Time.unscaledTime, _raid != null, _raid == null ? 0.5f : 5f);
        }
    }

    private void OnApplicationQuit() => _raid?.Dispose();
}
