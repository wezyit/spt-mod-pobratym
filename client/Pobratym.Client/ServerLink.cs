using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SPTushonka.Common.Http;

namespace Pobratym.Client;

public sealed record ServerReply(bool Ok, string? Text, string? Error);

/// <summary>
/// Talks to the Pobratym server mod, which holds the AI settings and the player's key.
/// Never touches game objects, so it can run away from the game's main thread.
/// </summary>
public sealed class ServerLink
{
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
