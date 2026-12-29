namespace Pobratym.Client.Talks;

/// <summary>Chooses among ready-made lines without saying the same one twice in a short time.</summary>
public sealed class LinePicker
{
    private const int Remembered = 12;
    private readonly List<string> _recent = [];

    public string Pick(string[] lines)
    {
        var fresh = lines.Where(line => !_recent.Contains(line)).ToArray();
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
