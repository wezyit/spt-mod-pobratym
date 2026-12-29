using System.Collections.Concurrent;

namespace Pobratym.Client;

/// <summary>Carries work back to the game's main thread, the only one that may touch game objects.</summary>
internal static class MainThread
{
    private static readonly ConcurrentQueue<Action> Waiting = new();

    public static void Run(Action action) => Waiting.Enqueue(action);

    /// <summary>The same, for something that gives an answer.</summary>
    public static Task<T> Ask<T>(Func<T> question)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Run(() =>
        {
            try
            {
                answer.SetResult(question());
            }
            catch (Exception e)
            {
                answer.SetException(e);
            }
        });
        return answer.Task;
    }

    public static void RunWaiting()
    {
        while (Waiting.TryDequeue(out var action))
        {
            action();
        }
    }
}
