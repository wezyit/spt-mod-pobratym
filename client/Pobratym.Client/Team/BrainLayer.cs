using System.Diagnostics.CodeAnalysis;
using EFT;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using Decision = AICoreActionResult<BotLogicDecision, CoreActionResultParams>;

namespace Pobratym.Client.Team;

/// <summary>
/// Our own place in the game's brain, for when BigBrain isn't there: the game asks each layer whether it has something to do,
/// from the most urgent, and follows the first that says yes. Only the teammates get this one, each brain through the
/// game's own methods. Whatever goes wrong, <see cref="Reins"/> does the job instead.
/// </summary>
internal static class BrainLayer
{
    /// <summary>Numbers that the game doesn't use, for the layer and for what it decides to do.</summary>
    private const int Index = 7500;
    internal const BotLogicDecision Doing = (BotLogicDecision)7500;
    private const float TrialSeconds = 60f;

    // The game's brain that each of them was put in: it may get a new one
    private static readonly Dictionary<string, (IntPtr Agent, OrdersInBrain Layer)> Installed = [];
    private static bool? _usable;
    private static float _trialEnds;

    /// <summary>There while our layer is new to this game session: if it's found at the next start, the game has crashed with it.</summary>
    private static string TrialFile => Path.Combine(BepInEx.Paths.CachePath, "Pobratym", "strato-in-prova");

    /// <summary>To be repeated. False when this one has to do without.</summary>
    public static bool Install(Mate mate)
    {
        if (_usable == false || mate.Bot.Brain is not { Agent: { } agent, BaseBrain: { } brain })
        {
            return false;
        }

        var id = mate.Bot.ProfileId;
        if (Installed.TryGetValue(id, out var known) && known.Agent == agent.Pointer)
        {
            return true;
        }

        try
        {
            if (!Prepare())
            {
                return false;
            }

            var layer = new OrdersInBrain(mate.Bot, Minds.Priority);
            agent._nodesDictionary[Doing] = new OrdersNode(mate.Bot);
            if (!brain.TryAddLayer(Index, layer, true) || !brain.IsLayerActive(layer))
            {
                throw new InvalidOperationException("the game's brain didn't take it");
            }

            Installed[id] = (agent.Pointer, layer);
            Plugin.Logger.LogInfo($"{mate.Info.Name}: the orders have their place in the game's brain ({brain.ShortName()})");
            return true;
        }
        catch (Exception e)
        {
            _usable = false;
            EndTrial();
            Plugin.Logger.LogError($"The orders can't have a place in the game's brain, which will be made to wait instead: {e}");
            return false;
        }
    }

    /// <summary>Whether the brain is following our layer right now.</summary>
    public static bool IsActive(Mate mate) =>
        Installed.TryGetValue(mate.Bot.ProfileId, out var known) && mate.Bot.Brain?.BaseBrain?.CurLayer?.Pointer == known.Layer.Pointer;

    public static void Tick()
    {
        if (_trialEnds > 0f && Time.time > _trialEnds)
        {
            EndTrial();
        }
    }

    public static void Clear()
    {
        Installed.Clear();
        EndTrial();
    }

    /// <summary>Once for each start of the game.</summary>
    private static bool Prepare()
    {
        if (_usable is { } known)
        {
            return known;
        }

        if (File.Exists(TrialFile))
        {
            _usable = false;
            Plugin.Logger.LogWarning($"The game closed badly the last time the orders were put in its brain: this time it will be made to wait instead. To try again, restart the game: {TrialFile} is gone");
            File.Delete(TrialFile);
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(TrialFile)!);
        File.WriteAllText(TrialFile, "");
        _trialEnds = Time.time + TrialSeconds;
        ClassInjector.RegisterTypeInIl2Cpp<OrdersInBrain>();
        ClassInjector.RegisterTypeInIl2Cpp<OrdersNode>();
        _usable = true;
        return true;
    }

    private static void EndTrial()
    {
        if (_trialEnds == 0f)
        {
            return;
        }

        _trialEnds = 0f;
        try
        {
            File.Delete(TrialFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"{TrialFile} stays there: {e.Message}");
        }
    }
}

/// <summary>A class of the game, made here. The game calls it from its own code, where an exception can't be allowed out.</summary>
[SuppressMessage("Performance", "CA1852", Justification = "Known to the game by its type")]
public sealed class OrdersInBrain : BaseLogicLayerSimple
{
    private readonly string _id = "";

    public OrdersInBrain(IntPtr pointer) : base(pointer)
    {
    }

    public OrdersInBrain(BotOwner bot, int priority) : base(ClassInjector.DerivedConstructorPointer<OrdersInBrain>())
    {
        ClassInjector.DerivedConstructorBody(this);
        // What the game's own constructor does
        _owner = bot;
        _Priority_k__BackingField = priority;
        _id = bot.ProfileId;
    }

    public override string Name() => "Pobratym: orders";

    public override bool ShallUseNow()
    {
        try
        {
            if (Minds.Of(_id) is not { } mate)
            {
                return false;
            }

            var wanted = Minds.HasLayer(_id) && mate.WantsBody;
            if (!wanted && mate.HasBody && BrainLayer.IsActive(mate))
            {
                // Before the next layer starts to move them
                mate.LeaveBody();
            }

            return wanted;
        }
        catch (Exception e)
        {
            Minds.Tell(e);
            return false;
        }
    }

    public override Decision GetDecision() => new(BrainLayer.Doing, "The player's order");

    public override AICoreActionEnd ShallEndCurrentDecision(Decision curDecision) => new(false);
}

/// <summary>What the brain does while it follows our layer. <see cref="Mate"/> decides where to go; this keeps doors working.</summary>
public sealed class OrdersNode : AICoreNode
{
    private readonly BotOwner? _bot;

    public OrdersNode(IntPtr pointer) : base(pointer)
    {
    }

    public OrdersNode(BotOwner bot) : base(ClassInjector.DerivedConstructorPointer<OrdersNode>())
    {
        ClassInjector.DerivedConstructorBody(this);
        _bot = bot;
    }

    public override void UpdateNodeByMain(CoreActionResultParams lastResultData)
    {
        try
        {
            if (_bot == null)
            {
                return;
            }

            // A brain may leave our layer and come back without telling
            if (Minds.Of(_bot.ProfileId) is { HasBody: false } mate)
            {
                mate.TakeBody();
            }

            _bot.DoorOpener?.UpdateDoorInteractionStatus();
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }
    }
}
