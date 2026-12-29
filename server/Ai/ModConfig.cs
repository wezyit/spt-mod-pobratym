using System.Reflection;
using System.Text.Json;
using SPTarkov.DI.Annotations;

namespace Pobratym;

public enum AiProvider
{
    /// <summary>The Claude API, through Anthropic's own SDK.</summary>
    Claude,

    /// <summary>Free model running on the player's own PC.</summary>
    Ollama,

    /// <summary>Any service with an OpenAI-style /chat/completions endpoint.</summary>
    OpenAiCompatible,
}

public enum SpeechProvider
{
    /// <summary>Whisper inside the mod: free, and the voice never leaves the PC.</summary>
    Local,

    /// <summary>/audio/transcriptions of the online service chosen for the AI, with the same key.</summary>
    Online,
}

public sealed record ModConfig
{
    public AiProvider Provider { get; set; } = AiService.Claude.Provider;
    public string Url { get; set; } = AiService.Claude.Url;
    public string Model { get; set; } = AiService.Claude.Model;
    public string ApiKey { get; set; } = "";

    /// <summary>True when the address is a known online service, which never answers without a key.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool KeyMissing => ApiKey.Length == 0 && AiService.All.Any(service => service.KeyPage is not null && service.Url == Url);
    public SpeechProvider Speech { get; set; } = SpeechProvider.Local;

    /// <summary>Only used by <see cref="SpeechProvider.Online"/>.</summary>
    public string SpeechModel { get; set; } = AiService.Groq.SpeechModel!;

    public int HistoryMessages { get; set; } = 30;
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Names of the traders that must not appear among the contacts.</summary>
    public List<string> DisabledTraders { get; set; } = [];
}

[Injectable(InjectionType.Singleton)]
public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static readonly string ModFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";

    private readonly string _path = Path.Combine(ModFolder, "config.json");

    public ModConfig Current { get; private set; } = new();

    public void Load()
    {
        if (File.Exists(_path))
        {
            Current = JsonSerializer.Deserialize<ModConfig>(File.ReadAllText(_path), Json) ?? new ModConfig();
        }
        else
        {
            Save(Current);
        }
    }

    public void Save(ModConfig config)
    {
        File.WriteAllText(_path, JsonSerializer.Serialize(config, Json));
        Current = config;
    }
}
