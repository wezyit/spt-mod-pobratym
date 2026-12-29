namespace Pobratym.Client.Talks;

/// <summary>Chooses among ready-made lines without saying the same one twice in a short time.</summary>
public sealed class LinePicker
{
    private const int Remembered = 12;

    /// <summary>With this many already recorded in a voice there is no need to pay for others, as long as one of them is fresh.</summary>
    private const int Enough = 3;

    private readonly List<string> _recent = [];

    /// <param name="isReady">Whether that line has already been spoken in the voice that is about to say it.</param>
    public string Pick(string[] lines, Func<string, bool>? isReady = null)
    {
        var fresh = lines.Where(line => !_recent.Contains(line)).ToArray();
        if (isReady != null && lines.Where(isReady).ToArray() is { Length: >= Enough } ready && ready.Intersect(fresh).ToArray() is { Length: > 0 } free)
        {
            fresh = free;
        }

        // All heard: the one heard longest ago
        var line = fresh.Length > 0 ? fresh[Random.Shared.Next(fresh.Length)] : lines.MinBy(_recent.IndexOf)!;
        _recent.Remove(line);
        _recent.Add(line);
        if (_recent.Count > Remembered)
        {
            _recent.RemoveAt(0);
        }

        return line;
    }
}
