using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Pobratym.Client.Team;
using Pobratym.Client.Voice;
using SPTushonka.Common.Http;

namespace Pobratym.Client;

public sealed record ServerReply(bool Ok, string? Text, string? Error);

/// <summary>
/// Talks to the Pobratym server mod, which holds the AI settings and the player's key.
/// Never touches game objects, so it can run away from the game's main thread.
/// </summary>
public sealed class ServerLink
{
    // The server refuses longer sentences
    private const int MaxSpokenLength = 500;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // SPT's own client: it already accepts the local server's self-made certificate and sends the profile cookie
    private readonly SPTushonka.Common.Http.Client _client = RequestHandler.HttpClient;

    public Task<ServerReply> TranscribeAsync(byte[] wav, string language, TimeSpan timeout)
    {
        var content = new ByteArrayContent(wav);
        content.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        return SendAsync("/pobratym/npc/transcribe?lang=" + Uri.EscapeDataString(language), content, timeout);
    }

    public Task<ServerReply> TalkAsync(string system, string playerText, TimeSpan timeout)
    {
        var body = JsonSerializer.Serialize(new { system, messages = new[] { new { role = "user", text = playerText } }, json = true }, Json);
        return SendAsync("/pobratym/npc/talk", new StringContent(body, Encoding.UTF8, "application/json"), timeout);
    }

    /// <summary>The teammates who take part in the raid.</summary>
    public async Task<TeamReply> TeamAsync(TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = _client.CreateNewHttpRequest(HttpMethod.Get, "/pobratym/team");
            using var response = await _client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancel.Token).ConfigureAwait(false);
            return response.StatusCode == System.Net.HttpStatusCode.NotFound
                ? new TeamReply(false, null, "La parte server di Pobratym non è installata o non è aggiornata.")
                : JsonSerializer.Deserialize<TeamReply>(body, Json) ?? new TeamReply(false, null, "Risposta vuota dal server.");
        }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException or JsonException)
        {
            return new TeamReply(false, null, "Il server non ha dato l'elenco dei compagni: " + e.Message);
        }
    }

    /// <summary>Gives either the voice or the reason why there is none.</summary>
    public async Task<(PcmSound? Sound, string? Error)> SpeakAsync(string text, string language, string voice, TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = _client.CreateNewHttpRequest(HttpMethod.Post, "/pobratym/npc/speak");
            var body = JsonSerializer.Serialize(new { text = text.Length > MaxSpokenLength ? text[..MaxSpokenLength] : text, lang = language.ToLowerInvariant(), voice, speed = 1f }, Json);
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await _client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(cancel.Token).ConfigureAwait(false);
            // What goes wrong comes back as JSON, often with status 200
            return PcmSound.Decode(bytes) is { } sound
                ? (sound, null)
                : (null, JsonSerializer.Deserialize<ServerReply>(bytes, Json)?.Error ?? $"Il server non ha dato la voce (codice {(int)response.StatusCode}).");
        }
        catch (OperationCanceledException)
        {
            return (null, "La voce ci sta mettendo troppo.");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return (null, "Il server non ha dato la voce: " + e.Message);
        }
    }

    private async Task<ServerReply> SendAsync(string path, HttpContent content, TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = _client.CreateNewHttpRequest(HttpMethod.Post, path);
            request.Content = content;
            using var response = await _client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancel.Token).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new ServerReply(false, null, "La parte server di Pobratym non è installata o non è aggiornata.");
            }

            return JsonSerializer.Deserialize<ServerReply>(body, Json) ?? new ServerReply(false, null, "Risposta vuota dal server.");
        }
        catch (OperationCanceledException)
        {
            return new ServerReply(false, null, "L'AI ci sta mettendo troppo.");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return new ServerReply(false, null, "Il server non risponde come previsto: " + e.Message);
        }
    }
}
