using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>
/// The place of the player's orders in a bot's brain. BigBrain makes one for every bot with such a brain,
/// but only the teammates' ones ever become active.
/// </summary>
internal sealed class OrdersLayer : CustomLayer
{
    private string? _id;

    public OrdersLayer(BotOwner bot, int priority) : base(bot, priority)
    {
    }

    public override string GetName() => "Pobratym: orders";

    public override bool IsActive()
    {
        try
        {
            if (_id == null)
            {
                _id = BotOwner.ProfileId;
                Minds.LayerMade(_id);
            }

            return Minds.Of(_id) is { WantsBody: true };
        }
        catch (Exception e)
        {
            Minds.Tell(e);
            return false;
        }
    }

    public override Action GetNextAction() => new(typeof(OrdersLogic), "The player's order");

    public override bool IsCurrentActionEnding() => false;
}

/// <summary>While this runs, nothing else moves the bot. <see cref="Mate"/> decides where to go; this keeps doors working.</summary>
internal sealed class OrdersLogic(BotOwner bot) : CustomLogic(bot)
{
    private Mate? _mate;

    public override void Start()
    {
        try
        {
            _mate = Minds.Of(BotOwner.ProfileId);
            _mate?.TakeBody();
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }
    }

    public override void Stop()
    {
        try
        {
            _mate?.LeaveBody();
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }
    }

    public override void Update(CustomLayer.ActionData data)
    {
        try
        {
            BotOwner.DoorOpener?.UpdateDoorInteractionStatus();
        }
        catch (Exception e)
        {
            Minds.Tell(e);
        }
    }
}
