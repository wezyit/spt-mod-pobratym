namespace Pobratym;

/// <summary>Lets one in at a time, and those in a hurry before everybody else who waits.</summary>
internal sealed class PriorityGate
{
    private readonly Lock _lock = new();
    private readonly Queue<TaskCompletionSource> _urgent = new();
    private readonly Queue<TaskCompletionSource> _others = new();
    private bool _busy;

    /// <summary>Call <see cref="Leave"/> when done, unless this throws.</summary>
    public async Task EnterAsync(bool urgent, CancellationToken stop = default)
    {
        TaskCompletionSource turn;
        lock (_lock)
        {
            stop.ThrowIfCancellationRequested();
            if (!_busy)
            {
                _busy = true;
                return;
            }

            turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            (urgent ? _urgent : _others).Enqueue(turn);
        }

        await using var giveUp = stop.Register(() => turn.TrySetCanceled(stop));
        await turn.Task;
    }

    public void Leave()
    {
        lock (_lock)
        {
            while (_urgent.TryDequeue(out var next) || _others.TryDequeue(out next))
            {
                // Whoever got tired of waiting is skipped
                if (next.TrySetResult())
                {
                    return;
                }
            }

            _busy = false;
        }
    }
}
