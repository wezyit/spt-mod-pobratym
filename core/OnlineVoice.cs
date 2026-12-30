using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pobratym;

/// <summary>The service refused or did not answer: another voice can say the line.</summary>
/// <param name="pause">How long it is better not to ask again.</param>
internal sealed class OnlineVoiceException(string message, TimeSpan pause, Exception? inner = null) : Exception(message, inner)
{
    public TimeSpan Pause => pause;
}

/// <summary>Asks ElevenLabs or Gemini to speak a line, and gives the sound while it arrives.</summary>
internal sealed class OnlineVoice
{
    /// <summary>Both services give raw samples at this rate to every account.</summary>
    private const int SampleRate = 24000;

    /// <summary>A tenth of a second: less would only make more work.</summary>
    private const int PieceBytes = SampleRate / 10 * 2;

    private static readonly TimeSpan FirstSound = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan NextSound = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShortPause = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongPause = TimeSpan.FromMinutes(10);

    /// <summary>ElevenLabs' price for its v4 Turbo, directions in brackets included; subscriptions pay with credits instead.</summary>
    private const double DollarsPerCharacter = 0.04 / 1000;

    private readonly HttpClient _http = new(new SocketsHttpHandler { PooledConnectionIdleTimeout = TimeSpan.FromMinutes(10) }) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly GeminiVoices _designed;

    public OnlineVoice() => _designed = new GeminiVoices(_http);

    /// <summary>Opens the connection before the line is ready. Sends no key.</summary>
    public async Task ConnectAsync(ModConfig config)
    {
        try
        {
            using var timeout = new CancellationTokenSource(FirstSound);
            using var request = new HttpRequestMessage(HttpMethod.Head, Address(config, "/"));
            using var answer = await _http.SendAsync(request, timeout.Token);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or UriFormatException or InvalidOperationException or NotSupportedException)
        {
            // The line itself will tell what is wrong
        }
    }

    public async IAsyncEnumerable<SpokenPiece> SpeakAsync(ModConfig config, NpcVoice voice, SpokenText text, string language, string? character, [EnumeratorCancellation] CancellationToken stop)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
        patience.CancelAfter(FirstSound);
        var gemini = config.Voice == VoiceProvider.Gemini;
        var said = text.Marked;
        using var request = gemini ? Gemini(config, voice, text, character) : ElevenLabs(config, voice, text, language, character, out said);
        using var response = await Try(config, stop, () => _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, patience.Token));
        if (!response.IsSuccessStatusCode)
        {
            throw Refusal(config, response.StatusCode, await Try(config, stop, () => response.Content.ReadAsStringAsync(patience.Token)));
        }

        await using var body = await Try(config, stop, () => response.Content.ReadAsStreamAsync(patience.Token));
        using var lines = gemini ? new StreamReader(body, Encoding.UTF8) : null;
        var waiting = new List<byte>();
        var buffer = new byte[16 * 1024];
        var sent = 0L;
        try
        {
            for (var over = false; !over;)
            {
                if (lines != null)
                {
                    var line = await Try(config, stop, () => lines.ReadLineAsync(patience.Token).AsTask());
                    over = line is null;
                    waiting.AddRange(line is null ? [] : ReadGemini(line));
                }
                else
                {
                    var read = await Try(config, stop, () => body.ReadAsync(buffer, patience.Token).AsTask());
                    over = read == 0;
                    waiting.AddRange(buffer.AsSpan(0, read));
                }

                // A sample is two bytes, and the network may cut it in half
                var ready = waiting.Count & ~1;
                if (ready >= PieceBytes || (over && ready > 0))
                {
                    patience.CancelAfter(NextSound);
                    var piece = new SpokenPiece(ToSamples(waiting, ready), SampleRate);
                    waiting.RemoveRange(0, ready);
                    sent += piece.Samples.Length;
                    yield return piece;
                }
            }
        }
        finally
        {
            // Also when nobody listens to the end: it is paid all the same
            if (sent > 0)
            {
                var seconds = (double)sent / SampleRate;
                var characters = response.Headers.TryGetValues("character-cost", out var costs) && long.TryParse(costs.First(), out var cost) ? cost : said.Length;
                VoiceBill.Add(characters, seconds, gemini ? seconds * GeminiDollarsPerSecond : said.Length * DollarsPerCharacter);
            }
        }

        if (sent == 0)
        {
            throw new OnlineVoiceException($"{NameOf(config)} ha risposto senza audio.", ShortPause);
        }
    }

    /// <summary>25 tokens a second at 9 dollars per million, which doubles with 2027.</summary>
    private static double GeminiDollarsPerSecond => 25 * (DateTime.UtcNow.Year < 2027 ? 9 : 18) / 1_000_000.0;

    private static HttpRequestMessage ElevenLabs(ModConfig config, NpcVoice voice, SpokenText text, string language, string? character, out string said)
    {
        // The service's guide asks for "strong", but only the sounds of Accent are heard for sure
        var accent = language == voice.Native ? "" : $"[strong {VoiceCast.Nation(voice.Native)} accent] ";
        var style = text.Style.Length > 0 ? $"[{text.Style}] " : "";
        var words = Accent.Has(voice.Native, language) ? Accent.Italian(text.Marked, voice.Native) : text.Marked;
        said = $"{accent}[{VoiceCast.Manner(voice, character)}] {style}{words}";
        return Post(config, $"/v1/text-to-speech/{VoiceCast.ElevenLabsVoice(voice, character)}/stream?output_format=pcm_{SampleRate}", "xi-api-key", new
        {
            text = said,
            model_id = config.VoiceModel,
            language_code = language,
            // The least stable is the one that acts the most
            voice_settings = new { stability = 0.0 },
        });
    }

    private HttpRequestMessage Gemini(ModConfig config, NpcVoice voice, SpokenText text, string? character)
    {
        // Until the voice made for this character exists, a ready one does its best with the accent
        var designed = _designed.Find(config, voice, character);
        var style = string.Join(", ", new[]
        {
            text.Style,
            VoiceCast.Style(voice, character),
            designed is null ? $"strong {VoiceCast.Nation(voice.Native)} accent" : "",
        }.Where(part => part.Length > 0));
        // Its sounds go in angle brackets
        var words = SpokenText.Bracket().Replace(text.Marked, "<$1>");
        return Post(config, "/v1beta/interactions", "x-goog-api-key", new
        {
            model = config.VoiceModel,
            input = new[]
            {
                new
                {
                    type = "user_input",
                    content = new[] { new { type = "text", text = words, annotations = style.Length > 0 ? new[] { new { type = "speech_metadata", style } } : [] } },
                },
            },
            response_format = new { type = "audio", mime_type = "audio/l16", sample_rate = SampleRate },
            generation_config = new { speech_config = new[] { new { voice = designed ?? VoiceCast.GeminiVoice(voice) } } },
            stream = true,
        });
    }

    /// <summary>The sound in one line of Gemini's stream, if there is any.</summary>
    private static byte[] ReadGemini(string line)
    {
        if (!line.StartsWith("data:", StringComparison.Ordinal) || line[5..].Trim() is "" or "[DONE]")
        {
            return [];
        }

        try
        {
            using var json = JsonDocument.Parse(line[5..]);
            if (json.RootElement.TryGetProperty("error", out var error))
            {
                throw new OnlineVoiceException("Gemini si è interrotto: " + Short(error.ToString()), ShortPause);
            }

            return json.RootElement.TryGetProperty("delta", out var delta)
                && delta.TryGetProperty("type", out var type) && type.GetString() == "audio"
                && delta.TryGetProperty("data", out var data) ? data.GetBytesFromBase64() : [];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            throw new OnlineVoiceException("Gemini ha dato una risposta che non so leggere.", ShortPause, e);
        }
    }

    internal static HttpRequestMessage Post(ModConfig config, string path, string keyHeader, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Address(config, path))
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        request.Headers.TryAddWithoutValidation(keyHeader, config.VoiceKey);
        return request;
    }

    private static string Address(ModConfig config, string path) => config.VoiceUrl.Trim().TrimEnd('/') + path;

    private static string NameOf(ModConfig config) => config.Voice.ToString();

    private static OnlineVoiceException Refusal(ModConfig config, HttpStatusCode status, string body)
    {
        var name = NameOf(config);
        // ElevenLabs answers 401 also when the credit is over
        var noCredit = body.Contains("quota_exceeded", StringComparison.Ordinal) || status == HttpStatusCode.PaymentRequired;
        return (int)status switch
        {
            _ when noCredit => new($"{name}: il credito è finito.", LongPause),
            401 or 403 => new($"{name} ha rifiutato la chiave, o la chiave non ha il permesso di creare voci.", LongPause),
            400 when body.Contains("API key", StringComparison.OrdinalIgnoreCase) => new($"{name} ha rifiutato la chiave.", LongPause),
            429 when body.Contains("PerDay", StringComparison.OrdinalIgnoreCase) || body.Contains("per day", StringComparison.OrdinalIgnoreCase) || body.Contains("per_day", StringComparison.OrdinalIgnoreCase)
                => new($"{name} ha raggiunto il limite di battute per oggi.", TimeSpan.FromMinutes(30)),
            429 => new($"{name} ha raggiunto il limite di richieste.", TimeSpan.FromMinutes(1)),
            404 => new($"{name} non conosce il modello {config.VoiceModel} o questa voce.", ShortPause),
            var other => new($"{name} ha risposto con l'errore {other}: {Short(body)}", ShortPause),
        };
    }

    private static string Short(string text) => text.Length > 200 ? text[..200] : text;

    private static async Task<T> Try<T>(ModConfig config, CancellationToken stop, Func<Task<T>> work)
    {
        try
        {
            return await work();
        }
        catch (OperationCanceledException e) when (!stop.IsCancellationRequested)
        {
            throw new OnlineVoiceException($"{NameOf(config)} ci mette troppo a rispondere.", ShortPause, e);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw new OnlineVoiceException($"Non riesco a contattare {NameOf(config)}.", ShortPause, e);
        }
        catch (Exception e) when (e is UriFormatException or InvalidOperationException or NotSupportedException)
        {
            throw new OnlineVoiceException($"L'indirizzo delle voci non è valido: {config.VoiceUrl}", LongPause, e);
        }
    }

    private static float[] ToSamples(List<byte> bytes, int length)
    {
        var samples = new float[length / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(bytes[i * 2] | bytes[i * 2 + 1] << 8) / 32768f;
        }

        return samples;
    }
}

/// <summary>The voices that Gemini has made for us out of a description. They stay in the player's Google project for a year.</summary>
internal sealed class GeminiVoices(HttpClient http)
{
    private readonly Lock _lock = new();
    private readonly HashSet<string> _asked = [];
    private Dictionary<string, string>? _ids;

    private static string FilePath => Path.Combine(ConfigStore.ModFolder, "voci-gemini.json");

    /// <summary>The voice's id. Null when it doesn't exist yet: then it is asked for, once, and will serve the next lines.</summary>
    public string? Find(ModConfig config, NpcVoice voice, string? character)
    {
        var description = VoiceCast.Describe(voice, character);
        // Another key may belong to another project, which doesn't have the same voices
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{config.VoiceKey}|{config.VoiceModel}|{voice.Name}|{description}")))[..24];
        lock (_lock)
        {
            _ids ??= Load();
            if (_ids.TryGetValue(name, out var id))
            {
                return id;
            }

            if (_asked.Add(name))
            {
                _ = MakeAsync(config, voice, description, name);
            }

            return null;
        }
    }

    private async Task MakeAsync(ModConfig config, NpcVoice voice, string description, string name)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            using var request = OnlineVoice.Post(config, "/v1beta/voices", "x-goog-api-key", new
            {
                store = true,
                voice = new
                {
                    model = config.VoiceModel,
                    type = "prompted",
                    display_name = "Pobratym " + voice.Name,
                    gender = voice.Male ? "male" : "female",
                    language_code = voice.Native switch { "ru" => "ru-RU", "uk" => "uk-UA", "it" => "it-IT", "es" => "es-ES", "fr" => "fr-FR", "pt" => "pt-BR", _ => "en-US" },
                    prompted = new { input = description },
                },
            });
            using var response = await http.SendAsync(request, timeout.Token);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            var id = json.RootElement.GetProperty("id").GetString()!;
            lock (_lock)
            {
                _ids![name] = id;
                File.WriteAllText(FilePath, JsonSerializer.Serialize(_ids));
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // The ready voice goes on serving; it is tried again when the program restarts
        }
    }

    private static Dictionary<string, string> Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? [] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
