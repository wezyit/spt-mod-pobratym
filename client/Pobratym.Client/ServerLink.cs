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
public sealed record VoicesReply(string? Language, ServerVoice[]? Voices, string? Engine = null, bool Expressive = false, int Accent = 0);

/// <summary>What the player chose in the control panel for the raid.</summary>
public sealed record RaidSettings(string? RadioKey, string? TalkKey, bool MuteGameVoices, bool Subtitles = true, bool Enabled = true,
    string? MenuKey = "F8", bool AiReady = true, string? LowerKey = "U", int Aggressiveness = 30, string? MapKey = "M", int SavedLines = 1, string? Map = null, string? Level = null, bool Countdown = false, string? CopyWeaponKey = "F9", bool MateNames = false, Pobratym.Team.Population? Spawns = null);

/// <summary>What the player changes from the menu in raid. Null for what stays as it is.</summary>
public sealed record SettingsChange(bool? MuteGameVoices = null, bool? Subtitles = null, bool? Enabled = null, int? Aggressiveness = null);

/// <param name="Name">What the build is called in the panel.</param>
/// <param name="Known">There was already one just like it, and nothing was saved.</param>
/// <param name="Missing">What the weapon lacks to be used, if anything.</param>
public sealed record CopyReply(bool Ok, string? Name, bool Known, string? Missing, string? Error);

/// <param name="Place">The slots from the weapon to the part, such as "mod_reciever/mod_barrel".</param>
/// <param name="Item">Id of the part in the game's database.</param>
public sealed record WeaponPart(string Place, string Item);

/// <param name="Wanted">The player asked in the panel to be dressed.</param>
/// <param name="Done">It has been done, and the game must load the profile again.</param>
public sealed record WearReply(bool Wanted, bool Done, string? Message);

/// <summary>
/// Talks to the Pobratym server mod, which holds the AI settings and the player's key.
/// Never touches game objects, so it can run away from the game's main thread.
/// </summary>
public sealed class ServerLink
{
    // The server refuses longer sentences
    private const int MaxSpokenLength = 500;
    // Tells when another engine had to stand in for the chosen one
    private const string EngineHeader = "X-Pobratym-Engine";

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

    // A server from before these routes: the old ones do the same, all at once
    private static volatile bool _noTalkStream, _noSpeakStream;

    /// <summary>
    /// The same as <see cref="TalkAsync"/>, for an answer that is one JSON object: each field is handed over as soon as the AI has written it.
    /// </summary>
    /// <param name="field">Returns true when that is enough, and the rest isn't worth waiting for.</param>
    /// <returns>Ok also when it stopped halfway because it had enough.</returns>
    public async Task<ServerReply> TalkFieldsAsync(string system, string playerText, Func<string, JsonElement, Task<bool>> field, TimeSpan timeout)
    {
        if (!_noTalkStream)
        {
            using var cancel = new CancellationTokenSource(timeout);
            try
            {
                using var request = Client.CreateNewHttpRequest(HttpMethod.Post, "/pobratym/npc/talk/stream");
                var body = JsonSerializer.Serialize(new { system, messages = new[] { new { role = "user", text = playerText } }, json = true }, Json);
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                using var response = await Client.HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel.Token).ConfigureAwait(false);
                if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
                {
                    using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancel.Token).ConfigureAwait(false), Encoding.UTF8);
                    while (await reader.ReadLineAsync(cancel.Token).ConfigureAwait(false) is { } line)
                    {
                        if (line.Length == 0)
                        {
                            continue;
                        }

                        using var json = JsonDocument.Parse(line);
                        if (json.RootElement.TryGetProperty("ok", out _))
                        {
                            return json.RootElement.Deserialize<ServerReply>(Json)!;
                        }

                        if (json.RootElement.TryGetProperty("name", out var name) && json.RootElement.TryGetProperty("value", out var value)
                            && await field(name.GetString() ?? "", value.Clone()).ConfigureAwait(false))
                        {
                            return new ServerReply(true, null, null);
                        }
                    }

                    return new ServerReply(false, null, "La risposta dell'AI si è interrotta.");
                }

                _noTalkStream = true;
            }
            catch (OperationCanceledException)
            {
                return new ServerReply(false, null, "L'AI ci sta mettendo troppo.");
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or IOException)
            {
                return new ServerReply(false, null, "Il server non risponde come previsto: " + e.Message);
            }
        }

        var whole = await TalkAsync(system, playerText, timeout).ConfigureAwait(false);
        foreach (var (name, value) in whole is { Ok: true, Text: not null } ? AiReply.Fields(whole.Text) ?? [] : [])
        {
            if (await field(name, value).ConfigureAwait(false))
            {
                break;
            }
        }

        return whole;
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

    /// <summary>Whether there is equipment to put on the player; with <paramref name="now"/>, has it put on. Null when the server doesn't answer.</summary>
    public async Task<WearReply?> WearAsync(bool now, TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = Client.CreateNewHttpRequest(now ? HttpMethod.Post : HttpMethod.Get, "/pobratym/player/wear");
            using var response = await Client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? JsonSerializer.Deserialize<WearReply>(await response.Content.ReadAsStringAsync(cancel.Token).ConfigureAwait(false), Json) : null;
        }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Saves a weapon among the builds of the panel.</summary>
    public async Task<CopyReply> CopyWeaponAsync(string weapon, IEnumerable<WeaponPart> parts, TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = Client.CreateNewHttpRequest(HttpMethod.Post, "/pobratym/armory/copy");
            request.Content = new StringContent(JsonSerializer.Serialize(new { weapon, parts }, Json), Encoding.UTF8, "application/json");
            using var response = await Client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancel.Token).ConfigureAwait(false);
            return response.StatusCode == System.Net.HttpStatusCode.NotFound
                ? new CopyReply(false, null, false, null, "La parte server di Pobratym non è aggiornata.")
                : JsonSerializer.Deserialize<CopyReply>(body, Json) ?? new CopyReply(false, null, false, null, "Risposta vuota dal server.");
        }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException or JsonException)
        {
            Plugin.Logger.LogWarning($"The server did not save the weapon: {e.Message}");
            return new CopyReply(false, null, false, null, "Il server non risponde: riprova.");
        }
    }

    /// <summary>The player has shot a teammate: told again with the count so far, it stays one memory for each raid.</summary>
    public Task<ServerReply> RememberAsync(string mate, Grudge grudge) => SendAsync("/pobratym/team/grievance",
        new StringContent(JsonSerializer.Serialize(new { mate, grudge.Raid, grudge.Map, grudge.Hits, grudge.Killed, grudge.Part }, Json), Encoding.UTF8, "application/json"), TimeSpan.FromSeconds(10));

    /// <summary>The joke about that raid has been made once more.</summary>
    public Task<ServerReply> TeasedAsync(string mate, string raid) => SendAsync("/pobratym/team/teased",
        new StringContent(JsonSerializer.Serialize(new { mate, raid }, Json), Encoding.UTF8, "application/json"), TimeSpan.FromSeconds(10));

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

    /// <summary>Hands over the voice piece by piece, as it is made. Never on the main thread.</summary>
    /// <returns>Null when all went well, or what went wrong.</returns>
    public async Task<string?> SpeakAsync(Spoken phrase, Action<PcmSound> piece, TimeSpan timeout)
    {
        if (!_noSpeakStream)
        {
            using var cancel = new CancellationTokenSource(timeout);
            try
            {
                using var request = SpeakRequest("/pobratym/npc/speak/stream", phrase, false);
                using var response = await Client.HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel.Token).ConfigureAwait(false);
                if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
                {
                    if (response.Content.Headers.ContentType?.MediaType == "application/json" || !response.IsSuccessStatusCode)
                    {
                        return NoVoice(await response.Content.ReadAsByteArrayAsync(cancel.Token).ConfigureAwait(false), response.StatusCode);
                    }

                    return await ReadPiecesAsync(await response.Content.ReadAsStreamAsync(cancel.Token).ConfigureAwait(false),
                        sound => piece(sound with { Engine = EngineOf(response, phrase) }), cancel, timeout).ConfigureAwait(false);
                }

                _noSpeakStream = true;
            }
            catch (OperationCanceledException)
            {
                return "La voce ci sta mettendo troppo.";
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or IOException)
            {
                return "Il server non ha dato la voce: " + e.Message;
            }
        }

        var (wav, error) = await SpeakWavAsync(phrase, timeout, false).ConfigureAwait(false);
        if (wav != null && PcmSound.Decode(wav) is { } sound)
        {
            piece(sound with { Engine = phrase.Engine });
        }

        return error;
    }

    private static string EngineOf(HttpResponseMessage response, Spoken phrase) =>
        response.Headers.TryGetValues(EngineHeader, out var engines) && engines.FirstOrDefault() is { Length: > 0 } engine ? engine : phrase.Engine;

    private static async Task<string?> ReadPiecesAsync(Stream stream, Action<PcmSound> piece, CancellationTokenSource cancel, TimeSpan patience)
    {
        var reader = new WavReader();
        var waiting = new List<short>();
        var buffer = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancel.Token).ConfigureAwait(false)) > 0)
        {
            // A long line may take long, as long as it keeps coming
            cancel.CancelAfter(patience);
            waiting.AddRange(reader.Push(buffer.AsSpan(0, read)));
            // Crumbs would only cost time: a third of a second is enough to begin with
            if (reader.SampleRate > 0 && waiting.Count >= reader.SampleRate / 3)
            {
                piece(new PcmSound([.. waiting], reader.SampleRate));
                waiting.Clear();
            }
        }

        if (waiting.Count > 0)
        {
            piece(new PcmSound([.. waiting], reader.SampleRate));
        }

        return reader.IsWrong || reader.SampleRate == 0 ? "Il server ha dato una voce che non so leggere." : null;
    }

    private static HttpRequestMessage SpeakRequest(string path, Spoken phrase, bool background)
    {
        var request = Client.CreateNewHttpRequest(HttpMethod.Post, path);
        var body = JsonSerializer.Serialize(new
        {
            text = phrase.Text.Length > MaxSpokenLength ? phrase.Text[..MaxSpokenLength] : phrase.Text,
            lang = phrase.Language.ToLowerInvariant(),
            voice = phrase.Voice,
            speed = 1f,
            background,
            style = phrase.Style,
            character = phrase.Character,
        }, Json);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return request;
    }

    private static string NoVoice(byte[] answer, System.Net.HttpStatusCode code) =>
        JsonSerializer.Deserialize<ServerReply>(answer, Json)?.Error ?? $"Il server non ha dato la voce (codice {(int)code}).";

    /// <summary>The same voice as a file.</summary>
    /// <param name="background">True for what nobody is waiting for: answers go first.</param>
    public async Task<(byte[]? Wav, string? Error)> SpeakWavAsync(Spoken phrase, TimeSpan timeout, bool background)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var request = SpeakRequest("/pobratym/npc/speak", phrase, background);
            using var response = await Client.HttpClient.SendAsync(request, cancel.Token).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(cancel.Token).ConfigureAwait(false);
            if (background && EngineOf(response, phrase) is var engine && engine != phrase.Engine)
            {
                // Kept on disk, it would go on sounding like the other engine for ever
                return (null, $"The voice came from {engine} instead of {phrase.Engine}");
            }

            // What goes wrong comes back as JSON, often with status 200
            return PcmSound.Decode(bytes) != null ? (bytes, null) : (null, NoVoice(bytes, response.StatusCode));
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
