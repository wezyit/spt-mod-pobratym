using System.Runtime.CompilerServices;
using BepInEx.Unity.IL2CPP;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>
/// With BigBrain installed, the player's orders become part of the teammates' brain: while they carry one out, the game's
/// own logic waits, instead of walking them somewhere else. Without it, <see cref="Reins"/> makes that logic wait.
/// </summary>
internal static class Minds
{
    public const string BigBrain = "xyz.drakia.bigbrain";

    /// <summary>
    /// Above the game's and SAIN's fighting and wandering, below running from a grenade or a mine (80).
    /// In a fight our layer steps aside by itself: <see cref="Mate.WantsBody"/>.
    /// </summary>
    private const int Priority = 75;

    private static readonly Dictionary<string, Mate> Mates = [];
    private static readonly HashSet<string> Layered = [];

    private static float _nextError;

    public static bool Connected { get; private set; }

    public static void Connect()
    {
        if (!IL2CPPChainloader.Instance.Plugins.ContainsKey(BigBrain))
        {
            Plugin.Logger.LogInfo("BigBrain is not installed: the game's brain waits while teammates carry out an order");
            return;
        }

        try
        {
            AddLayer();
            Connected = true;
            Plugin.Logger.LogInfo("BigBrain found: orders to teammates go before the game's own logic");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"BigBrain is not the version we know, teammates take orders the simple way: {e}");
        }
    }

    public static void Add(Mate mate) => Mates[mate.Bot.ProfileId] = mate;

    public static void Remove(Mate mate)
    {
        foreach (var (id, _) in Mates.Where(known => known.Value == mate).ToArray())
        {
            Mates.Remove(id);
        }

        Reins.Drop(mate);
    }

    public static void Clear()
    {
        Mates.Clear();
        Layered.Clear();
        Reins.Clear();
    }

    public static Mate? Of(string profileId) => Mates.GetValueOrDefault(profileId);

    /// <summary>Whether BigBrain gave their brain our layer: it doesn't for the kinds of brain we haven't named.</summary>
    public static bool HasLayer(string profileId) => Layered.Contains(profileId);

    public static void LayerMade(string profileId) => Layered.Add(profileId);

    /// <summary>An error from code that the game runs all the time. Not in <see cref="OrdersLayer"/>, which can't be touched without BigBrain.</summary>
    public static void Tell(Exception e)
    {
        if (Time.time >= _nextError)
        {
            _nextError = Time.time + 5f;
            Plugin.Logger.LogError(e);
        }
    }

    /// <summary>In a method of its own: without BigBrain's DLL it can't even be compiled by the runtime.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddLayer() =>
        BrainManager.AddCustomLayer(typeof(OrdersLayer), ["PMC", "PmcUsec", "PmcBear", "Assault"], Priority,
            [WildSpawnType.pmcUSEC, WildSpawnType.pmcBEAR, WildSpawnType.assault]);
}
