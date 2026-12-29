using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using Pobratym.Client.Raid;
using Pobratym.Client.Talks;
using Pobratym.Client.Voice;
using UnityEngine;

namespace Pobratym.Client;

[BepInPlugin("com.wezyit.pobratym", "Pobratym", "0.1.0")]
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
    }
}

/// <summary>Forwards the game's frames to the current raid. The plugin patches no game method.</summary>
public sealed class Runner(IntPtr pointer) : MonoBehaviour(pointer)
{
    private static RaidSession? _raid;
    private static float _nextError;
    private static int _bankVersion;
    private static readonly ServerLink Server = new();
    private static readonly PhraseBank Bank = new(
        Path.Combine(BepInEx.Paths.CachePath, "Pobratym"),
        phrase => Server.SpeakWavAsync(phrase.Text, phrase.Language, phrase.Voice, TimeSpan.FromSeconds(30)),
        MainThread.Run);

    private static Settings Settings => Plugin.Settings;

    private void Update()
    {
        try
        {
            PanelSettings.Tick();
            FollowRaid();
            MainThread.RunWaiting();
            _raid?.Tick();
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

    /// <summary>The menu is the time to make voices; in a raid only what somebody has just needed, and never while an answer is on its way.</summary>
    [HideFromIl2Cpp]
    private static void PrepareVoices()
    {
        if (!PanelSettings.MuteGameVoices || !Settings.Voices.Value)
        {
            return;
        }

        if (_bankVersion != PanelSettings.VoicesVersion)
        {
            _bankVersion = PanelSettings.VoicesVersion;
            // One language after the other, so the server doesn't switch between them at each sentence
            Bank.WantLater(PanelSettings.Voices.Usual().GroupBy(who => who.Language).SelectMany(group =>
                Phrases.Essential(group.Key).SelectMany(text => group.Select(who => new Spoken(who.Voice, who.Language, text)))));
        }

        if (_raid is not { IsBusy: true })
        {
            Bank.Tick(Time.unscaledTime, _raid != null, _raid == null ? 0.5f : 5f);
        }
    }

    private void OnApplicationQuit() => _raid?.Dispose();
}
