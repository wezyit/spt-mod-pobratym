using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pobratym.Team;

/// <summary>
/// Reads and writes team.json, in the mod's folder. Both the server and the control panel use it,
/// so it is read again at every use and never kept in memory.
/// </summary>
public sealed class SquadFile(string modFolder)
{
    public const string Name = "team.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Path { get; } = System.IO.Path.Combine(modFolder, Name);

    /// <summary>Gives the starter squad when the file is not there yet. Throws <see cref="JsonException"/> when it is broken.</summary>
    public Squad Load()
    {
        if (!File.Exists(Path))
        {
            return Squad.Starter();
        }

        var squad = JsonSerializer.Deserialize<Squad>(File.ReadAllText(Path), Json) ?? new Squad();
        if (squad.Version > 1)
        {
            throw new JsonException($"{Name} è stato scritto da una versione più nuova di Pobratym.");
        }

        squad.Teammates ??= [];
        squad.Scavs ??= StarterScavs.All();
        squad.Toughness = Math.Clamp(squad.Toughness, Toughness.Ordinary, Toughness.Most);
        if (!squad.StartersJoined)
        {
            // The starter squad used to have only the first one awake, and nobody could tell why the others stayed home
            squad.StartersJoined = true;
            if (squad.Teammates.Where(mate => mate.Active).ToArray() is [{ Id: Squad.FirstStarter }])
            {
                foreach (var mate in squad.Teammates.Where(mate => Squad.OtherStarters.Contains(mate.Id)))
                {
                    mate.Active = true;
                }
            }
        }

        StarterUpdates.Apply(squad);
        foreach (var mate in squad.Teammates.Concat(squad.Scavs))
        {
            // Someone may have written the file by hand
            mate.Id = GameId.IsValid(mate.Id) ? mate.Id : GameId.New();
            mate.Nick = mate.Nick?.Trim() ?? Squad.StarterNicks.GetValueOrDefault(mate.Id);
            mate.Loadout = Mended(mate.Loadout);
            mate.Tactics = Tactics.Mended(mate.Tactics);
            mate.Outfit ??= new Outfit();
            mate.Dossier = Dossier.Mended(mate.Dossier, mate.Id);
        }

        squad.Builds = [.. (squad.Builds ?? []).Where(build => build is not null).Select(WeaponBuild.Mended)];
        squad.Profiles = [.. (squad.Profiles ?? []).Where(profile => profile is not null)];
        foreach (var profile in squad.Profiles)
        {
            profile.Id = GameId.IsValid(profile.Id) ? profile.Id : GameId.New();
            profile.Loadout = Mended(profile.Loadout);
        }

        squad.Player ??= new PlayerGear();
        squad.Player.Loadout = Mended(squad.Player.Loadout);
        squad.Player.Outfit ??= new Outfit();
        squad.Player.SecureContents = [.. (squad.Player.SecureContents ?? []).Where(content => content?.Item is not null).Select(Mended)];
        squad.PlayerScav ??= new PlayerScav();
        squad.PlayerScav.Loadout = Mended(squad.PlayerScav.Loadout);
        squad.PlayerScav.Outfit ??= new Outfit();
        squad.SquadProfiles = [.. (squad.SquadProfiles ?? []).Where(profile => profile is not null)];
        foreach (var profile in squad.SquadProfiles)
        {
            profile.Id = GameId.IsValid(profile.Id) ? profile.Id : GameId.New();
            profile.Player = Mended(profile.Player);
            profile.Mates = (profile.Mates ?? []).Where(pair => pair.Value is not null).ToDictionary(pair => pair.Key, pair => Mended(pair.Value)!);
        }


        return squad;
    }

    private static WornSet? Mended(WornSet? worn) => worn is null ? null : worn with { Loadout = Mended(worn.Loadout), Outfit = worn.Outfit ?? new Outfit() };

    private static Content Mended(Content content) => content.Loads is not { } loads ? content
        : content with { Loads = [.. loads.Where(load => load is { Ammo: not null, Count: > 0 })] };

    private static Loadout Mended(Loadout? loadout)
    {
        loadout ??= new Loadout();
        loadout.Slots ??= [];
        loadout.Supplies ??= [];
        loadout.Contents = [.. (loadout.Contents ?? []).Where(content => content?.Item is not null).Select(Mended)];
        return loadout;
    }

    /// <summary>Writes a new file and then swaps it in, so that a reader never sees half of it.</summary>
    public void Save(Squad squad)
    {
        var temporary = Path + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(squad, Json));
        File.Move(temporary, Path, true);
    }
}
