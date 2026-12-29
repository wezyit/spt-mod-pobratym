using System.Reflection;
using System.Runtime.InteropServices;
using SherpaOnnx;

namespace Pobratym;

/// <summary>Speaks the NPCs' lines on the player's PC: Kokoro for Americans, Supertonic for Russians and Ukrainians.</summary>
public sealed class VoiceClient
{
    public const int MaxTextLength = 500;

    /// <summary>Supertonic refines the sound in steps: fewer is quicker, more is cleaner.</summary>
    private const int SupertonicSteps = 8;

    /// <summary>At 1 Supertonic drags a little; its makers use this pace.</summary>
    private const float SupertonicPace = 1.05f;

    /// <summary>What Kokoro can speak, with eSpeak's name for it. Supertonic adds Russian and Ukrainian.</summary>
    private static readonly Dictionary<string, string> KokoroLanguages = new()
    {
        ["it"] = "it",
        ["en"] = "en-us",
        ["es"] = "es",
        ["fr"] = "fr",
        ["pt"] = "pt-br",
    };

    /// <summary>True if the player has downloaded voices, even if they are not complete.</summary>
    public static bool AnyModel => new[] { VoiceModel.Kokoro, VoiceModel.Supertonic }.Any(model => model.Ready || Directory.Exists(model.Folder + ".part"));

    public static bool ModelReady => VoiceModel.Kokoro.Ready && VoiceModel.Supertonic.Ready;

    private readonly SemaphoreSlim _speaking = new(1, 1);
    private readonly SemaphoreSlim _download = new(1, 1);
    private OfflineTts? _kokoro;
    private OfflineTts? _supertonic;

    static VoiceClient() => NativeLibrary.SetDllImportResolver(typeof(OfflineTts).Assembly, FindNativeLibrary);

    /// <summary>The languages that a voice can speak, as two letters.</summary>
    public static IReadOnlyList<string> LanguagesOf(NpcVoice voice) =>
        voice.Engine == VoiceEngine.Kokoro ? [.. KokoroLanguages.Keys] : [.. KokoroLanguages.Keys, "ru", "uk"];

    public static bool IsReady(NpcVoice voice) => ModelOf(voice).Ready;

    /// <returns>A mono 16-bit WAV: 24 kHz from Kokoro, 44.1 kHz from Supertonic.</returns>
    public async Task<byte[]> SpeakAsync(string text, string language, string? voiceName, float speed)
    {
        var voice = (string.IsNullOrEmpty(voiceName) ? NpcVoice.DefaultFor(language) : NpcVoice.Find(voiceName))
            ?? throw new AiException($"Non esiste la voce \"{voiceName}\".");
        if (!LanguagesOf(voice).Contains(language))
        {
            throw new AiException($"La voce {voice.Name} non parla la lingua \"{language}\". Lingue possibili: {string.Join(", ", LanguagesOf(voice))}.");
        }

        if (!IsReady(voice))
        {
            throw new AiException("Mancano le voci degli NPC. Scaricale dal pannello di Pobratym.");
        }

        await _speaking.WaitAsync();
        try
        {
            Power.Require();

            // Speaking keeps the processor busy for a second or more
            return await Task.Run(() =>
            {
                var audio = Speak(voice, text, language, Math.Clamp(speed, 0.5f, 2f));
                return WavFile.Write(audio.Samples, audio.SampleRate);
            });
        }
        catch (Exception e) when (e is not AiException)
        {
            throw new AiException("Non riesco a pronunciare questa frase.", e);
        }
        finally
        {
            _speaking.Release();
        }
    }

    public static long ModelSize => VoiceModel.Kokoro.Size + VoiceModel.Supertonic.Size;

    public Task DownloadModelAsync() => DownloadModelAsync(null, false, CancellationToken.None);

    /// <inheritdoc cref="VoiceModel.DownloadAsync"/>
    public async Task DownloadModelAsync(Action<long>? received, bool repair, CancellationToken stop)
    {
        await _download.WaitAsync(stop);
        try
        {
            await VoiceModel.Kokoro.DownloadAsync(received, repair, stop);
            await VoiceModel.Supertonic.DownloadAsync(received, repair, stop);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or TimeoutException)
        {
            throw new AiException($"Non riesco a scaricare le voci: {e.Message}", e);
        }
        finally
        {
            _download.Release();
        }
    }

    /// <summary>Names of the models in memory.</summary>
    public IEnumerable<string> Loaded => [.. _kokoro is null ? [] : new[] { "Kokoro" }, .. _supertonic is null ? [] : new[] { "Supertonic" }];

    public async Task UnloadAsync()
    {
        await _speaking.WaitAsync();
        try
        {
            _kokoro?.Dispose();
            _supertonic?.Dispose();
            _kokoro = _supertonic = null;
        }
        finally
        {
            _speaking.Release();
        }
    }

    private static VoiceModel ModelOf(NpcVoice voice) => voice.Engine == VoiceEngine.Kokoro ? VoiceModel.Kokoro : VoiceModel.Supertonic;

    private OfflineTtsGeneratedAudio Speak(NpcVoice voice, string text, string language, float speed)
    {
        // Both engines take the language with each line, so changing it costs nothing
        var line = new OfflineTtsGenerationConfig { Sid = voice.Speaker };
        if (voice.Engine == VoiceEngine.Kokoro)
        {
            line.Speed = speed;
            line.Extra["lang"] = KokoroLanguages[language];
            return (_kokoro ??= LoadKokoro()).GenerateWithConfig(text, line, KeepGoing);
        }

        line.Speed = speed * SupertonicPace;
        line.NumSteps = SupertonicSteps;
        // The accent: a Russian reads every language with the rules of their own
        line.Extra["lang"] = voice.Native;
        return (_supertonic ??= LoadSupertonic()).GenerateWithConfig(text, line, KeepGoing);
    }

    // The engine wants to report its progress; 1 means go on
    private static readonly OfflineTtsCallbackProgressWithArg KeepGoing = (_, _, _, _) => 1;

    private static OfflineTts LoadKokoro()
    {
        var model = VoiceModel.Kokoro;
        var config = NewConfig();
        config.Model.Kokoro.Model = model.File("model.int8.onnx");
        config.Model.Kokoro.Voices = model.File("voices.bin");
        config.Model.Kokoro.Tokens = model.File("tokens.txt");
        config.Model.Kokoro.DataDir = model.File("espeak-ng-data");
        config.Model.Kokoro.Lang = "en-us";
        return new OfflineTts(config);
    }

    private static OfflineTts LoadSupertonic()
    {
        var model = VoiceModel.Supertonic;
        var config = NewConfig();
        config.Model.Supertonic.DurationPredictor = model.File("duration_predictor.int8.onnx");
        config.Model.Supertonic.TextEncoder = model.File("text_encoder.int8.onnx");
        config.Model.Supertonic.VectorEstimator = model.File("vector_estimator.int8.onnx");
        config.Model.Supertonic.Vocoder = model.File("vocoder.int8.onnx");
        config.Model.Supertonic.TtsJson = model.File("tts.json");
        config.Model.Supertonic.UnicodeIndexer = model.File("unicode_indexer.bin");
        config.Model.Supertonic.VoiceStyle = model.File("voice.bin");
        return new OfflineTts(config);
    }

    private static OfflineTtsConfig NewConfig()
    {
        var config = new OfflineTtsConfig();
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        return config;
    }

    private static nint FindNativeLibrary(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        // The game's server looks for native files in its own folder, not in the mod's.
        // onnxruntime goes first, or Windows may pick the older copy it has in System32.
        var folder = Path.Combine(ConfigStore.ModFolder, "runtimes", OperatingSystem.IsWindows() ? "win-x64" : "linux-x64");
        string FileName(string library) => OperatingSystem.IsWindows() ? $"{library}.dll" : $"lib{library}.so";
        NativeLibrary.Load(Path.Combine(folder, FileName("onnxruntime")));
        return NativeLibrary.Load(Path.Combine(folder, FileName(name)));
    }
}
