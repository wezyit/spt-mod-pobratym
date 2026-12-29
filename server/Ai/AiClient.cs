using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SPTarkov.DI.Annotations;

namespace Pobratym;

public sealed record ChatTurn(string Role, string Content);

/// <summary>A failure whose message can be shown to the player as it is.</summary>
public sealed class AiException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The one connection to the AI, shared by every feature of the mod. It knows nothing about traders:
/// inject it together with <see cref="ConfigStore"/> and pass your own system prompt.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class AiClient
{
    private const int MaxReplyLength = 1200;
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public async Task<string> AskAsync(ModConfig config, string system, IEnumerable<ChatTurn> turns, bool json = false)
    {
        if (config.KeyMissing)
        {
            throw new AiException("Manca la chiave API. Inseriscila nel pannello di Pobratym.");
        }

        if (config.Provider == AiProvider.Claude)
        {
            return Clean(await ClaudeApi.AskAsync(config, system, turns, json), json);
        }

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
                    JsonSerializer.Serialize(BuildBody(config, messages, ollama, json)),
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

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Clamp(config.TimeoutSeconds, 5, 600)));
        try
        {
            using var response = await _http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiException(ExplainStatus((int)response.StatusCode, body, config));
            }

            return Clean(ReadReply(body, ollama), json);
        }
        catch (OperationCanceledException e)
        {
            throw new AiException($"L'AI non ha risposto entro {config.TimeoutSeconds} secondi.", e);
        }
        catch (HttpRequestException e)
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

    private static Dictionary<string, object> BuildBody(ModConfig config, object messages, bool ollama, bool json)
    {
        var body = new Dictionary<string, object> { ["model"] = config.Model, ["messages"] = messages, ["stream"] = false };
        if (ollama)
        {
            // Keeps reasoning models from spending a minute before a two-line reply
            body["think"] = false;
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
            404 when config.Provider == AiProvider.Ollama =>
                $"Il modello {config.Model} non è installato in Ollama. Scaricalo con: ollama pull {config.Model}",
            429 => "Il servizio AI ha raggiunto il limite di richieste o di credito.",
            _ => $"Il servizio AI ha risposto con l'errore {status}: {(body.Length > 200 ? body[..200] : body)}",
        };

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
