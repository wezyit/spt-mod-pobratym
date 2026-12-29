using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using Pobratym.Client.Raid;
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

    private void Update()
    {
        try
        {
            FollowRaid();
            MainThread.RunWaiting();
            _raid?.Tick();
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
            _raid = new RaidSession(world!, player!);
        }
    }

    private void OnApplicationQuit() => _raid?.Dispose();
}
