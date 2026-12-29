using System.Reflection;
using EFT;

namespace Pobratym.Client.Team;

/// <summary>ORBIT moves every bot around the map, if the player has it. It has a door for mods that want some for themselves.</summary>
internal static class Orbit
{
    private static readonly Lazy<MethodInfo?> ExcludeBot = new(() => AppDomain.CurrentDomain.GetAssemblies()
        .Select(assembly => assembly.GetType("Orbit.Api.OrbitBotControl", false))
        .FirstOrDefault(type => type != null)?.GetMethod("ExcludeBot", [typeof(BotOwner), typeof(string)]));

    /// <summary>True when there is nothing left to do.</summary>
    public static bool Exclude(BotOwner bot) => ExcludeBot.Value is not { } method || method.Invoke(null, [bot, "Pobratym"]) is true;
}
