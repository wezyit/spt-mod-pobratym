using System;
using System.Collections.Generic;
using EFT;

namespace DrakiaXYZ.BigBrain.Brains;

public abstract class CustomLayer
{
    public BotOwner BotOwner => throw new NotImplementedException();

    protected CustomLayer(BotOwner botOwner, int priority) => throw new NotImplementedException();

    public abstract string GetName();
    public abstract bool IsActive();
    public abstract Action GetNextAction();
    public abstract bool IsCurrentActionEnding();
    public virtual void Start() => throw new NotImplementedException();
    public virtual void Stop() => throw new NotImplementedException();

    public class Action
    {
        public Action(Type logicType, string reason, ActionData data = null) => throw new NotImplementedException();
    }

    public class ActionData;
}

public abstract class CustomLogic<T> where T : CustomLayer.ActionData
{
    public BotOwner BotOwner => throw new NotImplementedException();

    protected CustomLogic(BotOwner botOwner) => throw new NotImplementedException();

    public virtual void Start() => throw new NotImplementedException();
    public virtual void Stop() => throw new NotImplementedException();
    public abstract void Update(T data);
}

public abstract class CustomLogic : CustomLogic<CustomLayer.ActionData>
{
    protected CustomLogic(BotOwner botOwner) : base(botOwner) { }
}

public class BrainManager
{
    public static int AddCustomLayer(Type customLayerType, List<string> brainNames, int customLayerPriority, List<WildSpawnType> roles) => throw new NotImplementedException();
}
