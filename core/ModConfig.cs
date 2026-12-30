using System.Reflection;
using System.Text.Json;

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

    /// <summary>Any service with an OpenAI-style /audio/transcriptions endpoint, such as Groq.</summary>
    Online,

    /// <summary>Deepgram, which has a format of its own.</summary>
    Deepgram,
}

public sealed record ModConfig
{
    /// <summary>Code of the <see cref="PlayerLanguage"/> that the player has chosen. Read it through <see cref="PlayerLanguage"/>.</summary>
    public string Language { get; set; } = PlayerLanguage.OfThisPc.Code;

    /// <summary>The chosen language, or the PC's own if the file has one that the mod doesn't cover.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public PlayerLanguage PlayerLanguage => PlayerLanguage.Find(Language) ?? PlayerLanguage.OfThisPc;

    public AiProvider Provider { get; set; } = AiService.Claude.Provider;
    public string Url { get; set; } = AiService.Claude.Url;
    public string Model { get; set; } = AiService.Claude.Model;
    public string ApiKey { get; set; } = "";

    /// <summary>True when the address is a known online service, which never answers without a key.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool KeyMissing => ApiKey.Length == 0 && AiService.All.Any(service => service.KeyPage is not null && service.Url == Url);
    public SpeechProvider Speech { get; set; } = SpeechProvider.Local;

    /// <summary>Like the next two, not used by <see cref="SpeechProvider.Local"/>.</summary>
    public string SpeechUrl { get; set; } = SpeechService.Groq.Url;
    public string SpeechModel { get; set; } = SpeechService.Groq.Model;
    public string SpeechApiKey { get; set; } = "";

    /// <summary>The key to send: when AI and voice use the same service, one key is enough.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string SpeechKey => SpeechApiKey.Length > 0 ? SpeechApiKey : SpeechUrl == Url ? ApiKey : "";

    /// <summary>The key last given for each address, AI and transcription alike, so that trying another service doesn't lose it.</summary>
    public Dictionary<string, string> Keys { get; set; } = [];

    /// <summary>Empty when no key was ever given for this address. A key is only ever sent to the address it was given for.</summary>
    public string KeyFor(string url) =>
        url.Length == 0 ? ""
        : Url == url && ApiKey.Length > 0 ? ApiKey
        : SpeechUrl == url && SpeechApiKey.Length > 0 ? SpeechApiKey
        : Keys.GetValueOrDefault(url, "");

    /// <summary>With the keys of <paramref name="before"/> too, those of the services no longer in use included.</summary>
    public ModConfig Remembering(ModConfig before)
    {
        var keys = new Dictionary<string, string>(before.Keys);
        foreach (var (url, key) in before.InUse().Concat(Keys.Select(pair => (pair.Key, pair.Value))).Concat(InUse()))
        {
            keys[url] = key;
        }

        return this with { Keys = keys };
    }

    private IEnumerable<(string Url, string Key)> InUse() =>
        new[] { (Url, Key: ApiKey), (Url: SpeechUrl, Key: SpeechApiKey) }.Where(pair => pair.Url.Length > 0 && pair.Key.Length > 0);

    /// <summary>Who gives the NPCs their voice. The local voices stay as a reserve.</summary>
    public VoiceProvider Voice { get; set; } = VoiceProvider.Local;

    /// <summary>Like the next two, not used by <see cref="VoiceProvider.Local"/>.</summary>
    public string VoiceUrl { get; set; } = VoiceService.ElevenLabs.Url;
    public string VoiceModel { get; set; } = VoiceService.ElevenLabs.Model;

    /// <summary>One for each service, so that trying the other one doesn't lose the first key.</summary>
    public string ElevenLabsKey { get; set; } = "";
    public string GeminiVoiceKey { get; set; } = "";

    /// <summary>The key to send: whoever uses Gemini for the AI too needs only one.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string VoiceKey => OwnVoiceKey.Length > 0 ? OwnVoiceKey : Voice == VoiceProvider.Gemini && Url == AiService.Gemini.Url && VoiceUrl == VoiceService.Gemini.Url ? ApiKey : "";

    /// <summary>The key given for the voices of the chosen service.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string OwnVoiceKey => Voice switch { VoiceProvider.ElevenLabs => ElevenLabsKey, VoiceProvider.Gemini => GeminiVoiceKey, _ => "" };

    public ModConfig WithVoiceKey(string key) => key.Trim() is not { Length: > 0 } given ? this : Voice switch
    {
        VoiceProvider.ElevenLabs => this with { ElevenLabsKey = given },
        VoiceProvider.Gemini => this with { GeminiVoiceKey = given },
        _ => this,
    };

    /// <summary>False when the voices are the local ones, also because the key of the chosen service is missing.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool VoiceOnline => Voice != VoiceProvider.Local && VoiceKey.Length > 0;

    /// <summary>
    /// Keys to hold while speaking in a raid: to the teammates by radio, and aloud to whoever is near.
    /// Names of Unity's KeyCode, such as "J" or "Mouse3"; empty for no key. The client plugin reads them.
    /// </summary>
    public string RadioKey { get; set; } = "K";
    public string TalkKey { get; set; } = "J";
    public string MenuKey { get; set; } = "F8";
    public string LowerKey { get; set; } = "U";
    /// <summary>Saves the weapon in the player's hands among the builds of the panel.</summary>
    public string CopyWeaponKey { get; set; } = "F9";

    /// <summary>Opens the map of the raid. It was called MapKey while it was F7: a new name, so that those who never chose a key get M too.</summary>
    public string RaidMapKey { get; set; } = "M";

    /// <summary>From before the difficulty levels, whose file reads it once: now it is one of the rules there.</summary>
    public int Aggressiveness { get; set; } = 30;

    /// <summary>How much the recorded lines take the place of new ones when the voices are online: 0 never, 1 when they fit, 2 nearly always.</summary>
    public int SavedLines { get; set; } = 1;

    /// <summary>In raid, our voices take the place of the game's own wherever they are ready.</summary>
    public bool MuteGameVoices { get; set; } = true;

    /// <summary>In raid, show in the player's language what characters say.</summary>
    public bool Subtitles { get; set; } = true;

    public int HistoryMessages { get; set; } = 30;
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Names of the traders that must not appear among the contacts.</summary>
    public List<string> DisabledTraders { get; set; } = [];
}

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

    /// <summary>
    /// Holds config.json, the downloaded models and the native libraries. The control panel, which
    /// has its own folder, must set it before using anything else.
    /// </summary>
    public static string ModFolder { get; set; } = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";

    private static string ConfigPath => Path.Combine(ModFolder, "config.json");

    private DateTime _loadedVersion;

    public ModConfig Current { get; private set; } = new();

    /// <summary>After <see cref="Save"/>, so that every open page can follow.</summary>
    public event Action? Changed;

    public void Load()
    {
        if (File.Exists(ConfigPath))
        {
            // A file that can't be opened now is tried again later; one with wrong content is not, until it changes
            var version = File.GetLastWriteTimeUtc(ConfigPath);
            var text = File.ReadAllText(ConfigPath);
            _loadedVersion = version;
            Current = JsonSerializer.Deserialize<ModConfig>(text, Json) ?? new ModConfig();
        }
        else
        {
            Save(Current);
        }
    }

    /// <summary>Picks up what another program, such as the control panel, has saved since the last read.</summary>
    /// <returns>True when the settings were read again.</returns>
    public bool ReloadIfChanged()
    {
        if (!File.Exists(ConfigPath) || File.GetLastWriteTimeUtc(ConfigPath) == _loadedVersion)
        {
            return false;
        }

        Load();
        return true;
    }

    public void Save(ModConfig config)
    {
        config = config.Remembering(Current);

        // Written aside and then swapped in, so that the server never reads half a file
        var temporary = ConfigPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(config, Json));
        File.Move(temporary, ConfigPath, true);
        _loadedVersion = File.GetLastWriteTimeUtc(ConfigPath);
        Current = config;
        Changed?.Invoke();
    }
}
