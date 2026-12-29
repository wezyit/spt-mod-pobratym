using System.Buffers.Binary;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SPTarkov.DI.Annotations;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Pobratym;

/// <summary>Turns the player's voice into text, on the PC or through the online service.</summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class SpeechClient
{
    /// <summary>Fifteen seconds of 16 kHz mono 16-bit audio, with some room for the header.</summary>
    public const int MaxWavBytes = 500_000;

    // installer/installa.ps1 downloads the same file
    private const string ModelFile = "ggml-small-q5_1.bin";
    private const string ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + ModelFile;
    private const string ModelHash = "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb";
    private const int SampleRate = 16000;

    /// <summary>Below this level (of 32768) a recording holds only background noise, where Whisper invents words.</summary>
    private const int SilencePeak = 500;

    private static string ModelPath => Path.Combine(ConfigStore.ModFolder, ModelFile);
    public static bool LocalModelReady => File.Exists(ModelPath);

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly SemaphoreSlim _local = new(1, 1);
    private readonly SemaphoreSlim _download = new(1, 1);
    private WhisperFactory? _whisper;

    public async Task<string> TranscribeAsync(ModConfig config, byte[] wav, string? language)
    {
        var pcm = ReadPcm(wav);
        if (Peak(pcm.Span) < SilencePeak)
        {
            return "";
        }

        language = language is not null && LanguageCode().IsMatch(language) ? language : null;
        var text = config.Speech == SpeechProvider.Online
            ? await TranscribeOnlineAsync(config, wav, language)
            : await TranscribeLocallyAsync(pcm, language);

        // Whisper describes sounds in brackets, such as [Musica] or (applausi)
        return SoundNote().Replace(text, "").Trim();
    }

    public async Task DownloadLocalModelAsync()
    {
        await _download.WaitAsync();
        var partial = ModelPath + ".part";
        try
        {
            if (LocalModelReady)
            {
                return;
            }

            await using (var source = await _http.GetStreamAsync(ModelUrl))
            await using (var target = File.Create(partial))
            {
                await source.CopyToAsync(target);
            }

            await using (var file = File.OpenRead(partial))
            {
                if (!Convert.ToHexString(await SHA256.HashDataAsync(file)).Equals(ModelHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new AiException("Il modello vocale scaricato è danneggiato. Riprova.");
                }
            }

            File.Move(partial, ModelPath);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw new AiException($"Non riesco a scaricare il modello vocale: {e.Message}", e);
        }
        finally
        {
            File.Delete(partial);
            _download.Release();
        }
    }

    private async Task<string> TranscribeLocallyAsync(ReadOnlyMemory<byte> pcm, string? language)
    {
        if (!LocalModelReady)
        {
            throw new AiException("Manca il modello vocale. Scaricalo dal pannello di Pobratym.");
        }

        await _local.WaitAsync();
        try
        {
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
                .WithAudioContextSize(steps);
            await using var processor = (language is null ? builder.WithLanguageDetection() : builder.WithLanguage(language)).Build();
            var text = new StringBuilder();
            await foreach (var segment in processor.ProcessAsync(samples))
            {
                text.Append(segment.Text);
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

    private async Task<string> TranscribeOnlineAsync(ModConfig config, byte[] wav, string? language)
    {
        if (config.Provider != AiProvider.OpenAiCompatible)
        {
            throw new AiException("Il servizio scelto non trascrive la voce. Nel pannello di Pobratym scegli Whisper sul PC.");
        }

        if (config.KeyMissing)
        {
            throw new AiException("Manca la chiave API. Inseriscila nel pannello di Pobratym.");
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            using var form = new MultipartFormDataContent();
            var audio = new ByteArrayContent(wav);
            audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(audio, "file", "voce.wav");
            form.Add(new StringContent(config.SpeechModel), "model");
            if (language is not null)
            {
                form.Add(new StringContent(language), "language");
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, config.Url.Trim().TrimEnd('/') + "/audio/transcriptions") { Content = form };
            if (config.ApiKey.Length > 0)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);
            }

            using var response = await _http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiException(
                    (int)response.StatusCode switch
                    {
                        401 or 403 => "Il servizio AI ha rifiutato la chiave API.",
                        404 => "Il servizio AI non trascrive la voce, o non conosce questo modello vocale.",
                        429 => "Il servizio AI ha raggiunto il limite di richieste o di credito.",
                        var status => $"La trascrizione ha risposto con l'errore {status}.",
                    }
                );
            }

            using var json = JsonDocument.Parse(body);
            return json.RootElement.GetProperty("text").GetString() ?? "";
        }
        catch (OperationCanceledException e)
        {
            throw new AiException("La trascrizione non ha risposto entro 30 secondi.", e);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or UriFormatException)
        {
            throw new AiException("Non riesco a usare la trascrizione del servizio AI.", e);
        }
    }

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

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*")]
    private static partial Regex SoundNote();
}
