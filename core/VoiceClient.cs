using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SherpaOnnx;

namespace Pobratym;

/// <summary>Speaks the NPCs' lines on the player's PC: Kokoro for Americans, Supertonic for Russians and Ukrainians.</summary>
public sealed class VoiceClient
{
    public const int MaxTextLength = 500;

    /// <summary>Supertonic refines the sound in steps: fewer is quicker, more is cleaner.</summary>
    private const int SupertonicSteps = 8;

    /// <summary>For an answer that somebody is waiting for: a third quicker.</summary>
    private const int SupertonicQuickSteps = 5;

    /// <summary>How many short lines are kept: NPCs without AI, or in a hurry, say the same things again.</summary>
    private const int MaxRemembered = 60;
    private const int LongestRemembered = 80;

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

    // One for each engine, so that an American never waits for a Russian
    private readonly PriorityGate _kokoroGate = new();
    private readonly PriorityGate _supertonicGate = new();
    private readonly ConcurrentDictionary<(string Voice, string Language, float Speed, string Text), SpokenPiece> _remembered = new();
    private readonly SemaphoreSlim _download = new(1, 1);
    private OfflineTts? _kokoro;
    private OfflineTts? _supertonic;

    static VoiceClient() => NativeLibrary.SetDllImportResolver(typeof(OfflineTts).Assembly, FindNativeLibrary);

    /// <summary>The languages that a voice can speak, as two letters.</summary>
    public static IReadOnlyList<string> LanguagesOf(NpcVoice voice) =>
        voice.Engine == VoiceEngine.Kokoro ? [.. KokoroLanguages.Keys] : [.. KokoroLanguages.Keys, "ru", "uk"];

    public static bool IsReady(NpcVoice voice) => ModelOf(voice).Ready;

    /// <summary>The voice with that name, or one for that language when there is no name.</summary>
    internal static NpcVoice Find(string? name, string language)
    {
        var voice = (string.IsNullOrEmpty(name) ? NpcVoice.DefaultFor(language) : NpcVoice.Find(name))
            ?? throw new AiException($"Non esiste la voce \"{name}\".");
        if (!LanguagesOf(voice).Contains(language))
        {
            throw new AiException($"La voce {voice.Name} non parla la lingua \"{language}\". Lingue possibili: {string.Join(", ", LanguagesOf(voice))}.");
        }

        return voice;
    }

    /// <returns>A mono 16-bit WAV: 24 kHz from Kokoro, 44.1 kHz from Supertonic.</returns>
    /// <param name="hurry">False for lines prepared in advance: they let the others pass, and sound a little cleaner.</param>
    public async Task<byte[]> SpeakAsync(string text, string language, string? voiceName, float speed, bool hurry = true, CancellationToken stop = default)
    {
        var pieces = new List<SpokenPiece>();
        await foreach (var piece in SpeakPiecesAsync(text, language, voiceName, speed, hurry, null, stop))
        {
            pieces.Add(piece);
        }

        return WavFile.Write([.. pieces.SelectMany(piece => piece.Samples)], pieces[0].SampleRate);
    }

    /// <summary>The same voice a piece at a time, to start playing it before the end of the line is ready.</summary>
    public async IAsyncEnumerable<SpokenPiece> SpeakPiecesAsync(
        string text, string language, string? voiceName, float speed, bool hurry = true, VoiceTimes? times = null, [EnumeratorCancellation] CancellationToken stop = default)
    {
        var voice = Find(voiceName, language);
        if (!IsReady(voice))
        {
            throw new AiException("Mancano le voci degli NPC. Scaricale dal pannello di Pobratym.");
        }

        speed = Math.Clamp(speed, 0.5f, 2f);
        times?.Start(voice.Engine.ToString());
        foreach (var part in hurry ? SpeechPieces.Split(text) : [text])
        {
            var piece = await SpeakPieceAsync(voice, part, language, speed, hurry, times, stop);
            times?.Add(piece);
            yield return piece;
        }
    }

    private async Task<SpokenPiece> SpeakPieceAsync(NpcVoice voice, string text, string language, float speed, bool hurry, VoiceTimes? times, CancellationToken stop)
    {
        Power.Require();
        var key = (voice.Name, language, speed, text);
        if (_remembered.TryGetValue(key, out var known))
        {
            return known;
        }

        var gate = GateOf(voice.Engine);
        var waiting = Stopwatch.StartNew();
        await gate.EnterAsync(hurry, stop);
        times?.Waited(waiting.Elapsed);
        try
        {
            Power.Require();

            // Speaking keeps the processor busy for a second or more
            var audio = await Task.Run(() => Speak(voice, text, language, speed, hurry ? SupertonicQuickSteps : SupertonicSteps), CancellationToken.None);
            var piece = new SpokenPiece(audio.Samples, audio.SampleRate);
            if (hurry && text.Length <= LongestRemembered)
            {
                if (_remembered.Count >= MaxRemembered)
                {
                    _remembered.Clear();
                }

                _remembered[key] = piece;
            }

            return piece;
        }
        catch (Exception e) when (e is not AiException)
        {
            throw new AiException("Non riesco a pronunciare questa frase.", e);
        }
        finally
        {
            gate.Leave();
        }
    }

    /// <summary>Loads the voices and makes them speak once, so that the first real line is not slower than the others.</summary>
    public async Task WarmAsync()
    {
        foreach (var name in new[] { "ru_m1", "am_michael" })
        {
            var voice = NpcVoice.Find(name)!;
            if (IsReady(voice) && !Power.Off && (voice.Engine == VoiceEngine.Kokoro ? _kokoro : _supertonic) is null)
            {
                await SpeakAsync("Ok.", "en", name, 1, false);
            }
        }
    }

    private PriorityGate GateOf(VoiceEngine engine) => engine == VoiceEngine.Kokoro ? _kokoroGate : _supertonicGate;

    public static long ModelSize => VoiceModel.Kokoro.Size + VoiceModel.Supertonic.Size;

    /// <summary>What is still to download.</summary>
    public static long MissingSize => VoiceModel.Kokoro.Missing + VoiceModel.Supertonic.Missing;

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
        await _kokoroGate.EnterAsync(true);
        _kokoro?.Dispose();
        _kokoro = null;
        _kokoroGate.Leave();
        await _supertonicGate.EnterAsync(true);
        _supertonic?.Dispose();
        _supertonic = null;
        _supertonicGate.Leave();
        _remembered.Clear();
    }

    private static VoiceModel ModelOf(NpcVoice voice) => voice.Engine == VoiceEngine.Kokoro ? VoiceModel.Kokoro : VoiceModel.Supertonic;

    private OfflineTtsGeneratedAudio Speak(NpcVoice voice, string text, string language, float speed, int steps)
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
        line.NumSteps = steps;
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
        config.Model.Kokoro.Model = model.MainFile;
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
        // In raid the game takes most of the processor: more threads than this then wait for each other, and take longer
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 4, 2, 4);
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

/// <summary>A part of a spoken line.</summary>
public sealed record SpokenPiece(float[] Samples, int SampleRate);
