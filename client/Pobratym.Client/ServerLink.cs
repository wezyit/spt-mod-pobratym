using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Pobratym.Client.Voice;
using SPTushonka.Common.Http;

namespace Pobratym.Client;

public sealed record ServerReply(bool Ok, string? Text, string? Error);

/// <param name="Language">The player's, chosen in the control panel: two letters.</param>
public sealed record VoicesReply(string? Language, ServerVoice[]? Voices);

/// <summary>What the player chose in the control panel for the raid.</summary>
public sealed record RaidSettings(string? RadioKey, string? TalkKey, bool MuteGameVoices, bool Subtitles = true, bool Enabled = true,
    string? MenuKey = "F8", bool AiReady = true);

/// <summary>What the player changes from the menu in raid. Null for what stays as it is.</summary>
public sealed record SettingsChange(bool? MuteGameVoices = null, bool? Subtitles = null, bool? Enabled = null);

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
    // Asked for each time: at the game's start it may not exist yet
    private static SPTushonka.Common.Http.Client Client => RequestHandler.HttpClient;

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

    /// <summary>Null when the server doesn't answer.</summary>
    public Task<RaidSettings?> SettingsAsync(TimeSpan timeout) => GetAsync<RaidSettings>("/pobratym/npc/settings", timeout);

    public Task<ServerReply> ChangeSettingsAsync(SettingsChange change, TimeSpan timeout) =>
        SendAsync("/pobratym/npc/settings", new StringContent(JsonSerializer.Serialize(change, Json), Encoding.UTF8, "application/json"), timeout);

    /// <summary>Null when the server doesn't answer.</summary>
    public Task<VoicesReply?> VoicesAsync(TimeSpan timeout) => GetAsync<VoicesReply>("/pobratym/npc/voices", timeout);

    private static async Task<T?> GetAsync<T>(string path, TimeSpan timeout) where T : class
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = Client.CreateNewHttpRequest(HttpMethod.Get, path);
            using var response = await Client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(cancel.Token).ConfigureAwait(false), Json)
                : null;
        }
        catch (Exception)
        {
            // Asked every few seconds: whatever went wrong, the next time may go better
            return null;
        }
    }

    /// <summary>The teammates who take part in the raid.</summary>
    public async Task<TeamReply> TeamAsync(bool scav, TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = Client.CreateNewHttpRequest(HttpMethod.Get, "/pobratym/team" + (scav ? "?scav=true" : ""));
            using var response = await Client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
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
        var (wav, error) = await SpeakWavAsync(text, language, voice, timeout).ConfigureAwait(false);
        return (wav == null ? null : PcmSound.Decode(wav), error);
    }

    /// <summary>The same voice as a file.</summary>
    public async Task<(byte[]? Wav, string? Error)> SpeakWavAsync(string text, string language, string voice, TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = Client.CreateNewHttpRequest(HttpMethod.Post, "/pobratym/npc/speak");
            var body = JsonSerializer.Serialize(new { text = text.Length > MaxSpokenLength ? text[..MaxSpokenLength] : text, lang = language.ToLowerInvariant(), voice, speed = 1f }, Json);
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await Client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(cancel.Token).ConfigureAwait(false);
            // What goes wrong comes back as JSON, often with status 200
            return PcmSound.Decode(bytes) != null
                ? (bytes, null)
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
            using var request = Client.CreateNewHttpRequest(HttpMethod.Post, path);
            request.Content = content;
            using var response = await Client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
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
