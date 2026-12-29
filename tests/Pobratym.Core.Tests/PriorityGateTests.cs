using Xunit;

namespace Pobratym.Tests;

public sealed class PriorityGateTests
{
    [Fact]
    public async Task ThoseInAHurryGoFirst()
    {
        var gate = new PriorityGate();
        var order = new List<string>();
        await gate.EnterAsync(false);
        Task[] all = [Pass("calmo", false), Pass("fretta 1", true), Pass("fretta 2", true)];
        gate.Leave();
        await Task.WhenAll(all);
        Assert.Equal(["fretta 1", "fretta 2", "calmo"], order);

        async Task Pass(string name, bool urgent)
        {
            await gate.EnterAsync(urgent);
            order.Add(name);
            gate.Leave();
        }
    }

    [Fact]
    public async Task WhoGivesUpDoesNotBlockTheOthers()
    {
        var gate = new PriorityGate();
        await gate.EnterAsync(true);
        using var stop = new CancellationTokenSource();
        var tired = gate.EnterAsync(true, stop.Token);
        var patient = gate.EnterAsync(false);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tired);
        gate.Leave();
        await patient.WaitAsync(TimeSpan.FromSeconds(5));
        gate.Leave();
        await gate.EnterAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
    }
}
