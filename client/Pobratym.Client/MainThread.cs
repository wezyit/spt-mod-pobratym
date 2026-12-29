using System.Collections.Concurrent;

namespace Pobratym.Client;

/// <summary>Carries work back to the game's main thread, the only one that may touch game objects.</summary>
internal static class MainThread
{
    private static readonly ConcurrentQueue<Action> Waiting = new();

    public static void Run(Action action) => Waiting.Enqueue(action);

    public static void RunWaiting()
    {
        while (Waiting.TryDequeue(out var action))
        {
            action();
        }
    }
}
