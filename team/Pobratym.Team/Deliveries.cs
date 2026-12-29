using System.Text.Json;

namespace Pobratym.Team;

/// <summary>How an order of equipment went.</summary>
/// <param name="Id">The order's.</param>
/// <param name="Message">In Italian, to show to the player.</param>
public sealed record Delivery(string Id, bool Ok, string Message, DateTimeOffset At);

/// <summary>deliveries.json, in the mod's folder: only the server writes it, the panel reads it.</summary>
public sealed class DeliveryLog(string modFolder)
{
    public const string Name = "deliveries.json";
    private const int Kept = 50;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path = Path.Combine(modFolder, Name);

    /// <summary>The latest is last. Empty when there is no file or it is broken.</summary>
    public IReadOnlyList<Delivery> Load()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<List<Delivery>>(File.ReadAllText(_path), Json) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public void Add(Delivery delivery)
    {
        File.WriteAllText(_path + ".new", JsonSerializer.Serialize(Load().Append(delivery).TakeLast(Kept), Json));
        File.Move(_path + ".new", _path, true);
    }
}

/// <summary>A character of this SPT installation.</summary>
public sealed record PlayerProfile(string Id, string Name, string Side, int Level)
{
    /// <summary>The most recently played first. Profiles without a character yet are left out.</summary>
    public static IReadOnlyList<PlayerProfile> List(string sptRuntime)
    {
        var folder = new DirectoryInfo(Path.Combine(sptRuntime, "user", "profiles"));
        return folder.Exists ? [.. folder.GetFiles("*.json").OrderByDescending(file => file.LastWriteTimeUtc).Select(Read).OfType<PlayerProfile>()] : [];
    }

    private static PlayerProfile? Read(FileInfo file)
    {
        try
        {
            using var stream = file.OpenRead();
            using var json = JsonDocument.Parse(stream);
            var info = json.RootElement.GetProperty("characters").GetProperty("pmc").GetProperty("Info");
            return new PlayerProfile(Path.GetFileNameWithoutExtension(file.Name), info.GetProperty("Nickname").GetString()!, info.GetProperty("Side").GetString()!, info.GetProperty("Level").GetInt32());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
