using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using SherpaOnnx;
using SPTarkov.DI.Annotations;

namespace Pobratym;

/// <summary>Speaks the NPCs' lines with Kokoro, on the player's PC.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class VoiceClient
{
    public const int MaxTextLength = 500;

    // installer/installa.ps1 downloads the same files, from the same address
    private const string ModelUrl = "https://huggingface.co/csukuangfj/kokoro-int8-multi-lang-v1_0/resolve/d384ef19c482b7ada4a247f3441a652c9c3a7c87/";

    /// <summary>The languages Kokoro can speak here, each with eSpeak's name for it and the voice used when none is asked for.</summary>
    private static readonly Dictionary<string, (string Espeak, string Voice)> Languages = new()
    {
        ["it"] = ("it", "im_nicola"),
        ["en"] = ("en-us", "am_onyx"),
        ["es"] = ("es", "em_alex"),
        ["fr"] = ("fr", "ff_siwis"),
        ["pt"] = ("pt-br", "pm_alex"),
    };

    /// <summary>In the order of the model's own numbers. First letter: language. Second: f woman, m man.</summary>
    private static readonly string[] Voices =
    [
        "af_alloy", "af_aoede", "af_bella", "af_heart", "af_jessica", "af_kore", "af_nicole", "af_nova", "af_river", "af_sarah", "af_sky",
        "am_adam", "am_echo", "am_eric", "am_fenrir", "am_liam", "am_michael", "am_onyx", "am_puck", "am_santa",
        "bf_alice", "bf_emma", "bf_isabella", "bf_lily", "bm_daniel", "bm_fable", "bm_george", "bm_lewis",
        "ef_dora", "em_alex", "ff_siwis", "hf_alpha", "hf_beta", "hm_omega", "hm_psi", "if_sara", "im_nicola",
        "jf_alpha", "jf_gongitsune", "jf_nezumi", "jf_tebukuro", "jm_kumo", "pf_dora", "pm_alex", "pm_santa",
        "zf_xiaobei", "zf_xiaoni", "zf_xiaoxiao", "zf_xiaoyi", "zm_yunjian", "zm_yunxi", "zm_yunxia", "zm_yunyang", "em_santa",
    ];

    private static readonly string ModelFolder = Path.Combine(ConfigStore.ModFolder, "kokoro");
    public static bool ModelReady => Directory.Exists(ModelFolder);

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly SemaphoreSlim _engineLock = new(1, 1);
    private readonly SemaphoreSlim _download = new(1, 1);
    private OfflineTts? _engine;
    private string? _engineLanguage;

    static VoiceClient() => NativeLibrary.SetDllImportResolver(typeof(OfflineTts).Assembly, FindNativeLibrary);

    /// <returns>A WAV file: 24 kHz, mono, 16-bit.</returns>
    public async Task<byte[]> SpeakAsync(string text, string language, string? voice, float speed)
    {
        if (!Languages.TryGetValue(language, out var spoken))
        {
            throw new AiException($"Kokoro non parla la lingua \"{language}\". Lingue possibili: {string.Join(", ", Languages.Keys)}.");
        }

        var speaker = Array.IndexOf(Voices, string.IsNullOrEmpty(voice) ? spoken.Voice : voice);
        if (speaker < 0)
        {
            throw new AiException($"Kokoro non ha la voce \"{voice}\".");
        }

        if (!ModelReady)
        {
            throw new AiException("Mancano le voci degli NPC. Scaricale dal pannello di Pobratym.");
        }

        await _engineLock.WaitAsync();
        try
        {
            // Speaking keeps the processor busy for a second or more
            return await Task.Run(() =>
            {
                var audio = Engine(spoken.Espeak).Generate(text, Math.Clamp(speed, 0.5f, 2f), speaker);
                return ToWav(audio.Samples, audio.SampleRate);
            });
        }
        catch (Exception e) when (e is not AiException)
        {
            throw new AiException("Kokoro non riesce a pronunciare questa frase.", e);
        }
        finally
        {
            _engineLock.Release();
        }
    }

    public async Task DownloadModelAsync()
    {
        await _download.WaitAsync();
        var partial = ModelFolder + ".part";
        try
        {
            if (ModelReady)
            {
                return;
            }

            // What an interrupted download already saved is kept for the next attempt
            await Parallel.ForEachAsync(
                ModelFiles(),
                new ParallelOptions { MaxDegreeOfParallelism = 4 },
                async (file, _) =>
                {
                    var target = Path.Combine(partial, file.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    if (await IsIntactAsync(target, file.Hash))
                    {
                        return;
                    }

                    await using (var source = await _http.GetStreamAsync(ModelUrl + file.Path, CancellationToken.None))
                    await using (var written = File.Create(target))
                    {
                        await source.CopyToAsync(written, CancellationToken.None);
                    }

                    if (!await IsIntactAsync(target, file.Hash))
                    {
                        throw new AiException("Le voci scaricate sono danneggiate. Riprova.");
                    }
                }
            );
            Directory.Move(partial, ModelFolder);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw new AiException($"Non riesco a scaricare le voci: {e.Message}", e);
        }
        finally
        {
            _download.Release();
        }
    }

    private static async Task<bool> IsIntactAsync(string path, string hash)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file)).Equals(hash, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The engine reads one language at a time; changing it takes about a second.</summary>
    private OfflineTts Engine(string espeakLanguage)
    {
        if (_engine is not null && _engineLanguage == espeakLanguage)
        {
            return _engine;
        }

        _engine?.Dispose();
        _engine = null;
        var config = new OfflineTtsConfig();
        config.Model.Kokoro.Model = Path.Combine(ModelFolder, "model.int8.onnx");
        config.Model.Kokoro.Voices = Path.Combine(ModelFolder, "voices.bin");
        config.Model.Kokoro.Tokens = Path.Combine(ModelFolder, "tokens.txt");
        config.Model.Kokoro.DataDir = Path.Combine(ModelFolder, "espeak-ng-data");
        config.Model.Kokoro.Lang = espeakLanguage;
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        _engine = new OfflineTts(config);
        _engineLanguage = espeakLanguage;
        return _engine;
    }

    /// <summary>The embedded list has one file per line: SHA-256, then path.</summary>
    private static IEnumerable<(string Hash, string Path)> ModelFiles()
    {
        using var list = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("kokoro.txt")!);
        return list.ReadToEnd()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', 2, StringSplitOptions.TrimEntries))
            .Select(parts => (parts[0], parts[1]))
            .ToList();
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

    private static byte[] ToWav(float[] samples, int sampleRate)
    {
        const int header = 44;
        var wav = new byte[header + samples.Length * 2];
        var bytes = wav.AsSpan();
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[4..], wav.Length - 8);
        "WAVEfmt "u8.CopyTo(bytes[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[20..], 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(bytes[22..], 1); // mono
        BinaryPrimitives.WriteInt32LittleEndian(bytes[24..], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[28..], sampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes[34..], 16);
        "data"u8.CopyTo(bytes[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[40..], samples.Length * 2);
        for (var i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes[(header + i * 2)..], (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue));
        }

        return wav;
    }
}
