using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pobratym.Team;

public enum Level
{
    /// <summary>Every rule as the player wants it.</summary>
    Custom,
    Easy,
    Normal,
    Hard,
    Realistic,
}

public enum MapRule
{
    Full,
    /// <summary>Exits and places only: the player has to work out where they are.</summary>
    NoPositions,
    None,
}

/// <summary>Which maps the player may choose for a raid. It isn't one of the <see cref="Rules"/>: every level leaves it as the player wants it.</summary>
public enum MapAccess
{
    /// <summary>All of them, from the start and with no entry items.</summary>
    Open,
    /// <summary>All of them, but where the game asks for an item to get in, such as the keycard of the laboratory, it still does.</summary>
    WithItems,
    /// <summary>The story opens them one by one.</summary>
    AsInGame,
}

/// <summary>How much the mod helps the player. What is written here is what the mod did before there were levels, except for the countdown and the names.</summary>
public sealed record Rules
{
    public const int MostMedicine = 500;

    /// <summary>The player's PMC gets only what is in their stash. Otherwise anything: see <see cref="PlayerPrices"/>.</summary>
    public bool PlayerOwned { get; init; }
    /// <summary>The player's scav can be given anything, for free. Otherwise they keep what the game gave them.</summary>
    public bool ScavFree { get; init; } = true;
    /// <summary>The PMC teammates use a copy of what is in the player's stash. Otherwise anything: what the player doesn't have is paid once, by <see cref="Prices"/>.</summary>
    public bool MatesOwned { get; init; }
    /// <summary>What the player takes from a teammate's body is gone at the end of the raid, because it was free.</summary>
    public bool LootVanishes { get; init; }
    public int MostMates { get; init; } = Squad.MaxActive;
    /// <summary>In percent of a typical boss: see <see cref="Pobratym.Team.Toughness"/>.</summary>
    public int Toughness { get; init; } = Pobratym.Team.Toughness.Boss;
    /// <summary>The teammates shoot as the game's hard bots do, otherwise as the normal ones.</summary>
    public bool SharpAim { get; init; } = true;
    /// <summary>Points of health that each medic can give back in a raid.</summary>
    public int Medicine { get; init; } = MostMedicine;
    /// <summary>From 0 (strangers talk first) to 100 (they shoot on sight).</summary>
    public int Aggressiveness { get; init; } = 30;
    public MapRule Map { get; init; }
    /// <summary>In a talk with a stranger, how many seconds are left before they lose patience is written on the screen.</summary>
    public bool Countdown { get; init; }
    /// <summary>Number and name above the teammates the player looks at, never through a wall.</summary>
    public bool MateNames { get; init; } = true;

    public const int MostPrices = 300;

    /// <summary>What the mod sells (the reloading press, the equipment it hands out), in percent of the game's prices: 0 is free.</summary>
    public int Prices { get; init; }
    /// <summary>For what the player's own PMC puts on. Never below the game's, because they keep it and could sell it again for more.</summary>
    [JsonIgnore]
    public int PlayerPrices => Prices <= 0 ? 0 : Math.Max(100, Prices);
    /// <summary>The reloading press makes only what the player's own workbench can. Otherwise every ammunition craft.</summary>
    public bool ReloadNeedsBench { get; init; }

    public const int AllAutomations = 99;

    /// <summary>How many automatic rules of the flea market can work at once. With 0 they only tell the player, who buys by themselves.</summary>
    public int Automations { get; init; } = AllAutomations;

    /// <summary>Those of a level that isn't <see cref="Level.Custom"/>.</summary>
    public static Rules Of(Level level) => level switch
    {
        Level.Easy => new() { Aggressiveness = 15, Countdown = true },
        Level.Normal => new() { Automations = 6, Prices = 50, MateNames = false, ScavFree = false, LootVanishes = true },
        // Halfway between a PMC, about 440 points, and a boss, about 960
        Level.Hard => new() { Automations = 3, Prices = 100, MateNames = false, ScavFree = false, LootVanishes = true, MostMates = 3, Toughness = 75, SharpAim = false, Medicine = 250, Aggressiveness = 55, Map = MapRule.NoPositions },
        Level.Realistic => new() { Automations = 0, Prices = 100, ReloadNeedsBench = true, MateNames = false, ScavFree = false, LootVanishes = true, MostMates = 2, Toughness = 0, SharpAim = false, Medicine = 100, Aggressiveness = 80, Map = MapRule.None },
        _ => throw new ArgumentOutOfRangeException(nameof(level)),
    };

    /// <summary>Someone may have written the file by hand.</summary>
    internal Rules Mended() => this with
    {
        MostMates = Math.Clamp(MostMates, 0, Squad.MaxActive),
        Toughness = Math.Clamp(Toughness, Pobratym.Team.Toughness.Ordinary, Pobratym.Team.Toughness.Most),
        Medicine = Math.Clamp(Medicine, 0, MostMedicine),
        Aggressiveness = Math.Clamp(Aggressiveness, 0, 100),
        Prices = Math.Clamp(Prices, 0, MostPrices),
        Automations = Math.Clamp(Automations, 0, AllAutomations),
        Map = Enum.IsDefined(Map) ? Map : MapRule.Full,
    };
}

/// <summary>The level that the player has chosen, and the rules they had made for themselves.</summary>
public sealed record Difficulty
{
    public Level Level { get; init; }
    /// <summary>Kept while another level is in use, to go back to it.</summary>
    public Rules Custom { get; init; } = new();
    public MapAccess Maps { get; init; }
    public Population Spawns { get; init; } = new();

    /// <summary>The ones that count now.</summary>
    [JsonIgnore]
    public Rules Rules => Level == Level.Custom ? Custom : Rules.Of(Level);

    [JsonIgnore]
    public string Name => NameOf(Level);

    /// <summary>Changing a single rule leaves the level: the others stay as the level had them.</summary>
    public Difficulty With(Func<Rules, Rules> change) => change(Rules) is var changed && changed == Rules ? this : this with { Level = Level.Custom, Custom = changed };

    public static string NameOf(Level level) => level switch
    {
        Level.Easy => "Facile",
        Level.Normal => "Normale",
        Level.Hard => "Difficile",
        Level.Realistic => "Realistico",
        _ => "Personalizzato",
    };
}

/// <summary>
/// Reads and writes difficolta.json, in the mod's folder, for the server and the panel. It is a file of its own because the squad
/// page writes the whole of team.json, and would undo a level changed meanwhile from the menu in raid.
/// </summary>
public sealed class DifficultyFile(string modFolder)
{
    public const string Name = "difficolta.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _lock = new();
    private DateTime _version;
    private Difficulty? _known;

    public string Path { get; } = System.IO.Path.Combine(modFolder, Name);

    /// <summary>
    /// To call before anything else writes in the mod's folder. The first time, whoever already had the mod keeps the settings
    /// they had, as <see cref="Level.Custom"/>, and whoever installs it now starts on <see cref="Level.Normal"/>.
    /// </summary>
    public void Prepare()
    {
        if (!File.Exists(Path))
        {
            Save(First());
        }
    }

    /// <summary>What counts now. While the file can't be read, what it said before.</summary>
    public Difficulty Current
    {
        get
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(Path))
                    {
                        return First();
                    }

                    var version = File.GetLastWriteTimeUtc(Path);
                    if (_known is null || version != _version)
                    {
                        var read = JsonSerializer.Deserialize<Difficulty>(File.ReadAllText(Path), Json) ?? new Difficulty();
                        _known = new() { Level = Enum.IsDefined(read.Level) ? read.Level : Level.Custom, Custom = (read.Custom ?? new Rules()).Mended(), Maps = Enum.IsDefined(read.Maps) ? read.Maps : MapAccess.Open, Spawns = read.Spawns ?? new() };
                        _version = version;
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
                {
                    _known ??= new Difficulty();
                }

                return _known;
            }
        }
    }

    public void Save(Difficulty difficulty)
    {
        lock (_lock)
        {
            var temporary = Path + ".new";
            File.WriteAllText(temporary, JsonSerializer.Serialize(difficulty, Json));
            File.Move(temporary, Path, true);
            _known = null;
        }
    }

    private Difficulty First()
    {
        var config = System.IO.Path.Combine(modFolder, "config.json");
        if (!File.Exists(config) && !File.Exists(System.IO.Path.Combine(modFolder, SquadFile.Name)))
        {
            return new() { Level = Level.Normal };
        }

        var rules = new Rules();
        try
        {
            var squad = new SquadFile(modFolder).Load();
            rules = rules with { PlayerOwned = squad.OnlyOwned, MatesOwned = squad.OnlyOwned, Toughness = squad.Toughness };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // What can't be read is left as it was at the beginning
        }

        try
        {
            using var settings = JsonDocument.Parse(File.ReadAllText(config), new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var saved = settings.RootElement.EnumerateObject().Where(field => field.Name.Equals("Aggressiveness", StringComparison.OrdinalIgnoreCase)).Select(field => field.Value).FirstOrDefault();
            rules = saved.ValueKind == JsonValueKind.Number && saved.TryGetInt32(out var value) ? rules with { Aggressiveness = value } : rules;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // The same
        }

        return new() { Custom = rules.Mended() };
    }
}
