using System.Globalization;
using System.Text.Json;

namespace Pobratym.Team;

/// <summary>A profile as it was before the panel changed it.</summary>
/// <param name="File">Only the name, in <see cref="ProfileCopies.Folder"/>.</param>
/// <param name="Automatic">Made before an automatic purchase or sale.</param>
public sealed record ProfileCopy(string File, string Profile, DateTime Made, bool Automatic = false);

/// <param name="Id">New for every order, as in <see cref="DeliveryOrder"/>.</param>
/// <param name="File">The <see cref="ProfileCopy.File"/> to put back.</param>
public sealed record RestoreOrder(string Id, string Profile, string File);

/// <summary>
/// The backup folder of the mod. The server fills it, and puts a copy back when the panel asks for it in ripristino.json:
/// it keeps the profiles in memory, so whoever changed the file by themselves would see it written over.
/// </summary>
public sealed class ProfileCopies(string modFolder)
{
    public const string OrderName = "ripristino.json";
    private const string Stamp = "yyyyMMdd-HHmmss";
    private const int Kept = 10;
    // They are many: on their own count, they don't push out the ones the player may want back
    private const int KeptAutomatic = 5;
    private const string AutomaticEnd = "-auto";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _order = Path.Combine(modFolder, OrderName);

    public string Folder { get; } = Path.Combine(modFolder, "backup");

    /// <summary>The latest first.</summary>
    public IReadOnlyList<ProfileCopy> List() => !Directory.Exists(Folder) ? [] :
        [.. Directory.GetFiles(Folder, "*.json").Select(path => Read(Path.GetFileName(path))).OfType<ProfileCopy>().OrderByDescending(copy => copy.Made)];

    /// <summary>Copies a profile as it is on disk. Throws when it can't, so that nothing is changed without a copy.</summary>
    public void Make(string profile, string file, DateTime now, bool automatic = false)
    {
        Directory.CreateDirectory(Folder);
        var target = Path.Combine(Folder, $"{profile}-{now.ToString(Stamp, CultureInfo.InvariantCulture)}{(automatic ? AutomaticEnd : "")}.json");
        // Two changes in the same second: the older copy is the one that was not touched yet
        if (!File.Exists(target))
        {
            File.Copy(file, target + ".tmp", true);
            File.Move(target + ".tmp", target);
        }

        foreach (var old in List().Where(copy => copy.Profile == profile && copy.Automatic == automatic).Skip(automatic ? KeptAutomatic : Kept))
        {
            File.Delete(Path.Combine(Folder, old.File));
        }
    }

    /// <summary>What a copy holds. Throws when it is not a whole profile of that player.</summary>
    public string Open(RestoreOrder order)
    {
        if (Read(order.File) is not { } copy || copy.Profile != order.Profile)
        {
            throw new InvalidDataException("la copia scelta non è di questo profilo.");
        }

        var text = File.ReadAllText(Path.Combine(Folder, order.File));
        try
        {
            using var json = JsonDocument.Parse(text);
            json.RootElement.GetProperty("characters").GetProperty("pmc").GetProperty("Inventory").GetProperty("items");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("la copia scelta è rovinata.", e);
        }

        return text;
    }

    public RestoreOrder? Asked()
    {
        try
        {
            return File.Exists(_order) ? JsonSerializer.Deserialize<RestoreOrder>(File.ReadAllText(_order), Json) : null;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    public void Ask(RestoreOrder order)
    {
        File.WriteAllText(_order + ".tmp", JsonSerializer.Serialize(order, Json));
        File.Move(_order + ".tmp", _order, true);
    }

    /// <summary>The player has changed their mind, or it is done.</summary>
    public void Forget() => File.Delete(_order);

    private static ProfileCopy? Read(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var automatic = name.EndsWith(AutomaticEnd, StringComparison.Ordinal);
        name = automatic ? name[..^AutomaticEnd.Length] : name;
        var dash = name.IndexOf('-');
        return Path.GetFileName(file) == file && dash > 0 && GameId.IsValid(name[..dash])
            && DateTime.TryParseExact(name[(dash + 1)..], Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var made)
            ? new ProfileCopy(file, name[..dash], made, automatic) : null;
    }
}
