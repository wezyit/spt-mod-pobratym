using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pobratym;

public sealed record ChatTurn(string Role, string Content);

/// <summary>A failure whose message can be shown to the player as it is.</summary>
public sealed class AiException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The one connection to the AI, shared by every feature of the mod. It knows nothing about traders:
/// inject it together with <see cref="ConfigStore"/> and pass your own system prompt.
/// </summary>
public sealed partial class AiClient
{
    private const int MaxReplyLength = 1200;
    private readonly HttpClient _http = new(new SocketsHttpHandler { PooledConnectionIdleTimeout = TimeSpan.FromMinutes(10) }) { Timeout = Timeout.InfiniteTimeSpan };
    private (string Url, string Model)? _loaded;
    private DateTime _connected;

    /// <param name="heard">Given the answer piece by piece while the AI writes it, with nothing cleaned up.</param>
    /// <param name="stop">Ends the request, so that nobody pays for words that nobody will read.</param>
    public async Task<string> AskAsync(ModConfig config, string system, IEnumerable<ChatTurn> turns, bool json = false, Action<string>? heard = null, CancellationToken stop = default)
    {
        Power.Require();
        if (config.KeyMissing)
        {
            throw new AiException("Manca la chiave API. Inseriscila nel pannello di Pobratym.");
        }

        if (config.Provider == AiProvider.Claude)
        {
            return Clean(await ClaudeApi.AskAsync(config, system, turns, json, heard, stop), json);
        }

        if (config.Provider == AiProvider.Ollama && _loaded is null && await OllamaMemory.FindAsync(config.Url, config.Model, TimeSpan.FromSeconds(2)) is null)
        {
            // This question makes Ollama load it; a model that was already there belongs to some other program
            _loaded = (config.Url, config.Model);
        }

        try
        {
            return await AskOverHttpAsync(config, system, turns, json, false, heard, stop);
        }
        catch (JsonModeRefusedException)
        {
            // Not every service knows OpenAI's JSON mode; the system prompt already asks for JSON in words
            return Clean(await AskOverHttpAsync(config, system, turns, false, true, heard, stop), true);
        }
    }

    /// <summary>Opens the connection while the player's words are still being transcribed: the question will find it ready.</summary>
    public async Task ConnectAsync(ModConfig config)
    {
        if (Power.Off || config.KeyMissing || config.Provider == AiProvider.Ollama || DateTime.UtcNow - _connected < TimeSpan.FromSeconds(3))
        {
            return;
        }

        _connected = DateTime.UtcNow;
        try
        {
            if (config.Provider == AiProvider.Claude)
            {
                await ClaudeApi.ConnectAsync(config);
                return;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var request = new HttpRequestMessage(HttpMethod.Head, config.Url.Trim());
            using var answer = await _http.SendAsync(request, timeout.Token);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or UriFormatException or InvalidOperationException)
        {
            // The question itself will tell what is wrong
        }
    }

    /// <summary>Frees the memory of the model that this program made Ollama load.</summary>
    public async Task UnloadAsync()
    {
        if (_loaded is var (url, model))
        {
            _loaded = null;
            await OllamaMemory.UnloadAsync(url, model);
        }
    }

    private sealed class JsonModeRefusedException : Exception;

    private async Task<string> AskOverHttpAsync(ModConfig config, string system, IEnumerable<ChatTurn> turns, bool json, bool raw, Action<string>? heard, CancellationToken stop)
    {
        var baseUrl = config.Url.Trim().TrimEnd('/');
        var messages = new[] { new ChatTurn("system", system) }
            .Concat(turns)
            .Select(turn => new { role = turn.Role, content = turn.Content })
            .ToArray();

        var ollama = config.Provider == AiProvider.Ollama;
        HttpRequestMessage request;
        try
        {
            request = new HttpRequestMessage(HttpMethod.Post, baseUrl + (ollama ? "/api/chat" : "/chat/completions"))
            {
                // StringContent sends a Content-Length; JsonContent sends chunks, which some small AI servers can't read
                Content = new StringContent(
                    JsonSerializer.Serialize(BuildBody(config, messages, ollama, json, heard != null)),
                    Encoding.UTF8,
                    "application/json"
                ),
            };
        }
        catch (Exception e) when (e is UriFormatException or InvalidOperationException)
        {
            throw new AiException($"L'indirizzo dell'AI non è valido: {config.Url}", e);
        }

        if (!ollama && config.ApiKey.Length > 0)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(config.TimeoutSeconds, 5, 600)));
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.IsSuccessStatusCode && heard != null)
            {
                var streamed = await ReadStreamAsync(response, ollama, heard, timeout.Token);
                return raw ? streamed : Clean(streamed, json);
            }

            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                if (json && response.StatusCode == System.Net.HttpStatusCode.BadRequest && !IsKeyError(body))
                {
                    throw new JsonModeRefusedException();
                }

                throw new AiException(ExplainStatus((int)response.StatusCode, body, config));
            }

            var reply = ReadReply(body, ollama);
            return raw ? reply : Clean(reply, json);
        }
        catch (OperationCanceledException e) when (!stop.IsCancellationRequested)
        {
            throw new AiException($"L'AI non ha risposto entro {config.TimeoutSeconds} secondi.", e);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw new AiException(
                ollama
                    ? "Non riesco a contattare Ollama. Controlla che sia installato e avviato."
                    : $"Non riesco a contattare l'AI all'indirizzo {config.Url}.",
                e
            );
        }
        finally
        {
            request.Dispose();
        }
    }

    /// <summary>Ollama sends a JSON object per line; the others "data:" lines, the last of which is [DONE].</summary>
    private static async Task<string> ReadStreamAsync(HttpResponseMessage response, bool ollama, Action<string> heard, CancellationToken stop)
    {
        var reply = new StringBuilder();
        using var lines = new StreamReader(await response.Content.ReadAsStreamAsync(stop));
        while (await lines.ReadLineAsync(stop) is { } line)
        {
            if (!ollama)
            {
                line = line.StartsWith("data:", StringComparison.Ordinal) ? line[5..].Trim() : "";
            }

            if (line.Length > 0 && line != "[DONE]" && ReadPiece(line, ollama) is { Length: > 0 } piece)
            {
                reply.Append(piece);
                heard(piece);
            }
        }

        return reply.ToString();
    }

    private static string? ReadPiece(string line, bool ollama)
    {
        try
        {
            using var json = JsonDocument.Parse(line);
            if (json.RootElement.TryGetProperty("error", out var error))
            {
                throw new AiException("Il servizio AI si è interrotto: " + error);
            }

            JsonElement message;
            if (ollama)
            {
                message = json.RootElement.GetProperty("message");
            }
            else
            {
                // The last line may only hold the count of the tokens
                var choices = json.RootElement.GetProperty("choices");
                if (choices.GetArrayLength() == 0 || !choices[0].TryGetProperty("delta", out message))
                {
                    return null;
                }
            }

            return message.TryGetProperty("content", out var content) ? content.GetString() : null;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new AiException("Il servizio AI ha dato una risposta che non so leggere.", e);
        }
    }

    private static Dictionary<string, object> BuildBody(ModConfig config, object messages, bool ollama, bool json, bool stream)
    {
        var body = new Dictionary<string, object> { ["model"] = config.Model, ["messages"] = messages, ["stream"] = stream };
        if (ollama)
        {
            // Keeps reasoning models from spending a minute before a two-line reply
            body["think"] = false;
            // By default it forgets the model after five minutes, and loading it again takes longer than answering
            body["keep_alive"] = "20m";
        }

        if (json)
        {
            body[ollama ? "format" : "response_format"] = ollama ? "json" : new { type = "json_object" };
        }

        return body;
    }

    private static string ExplainStatus(int status, string body, ModConfig config) =>
        status switch
        {
            401 or 403 => "Il servizio AI ha rifiutato la chiave API.",
            // Gemini answers 400, not 401, to a wrong key
            400 when IsKeyError(body) => "Il servizio AI ha rifiutato la chiave API.",
            404 when config.Provider == AiProvider.Ollama =>
                $"Il modello {config.Model} non è installato in Ollama. Scaricalo con: ollama pull {config.Model}",
            404 => $"Il servizio AI non conosce il modello {config.Model}, o l'indirizzo è sbagliato.",
            429 => "Il servizio AI ha raggiunto il limite di richieste o di credito.",
            _ => $"Il servizio AI ha risposto con l'errore {status}: {(body.Length > 200 ? body[..200] : body)}",
        };

    private static bool IsKeyError(string body) => body.Contains("API key", StringComparison.OrdinalIgnoreCase);

    private static string ReadReply(string body, bool ollama)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var message = ollama
                ? json.RootElement.GetProperty("message")
                : json.RootElement.GetProperty("choices")[0].GetProperty("message");
            return message.GetProperty("content").GetString() ?? "";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new AiException("Il servizio AI ha dato una risposta che non so leggere.", e);
        }
    }

    private static string Clean(string reply, bool json)
    {
        reply = ThinkBlock().Replace(reply, "").Trim();
        if (json && reply.Length > 0)
        {
            return CodeFence().Replace(reply, "$1");
        }

        // The game shows chat text as is, so Markdown and rich-text tags would be visible or break the layout
        var text = reply.Replace("**", "").Replace("<", "‹").Replace(">", "›").Trim();
        if (text.Length == 0)
        {
            throw new AiException("L'AI ha dato una risposta vuota.");
        }

        return text.Length > MaxReplyLength ? text[..MaxReplyLength].TrimEnd() + "…" : text;
    }

    [GeneratedRegex("<think>.*?(</think>|$)", RegexOptions.Singleline)]
    private static partial Regex ThinkBlock();

    [GeneratedRegex("^```(?:json)?\\s*(.*?)\\s*```$", RegexOptions.Singleline)]
    private static partial Regex CodeFence();
}
