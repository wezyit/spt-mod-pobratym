using System.Reflection;
using System.Text.Json;
using SPTarkov.DI.Annotations;

namespace Pobratym;

public enum AiProvider
{
    /// <summary>Free model running on the player's own PC.</summary>
    Ollama,

    /// <summary>Any service with an OpenAI-style /chat/completions endpoint.</summary>
    OpenAiCompatible,
}

public sealed record ModConfig
{
    public AiProvider Provider { get; set; } = AiProvider.Ollama;
    public string Url { get; set; } = "http://127.0.0.1:11434";
    public string Model { get; set; } = "gemma4:e4b";
    public string ApiKey { get; set; } = "";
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

    private readonly string _path = Path.Combine(
        Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".",
        "config.json"
    );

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
