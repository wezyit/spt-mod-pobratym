using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Pobratym.Panel;

/// <summary>Closes the program a little after its last window is gone, since it has no window of its own to close.</summary>
public sealed class Presence
{
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan FirstWindow = TimeSpan.FromMinutes(2);

    private int _open;
    private long _aloneSince = Environment.TickCount64;
    private bool _seen;

    public void Opened()
    {
        _seen = true;
        Interlocked.Increment(ref _open);
    }

    public void Closed()
    {
        if (Interlocked.Decrement(ref _open) == 0)
        {
            Interlocked.Exchange(ref _aloneSince, Environment.TickCount64);
        }
    }

    public void StopWhenAlone(IHostApplicationLifetime lifetime) =>
        _ = Task.Run(async () =>
        {
            while (!lifetime.ApplicationStopping.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                var alone = TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref _aloneSince));
                // A reload drops the connection for a moment, and the first window can take a while to appear
                if (Volatile.Read(ref _open) == 0 && alone > (_seen ? Grace : FirstWindow))
                {
                    lifetime.StopApplication();
                }
            }
        });
}

public sealed class PresenceHandler(Presence presence) : CircuitHandler
{
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        presence.Opened();
        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        presence.Closed();
        return Task.CompletedTask;
    }
}

/// <summary>What went wrong while reading the settings at startup, for the page to show.</summary>
public sealed class StartupProblem
{
    public string? Message { get; set; }
}
