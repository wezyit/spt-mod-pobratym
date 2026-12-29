using System.Buffers.Binary;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Pobratym;

/// <summary>Turns the player's voice into text, on the PC or through the online service.</summary>
public sealed partial class SpeechClient
{
    /// <summary>Fifteen seconds of 16 kHz mono 16-bit audio, with some room for the header.</summary>
    public const int MaxWavBytes = 500_000;

    private const string ModelFile = "ggml-small-q5_1.bin";
    private const string ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + ModelFile;
    private const string ModelHash = "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb";
    public const long LocalModelSize = 190_085_487;
    private const int SampleRate = 16000;

    /// <summary>Below this level (of 32768) a recording holds only background noise, where Whisper invents words.</summary>
    private const int SilencePeak = 500;

    /// <summary>
    /// How sure Whisper must be on average. On noise it makes up a word at 0.3 or so; on sentences, even misheard, it stays at 0.4 or more.
    /// </summary>
    private const float LeastSure = 0.38f;

    private static string ModelPath => Path.Combine(ConfigStore.ModFolder, ModelFile);
    public static bool LocalModelReady => File.Exists(ModelPath);

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly SemaphoreSlim _local = new(1, 1);
    private readonly SemaphoreSlim _download = new(1, 1);
    private WhisperFactory? _whisper;

    /// <param name="names">Of the teammates, who are the ones most often called.</param>
    public async Task<string> TranscribeAsync(ModConfig config, byte[] wav, string? language, IReadOnlyList<string>? names = null)
    {
        Power.Require();
        var pcm = ReadPcm(wav);
        if (Peak(pcm.Span) < SilencePeak)
        {
            return "";
        }

        language = language is not null && LanguageCode().IsMatch(language) ? language : null;
        var text = config.Speech == SpeechProvider.Local
            ? await TranscribeLocallyAsync(pcm, language, names ?? [])
            : await TranscribeOnlineAsync(config, wav, language, names ?? []);

        // Whisper describes sounds in brackets, such as [Musica] or (applausi)
        text = SoundNote().Replace(text, "").Trim();
        // On noise it can also go round in circles; nobody says the same thing six times in a breath
        return Loop().IsMatch(text) ? "" : text;
    }

    public Task DownloadLocalModelAsync() => DownloadLocalModelAsync(null, false, CancellationToken.None);

    /// <inheritdoc cref="VoiceModel.DownloadAsync"/>
    public async Task DownloadLocalModelAsync(Action<long>? received, bool repair, CancellationToken stop)
    {
        await _download.WaitAsync(stop);
        try
        {
            if (LocalModelReady && (!repair || await Download.IsIntactAsync(ModelPath, ModelHash, stop)))
            {
                received?.Invoke(LocalModelSize);
                return;
            }

            await Download.FileAsync(ModelUrl, ModelPath, ModelHash, received, stop);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or TimeoutException)
        {
            throw new AiException($"Non riesco a scaricare il modello vocale: {e.Message}", e);
        }
        finally
        {
            _download.Release();
        }
    }

    private async Task<string> TranscribeLocallyAsync(ReadOnlyMemory<byte> pcm, string? language, IReadOnlyList<string> names)
    {
        RequireLocalModel();
        await _local.WaitAsync();
        try
        {
            Power.Require();

            // Whisper looks for its native files in runtimes/ beside this path; by default it would search SPT's own folder
            RuntimeOptions.LibraryPath = Path.Combine(ConfigStore.ModFolder, "Whisper.net.dll");
            _whisper ??= WhisperFactory.FromPath(ModelPath);
            var samples = ToSamples(pcm.Span);

            // Whisper always works on 30 seconds (1500 steps). Giving it only the length of the recording,
            // plus some room, makes a short order several times faster to understand.
            var steps = Math.Min(1500, samples.Length * 50 / SampleRate + 128);
            var builder = _whisper
                .CreateBuilder()
                .WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 1, 8))
                .WithAudioContextSize(steps)
                .WithPrompt(GameWords.Prompt(language, names))
                // When unsure, Whisper starts again up to five times: seconds lost, on noise above all, for words that are no better
                .WithTemperatureInc(0)
                .WithProbabilities();
            await using var processor = (language is null ? builder.WithLanguageDetection() : builder.WithLanguage(language)).Build();
            var text = new StringBuilder();
            await foreach (var segment in processor.ProcessAsync(samples))
            {
                if (segment.Probability >= LeastSure)
                {
                    text.Append(segment.Text);
                }
            }

            return text.ToString();
        }
        catch (Exception e) when (e is not AiException)
        {
            throw new AiException("Whisper non riesce a trascrivere sul PC.", e);
        }
        finally
        {
            _local.Release();
        }
    }

    /// <summary>Loads Whisper, when it is the one in use, before the player speaks.</summary>
    public async Task WarmAsync(ModConfig config)
    {
        if (config.Speech == SpeechProvider.Local && LocalModelReady && _whisper is null && !Power.Off)
        {
            await TranscribeLocallyAsync(new byte[SampleRate * 2], config.PlayerLanguage.Code, []);
        }
    }

    /// <summary>Names of the models in memory.</summary>
    public IEnumerable<string> Loaded => _whisper is null ? [] : ["Whisper"];

    public async Task UnloadAsync()
    {
        await _local.WaitAsync();
        try
        {
            _whisper?.Dispose();
            _whisper = null;
        }
        finally
        {
            _local.Release();
        }
    }

    /// <summary>Makes sure that transcription can work with these settings: model on the PC, or key, address and model online.</summary>
    public async Task CheckAsync(ModConfig config)
    {
        if (config.Speech == SpeechProvider.Local)
        {
            RequireLocalModel();
            return;
        }

        // One second of silence: what matters is that the service accepts it, not what it hears
        await TranscribeOnlineAsync(config, WavFile.Write(new float[SampleRate], SampleRate), "it", []);
    }

    private static void RequireLocalModel()
    {
        if (!LocalModelReady)
        {
            throw new AiException("Manca il modello vocale. Scaricalo dal pannello di Pobratym.");
        }
    }

    private async Task<string> TranscribeOnlineAsync(ModConfig config, byte[] wav, string? language, IReadOnlyList<string> names)
    {
        // Every known service needs a key; one at another address may not
        if (config.SpeechKey.Length == 0 && SpeechService.All.Any(service => service.Url == config.SpeechUrl))
        {
            throw new AiException("Manca la chiave per la trascrizione. Inseriscila nel pannello di Pobratym.");
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            using var request = config.Speech == SpeechProvider.Deepgram
                ? DeepgramRequest(config, wav, language, names)
                : OpenAiRequest(config, wav, language, names);
            using var response = await _http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiException(
                    (int)response.StatusCode switch
                    {
                        401 or 403 => "Il servizio di trascrizione ha rifiutato la chiave API.",
                        402 or 429 => "Il servizio di trascrizione ha raggiunto il limite di richieste o di credito.",
                        404 => "Il servizio di trascrizione non conosce questo modello, o l'indirizzo è sbagliato.",
                        var status => $"La trascrizione ha risposto con l'errore {status}: {(body.Length > 200 ? body[..200] : body)}",
                    }
                );
            }

            using var json = JsonDocument.Parse(body);
            var text = config.Speech == SpeechProvider.Deepgram
                ? json.RootElement.GetProperty("results").GetProperty("channels")[0].GetProperty("alternatives")[0].GetProperty("transcript")
                : json.RootElement.GetProperty("text");
            return text.GetString() ?? "";
        }
        catch (OperationCanceledException e)
        {
            throw new AiException("La trascrizione non ha risposto entro 30 secondi.", e);
        }
        catch (HttpRequestException e)
        {
            throw new AiException($"Non riesco a contattare la trascrizione all'indirizzo {config.SpeechUrl}.", e);
        }
        catch (Exception e) when (e is UriFormatException or InvalidOperationException or JsonException or KeyNotFoundException or IndexOutOfRangeException)
        {
            throw new AiException("Il servizio di trascrizione ha un indirizzo sbagliato o dà risposte che non so leggere.", e);
        }
    }

    private static HttpRequestMessage OpenAiRequest(ModConfig config, byte[] wav, string? language, IReadOnlyList<string> names)
    {
        var form = new MultipartFormDataContent { { WavContent(wav), "file", "voce.wav" }, { new StringContent(config.SpeechModel), "model" } };
        if (language is not null)
        {
            form.Add(new StringContent(language), "language");
        }

        if (GameWords.Prompt(language, names) is { Length: > 0 } prompt)
        {
            form.Add(new StringContent(prompt), "prompt");
        }

        var request = new HttpRequestMessage(HttpMethod.Post, Address(config, "/audio/transcriptions")) { Content = form };
        if (config.SpeechKey.Length > 0)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.SpeechKey);
        }

        return request;
    }

    private static HttpRequestMessage DeepgramRequest(ModConfig config, byte[] wav, string? language, IReadOnlyList<string> names)
    {
        var query = $"/listen?model={Uri.EscapeDataString(config.SpeechModel)}&punctuate=true&{(language is null ? "detect_language=true" : $"language={language}")}";
        // Older models refuse it
        if (config.SpeechModel.StartsWith("nova-3", StringComparison.OrdinalIgnoreCase))
        {
            query += string.Concat(GameWords.Terms(language, names).Select(term => "&keyterm=" + Uri.EscapeDataString(term)));
        }

        var request = new HttpRequestMessage(HttpMethod.Post, Address(config, query)) { Content = WavContent(wav) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Token", config.SpeechKey);
        return request;
    }

    private static string Address(ModConfig config, string path) => config.SpeechUrl.Trim().TrimEnd('/') + path;

    private static ByteArrayContent WavContent(byte[] wav) => new(wav) { Headers = { ContentType = new MediaTypeHeaderValue("audio/wav") } };

    /// <summary>Finds the samples of a 16 kHz mono 16-bit WAV.</summary>
    private static ReadOnlyMemory<byte> ReadPcm(byte[] wav)
    {
        var bytes = wav.AsSpan();
        if (bytes.Length < 12 || !bytes[..4].SequenceEqual("RIFF"u8) || !bytes[8..12].SequenceEqual("WAVE"u8))
        {
            throw new AiException("La registrazione non è un file WAV.");
        }

        var rightFormat = false;
        for (long at = 12; at + 8 <= bytes.Length; )
        {
            var chunk = bytes[(int)at..];
            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            var available = (int)Math.Min(size, chunk.Length - 8);
            if (chunk[..4].SequenceEqual("fmt "u8) && available >= 16)
            {
                rightFormat =
                    BinaryPrimitives.ReadUInt16LittleEndian(chunk[10..]) == 1
                    && BinaryPrimitives.ReadInt32LittleEndian(chunk[12..]) == SampleRate
                    && BinaryPrimitives.ReadUInt16LittleEndian(chunk[22..]) == 16;
            }
            else if (chunk[..4].SequenceEqual("data"u8) && rightFormat)
            {
                return wav.AsMemory((int)at + 8, available & ~1);
            }

            at += 8 + size + (size & 1);
        }

        throw new AiException("La registrazione deve essere WAV a 16 kHz, mono, 16 bit.");
    }

    private static int Peak(ReadOnlySpan<byte> pcm)
    {
        var peak = 0;
        for (var i = 0; i < pcm.Length; i += 2)
        {
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(pcm[i..])));
        }

        return peak;
    }

    private static float[] ToSamples(ReadOnlySpan<byte> pcm)
    {
        // Whisper needs at least one second, so a short "fermo!" is padded with silence
        var samples = new float[Math.Max(pcm.Length / 2, SampleRate + SampleRate / 10)];
        for (var i = 0; i < pcm.Length / 2; i++)
        {
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm[(i * 2)..]) / 32768f;
        }

        return samples;
    }

    [GeneratedRegex("^[a-z]{2}$")]
    private static partial Regex LanguageCode();

    [GeneratedRegex(@"(\b\w.{1,40}?)\1{5,}", RegexOptions.IgnoreCase)]
    private static partial Regex Loop();

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*")]
    private static partial Regex SoundNote();
}
