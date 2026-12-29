using System.Diagnostics;

namespace Pobratym.Client.Voice;

/// <summary>How long each step of an answer takes, from the moment the player lets go of the key.</summary>
public sealed class Timing
{
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private readonly List<string> _marks = [];

    /// <summary>Only the first time counts.</summary>
    public void Mark(string step)
    {
        lock (_marks)
        {
            if (!_marks.Any(mark => mark.StartsWith(step + " ", StringComparison.Ordinal)))
            {
                _marks.Add(FormattableString.Invariant($"{step} {_watch.Elapsed.TotalSeconds:0.00}"));
            }
        }
    }

    public override string ToString()
    {
        lock (_marks)
        {
            return "Seconds after the key: " + string.Join(", ", _marks);
        }
    }
}
