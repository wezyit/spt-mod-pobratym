using System.Runtime.CompilerServices;
using BepInEx.Unity.IL2CPP;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>
/// The player's orders become part of the teammates' brain: while they carry one out, the game's own logic waits, instead of
/// walking them somewhere else. With BigBrain installed it finds them a place, as it does for SAIN and the others;
/// without it <see cref="BrainLayer"/> does. If neither works, <see cref="Reins"/> makes the whole brain wait.
/// </summary>
internal static class Minds
{
    public const string BigBrain = "xyz.drakia.bigbrain";

    /// <summary>
    /// Above the game's and SAIN's fighting and wandering, below running from a grenade or a mine (80).
    /// In a fight our layer steps aside by itself: <see cref="Mate.WantsBody"/>.
    /// </summary>
    public const int Priority = 75;

    private static readonly Dictionary<string, Mate> Mates = [];
    private static readonly HashSet<string> Layered = [];

    // Brains that never came to our layer
    private static readonly HashSet<string> Lost = [];
    private static float _nextError;

    public static bool Connected { get; private set; }

    public static void Connect()
    {
        if (!IL2CPPChainloader.Instance.Plugins.ContainsKey(BigBrain))
        {
            Plugin.Logger.LogInfo("BigBrain is not installed: orders to teammates get their own place in the game's brain");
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
        Lost.Clear();
        BrainLayer.Clear();
        Reins.Clear();
    }

    public static Mate? Of(string profileId) => Mates.GetValueOrDefault(profileId);

    /// <summary>Whether their brain has our layer: BigBrain doesn't give it to the kinds of brain we haven't named.</summary>
    public static bool HasLayer(string profileId) => Layered.Contains(profileId);

    /// <summary>To be repeated: the game may give a bot a new brain.</summary>
    public static void Hold(Mate mate)
    {
        var id = mate.Bot.ProfileId;
        if (!Connected && (Lost.Contains(id) || !BrainLayer.Install(mate)))
        {
            Layered.Remove(id);
        }
        else if (!Connected)
        {
            Layered.Add(id);
        }

        Reins.Hold(mate);
    }

    /// <summary>Whether something more urgent has taken the place of our layer. With BigBrain, it says so by itself.</summary>
    public static bool HasLost(Mate mate) => !Connected && HasLayer(mate.Bot.ProfileId) && !BrainLayer.IsActive(mate);

    /// <summary>Their brain has not come to our layer in a while, though there is an order. False when it is BigBrain's.</summary>
    public static bool GiveUp(Mate mate)
    {
        if (Connected || !Lost.Add(mate.Bot.ProfileId))
        {
            return false;
        }

        Layered.Remove(mate.Bot.ProfileId);
        Plugin.Logger.LogWarning($"{mate.Info.Name}: the game's brain doesn't follow the orders ({mate.Bot.Brain?.ActiveLayerName()}), it will be made to wait");
        return true;
    }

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
