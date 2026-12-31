namespace Pobratym.Client.Talks;

/// <summary>Which short word fills the wait for an answer. Said every time, or always the same, it becomes a tic: better silence.</summary>
public sealed class Fillers
{
    /// <summary>Seconds before the same person may fill a wait again.</summary>
    private const float Pause = 20f;

    /// <summary>How many others must be heard before one comes back, whoever says it.</summary>
    private const int Others = 3;

    private readonly Dictionary<string, float> _last = [];
    private readonly List<string> _recent = [];

    /// <param name="ready">Those that can be heard at once in this voice.</param>
    /// <returns>Null when it is better to say nothing.</returns>
    public string? Next(string person, IEnumerable<string> ready, float now, Random random)
    {
        var fresh = ready.Where(text => !_recent.Contains(text)).ToArray();
        if (fresh.Length == 0 || (_last.TryGetValue(person, out var last) && now - last < Pause))
        {
            return null;
        }

        var text = fresh[random.Next(fresh.Length)];
        _last[person] = now;
        _recent.Add(text);
        if (_recent.Count > Others)
        {
            _recent.RemoveAt(0);
        }

        return text;
    }
}
