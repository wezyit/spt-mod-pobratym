using System.Diagnostics;

namespace Pobratym;

/// <summary>How long each step of a spoken line took, for the server's log.</summary>
public sealed class VoiceTimes
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private string _engine = "";
    private TimeSpan _waited;
    private TimeSpan? _first;
    private TimeSpan _last;
    private double _sound;

    /// <summary>Whose voice is speaking is not the online one.</summary>
    public bool Local { get; private set; }

    internal void Start(string engine, bool local = true) => (_engine, Local) = (engine, local);

    internal void Waited(TimeSpan time) => _waited += time;

    internal void Add(SpokenPiece piece)
    {
        _last = _clock.Elapsed;
        _first ??= _last;
        _sound += (double)piece.Samples.Length / piece.SampleRate;
    }

    public override string ToString() =>
        $"voce {_engine}: primo suono {_first?.TotalSeconds:0.00} s, tutto {_last.TotalSeconds:0.00} s, di cui in coda {_waited.TotalSeconds:0.00} s, per {_sound:0.0} s di audio";
}

/// <summary>How long the AI took to begin and to end an answer.</summary>
public sealed class AiTimes
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan? _first;

    public void Received() => _first ??= _clock.Elapsed;

    public override string ToString() =>
        _first is { } first ? $"AI: prime parole {first.TotalSeconds:0.00} s, tutto {_clock.Elapsed.TotalSeconds:0.00} s" : $"AI: {_clock.Elapsed.TotalSeconds:0.00} s";
}
