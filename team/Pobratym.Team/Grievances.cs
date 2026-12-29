using System.Text.Encodings.Web;
using System.Text.Json;

namespace Pobratym.Team;

/// <summary>What a teammate remembers of a raid in which the player shot them.</summary>
/// <param name="Mate">The teammate's id.</param>
/// <param name="Raid">Made up by the plugin for each raid: what happens in the same raid is one memory.</param>
/// <param name="Map">Its name as the player reads it.</param>
/// <param name="Hits">In the whole raid.</param>
/// <param name="Part">The game's name for the part of the body, such as "LeftLeg".</param>
/// <param name="Teased">How many times the team has brought it up by itself.</param>
public sealed record Grievance(string Mate, string Raid, DateTimeOffset At, string Map, int Hits, bool Killed, string Part, int Teased = 0);

/// <summary>
/// Reads and writes ricordi.json, next to team.json: apart, because the control panel saves team.json as a whole
/// and would take away what happened in the meantime.
/// </summary>
public sealed class GrievancesFile(string modFolder)
{
    public const string Name = "ricordi.json";
    /// <summary>For each teammate. Older ones are forgiven.</summary>
    public const int Remembered = 5;

    private static readonly Lock Writing = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Path { get; } = System.IO.Path.Combine(modFolder, Name);

    /// <summary>The latest first. Empty when the file is not there or is broken: it is only a joke between friends.</summary>
    public IReadOnlyList<Grievance> Load()
    {
        try
        {
            return File.Exists(Path)
                ? [.. (JsonSerializer.Deserialize<Grievance?[]>(File.ReadAllText(Path), Json) ?? []).OfType<Grievance>()
                    .Where(one => one is { Mate: not null, Raid: not null }).OrderByDescending(one => one.At)]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Told again and again during a raid, each time with the count so far.</summary>
    public void Remember(Grievance latest)
    {
        lock (Writing)
        {
            var all = Load();
            var before = all.FirstOrDefault(one => one.Mate == latest.Mate && one.Raid == latest.Raid);
            var merged = before is null ? latest : latest with
            {
                At = before.At,
                Hits = Math.Max(before.Hits, latest.Hits),
                Killed = before.Killed || latest.Killed,
                Teased = before.Teased,
            };
            Save(all.Where(one => one != before).Append(merged));
        }
    }

    public void Tease(string mate, string raid)
    {
        lock (Writing)
        {
            Save(Load().Select(one => one.Mate == mate && one.Raid == raid ? one with { Teased = one.Teased + 1 } : one));
        }
    }

    private void Save(IEnumerable<Grievance> all)
    {
        var kept = all.GroupBy(one => one.Mate).SelectMany(mate => mate.OrderByDescending(one => one.At).Take(Remembered)).OrderByDescending(one => one.At);
        var temporary = Path + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(kept, Json));
        File.Move(temporary, Path, true);
    }
}
