using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;

namespace Pobratym;

public sealed record TalkMessage(string Role, string Text);

/// <param name="System">Who the NPC is and how it must answer.</param>
/// <param name="Messages">The conversation, oldest first. Role is "user" (the player) or "assistant" (the NPC).</param>
/// <param name="Json">True to make the model answer with one JSON object, described in <paramref name="System"/>.</param>
public sealed record TalkRequest(string System, List<TalkMessage> Messages, bool Json = false);

public sealed record TalkResponse(bool Ok, string? Text, string? Error);

/// <param name="Lang">Language of the text, such as "it". When missing, the player's language.</param>
/// <param name="Voice">A name from GET voices. A voice speaks other languages with the accent of its own.</param>
/// <param name="Style">How to say it, in English, such as "shouting, panicked". Not needed when the text begins with it in brackets.</param>
/// <param name="Character">The game's name for the kind of character, such as "assault" or "bossKilla", or "mate".</param>
/// <param name="Background">True for a line prepared in advance: those that somebody is waiting for go first.</param>
public sealed record SpeakRequest(string Text, string? Lang = null, string? Voice = null, float Speed = 1, bool Background = false, string? Style = null, string? Character = null);

/// <param name="Native">The NPC's own language: "en", "ru" or "uk" for the voices meant for raids.</param>
/// <param name="Languages">What it can be asked to speak.</param>
/// <param name="Ready">False while its model still has to be downloaded, or Pobratym is turned off.</param>
public sealed record VoiceInfo(string Name, string Native, bool Male, IReadOnlyList<string> Languages, bool Ready);

/// <param name="Language">The player's language: NPCs speak it to the player, and the player speaks it to them.</param>
/// <param name="Engine">Changes when the same voice begins to sound different, so that lines kept on disk can be made again.</param>
/// <param name="Expressive">True if the voices follow directions in brackets, such as "[whispering, scared]", at the beginning of a line.</param>
public sealed record VoicesResponse(string Language, IEnumerable<VoiceInfo> Voices, string Engine, bool Expressive, int Accent);

/// <summary>What the client plugin needs to know of the settings: nothing secret.</summary>
/// <param name="Enabled">False while the player has Pobratym turned off.</param>
/// <param name="Aggressiveness">As the level of difficulty wants it.</param>
/// <param name="Map">A <see cref="Pobratym.Team.MapRule"/>.</param>
/// <param name="Level">Its name, for the player to read.</param>
/// <param name="Countdown">Whether a talk shows the seconds left.</param>
/// <param name="Spawns">Who the player wants to meet in raid.</param>
/// <param name="AiReady">False when the chosen AI needs a key and there is none.</param>
public sealed record RaidSettings(string RadioKey, string TalkKey, bool MuteGameVoices, bool Subtitles, bool Enabled, string MenuKey, bool AiReady, string LowerKey, int Aggressiveness, string MapKey, int SavedLines, string Map, string Level, bool Countdown, string CopyWeaponKey, bool MateNames, Population Spawns);

/// <summary>What the player changes from the menu in raid; null for what stays as it is.</summary>
public sealed record SettingsChange(bool? MuteGameVoices = null, bool? Subtitles = null, bool? Enabled = null, int? Aggressiveness = null);

/// <summary>
/// Lets the client plugin use the AI chosen in the settings without ever seeing the player's key.
/// Plain JSON in and out, with none of the packing that the game's own routes use.
/// </summary>
[ApiController]
[Route("pobratym/npc")]
public sealed class NpcController(ConfigStore configStore, AiClient ai, SpeechClient speech, NpcSpeaker speaker, ModelMemory memory, SaveServer saves, ISptLogger<NpcController> logger) : ControllerBase
{
    [HttpGet("settings")]
    public RaidSettings Settings() =>
        // While Pobratym is off the plugin must neither listen nor silence the game's voices
        Power.Off ? new("", "", false, configStore.Current.Subtitles, false, configStore.Current.MenuKey, !configStore.Current.KeyMissing, configStore.Current.LowerKey, SquadProfiles.Difficulty.Current.Rules.Aggressiveness, configStore.Current.RaidMapKey, Math.Clamp(configStore.Current.SavedLines, 0, 2),
            SquadProfiles.Difficulty.Current.Rules.Map.ToString(), SquadProfiles.Difficulty.Current.Name, SquadProfiles.Difficulty.Current.Rules.Countdown, configStore.Current.CopyWeaponKey, SquadProfiles.Difficulty.Current.Rules.MateNames, SquadProfiles.Difficulty.Current.Spawns) :
        new(configStore.Current.RadioKey, configStore.Current.TalkKey, configStore.Current.MuteGameVoices, configStore.Current.Subtitles, true, configStore.Current.MenuKey, !configStore.Current.KeyMissing, configStore.Current.LowerKey, SquadProfiles.Difficulty.Current.Rules.Aggressiveness, configStore.Current.RaidMapKey, Math.Clamp(configStore.Current.SavedLines, 0, 2),
            SquadProfiles.Difficulty.Current.Rules.Map.ToString(), SquadProfiles.Difficulty.Current.Name, SquadProfiles.Difficulty.Current.Rules.Countdown, configStore.Current.CopyWeaponKey, SquadProfiles.Difficulty.Current.Rules.MateNames, SquadProfiles.Difficulty.Current.Spawns);

    [HttpPost("settings")]
    public ActionResult<TalkResponse> Change([FromBody] SettingsChange change)
    {
        if (!IsPlaying())
        {
            return Unauthorized(NotPlaying);
        }

        try
        {
            if (change.MuteGameVoices is not null || change.Subtitles is not null)
            {
                // The panel may have saved something else a moment ago
                configStore.ReloadIfChanged();
                configStore.Save(configStore.Current with
                {
                    MuteGameVoices = change.MuteGameVoices ?? configStore.Current.MuteGameVoices,
                    Subtitles = change.Subtitles ?? configStore.Current.Subtitles,
                });
            }

            if (change.Aggressiveness is { } wanted)
            {
                // With any other level, from here on the player makes their own rules
                SquadProfiles.Difficulty.Save(SquadProfiles.Difficulty.Current.With(rules => rules with { Aggressiveness = Math.Clamp(wanted, 0, 100) }));
            }

            if (change.Enabled is true)
            {
                Power.TurnOn();
            }
            else if (change.Enabled is false)
            {
                Power.TurnOff();
            }

            return new TalkResponse(true, null, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Warn("impostazione non salvata: " + e.Message);
            return Ok(new TalkResponse(false, null, "Il server non è riuscito a salvare l'impostazione: " + e.Message));
        }
    }

    [HttpPost("talk")]
    public async Task<ActionResult<TalkResponse>> Talk([FromBody] TalkRequest request)
    {
        if (!IsPlaying())
        {
            return Unauthorized(NotPlaying);
        }

        if (request.Messages.Count == 0 || request.Messages.Any(m => m.Role is not ("user" or "assistant")))
        {
            return BadRequest(new TalkResponse(false, null, "Serve almeno un messaggio, con ruolo user o assistant."));
        }

        try
        {
            var turns = request.Messages.Select(m => new ChatTurn(m.Role, m.Text));
            var times = new AiTimes();
            var text = await ai.AskAsync(configStore.Current, request.System, turns, request.Json);
            Log(times);
            return new TalkResponse(true, text, null);
        }
        catch (AiException e)
        {
            Warn($"NPC: {e.Message} {e.InnerException?.Message}");
            return new TalkResponse(false, null, e.Message);
        }
    }

    /// <summary>
    /// The same as talk, but with one JSON object per line: {"name", "value"} for each field of the AI's answer as soon
    /// as it is complete, then a <see cref="TalkResponse"/>. Closing the connection stops the AI.
    /// </summary>
    [HttpPost("talk/stream")]
    public async Task TalkStream([FromBody] TalkRequest request)
    {
        if (!IsPlaying() || request.Messages.Count == 0 || request.Messages.Any(m => m.Role is not ("user" or "assistant")))
        {
            Response.StatusCode = IsPlaying() ? StatusCodes.Status400BadRequest : StatusCodes.Status401Unauthorized;
            await Response.WriteAsJsonAsync(IsPlaying() ? new TalkResponse(false, null, "Serve almeno un messaggio, con ruolo user o assistant.") : NotPlaying);
            return;
        }

        Response.ContentType = "application/x-ndjson; charset=utf-8";
        var stop = HttpContext.RequestAborted;
        var lines = Channel.CreateUnbounded<object>();
        var times = new AiTimes();
        var asking = AskAsync();
        try
        {
            await foreach (var line in lines.Reader.ReadAllAsync(stop))
            {
                await Response.WriteAsync(JsonSerializer.Serialize(line, JsonSerializerOptions.Web) + "\n", stop);
                await Response.Body.FlushAsync(stop);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException)
        {
            // The plugin has the line it needs
        }

        await asking;
        Log(times);

        async Task AskAsync()
        {
            var fields = new JsonFields();
            try
            {
                var turns = request.Messages.Select(m => new ChatTurn(m.Role, m.Text));
                var text = await ai.AskAsync(configStore.Current, request.System, turns, request.Json, piece =>
                {
                    times.Received();
                    foreach (var (name, value) in request.Json ? fields.Add(piece) : [])
                    {
                        lines.Writer.TryWrite(new { name, value });
                    }
                }, stop);
                lines.Writer.TryWrite(new TalkResponse(true, text, null));
            }
            catch (AiException e)
            {
                Warn($"NPC: {e.Message} {e.InnerException?.Message}");
                lines.Writer.TryWrite(new TalkResponse(false, null, e.Message));
            }
            catch (OperationCanceledException)
            {
                // Nobody is listening any more
            }
            catch (Exception e)
            {
                logger.Error($"[Pobratym] NPC: {e}");
                lines.Writer.TryWrite(new TalkResponse(false, null, "L'AI non ha risposto per un errore imprevisto. I dettagli sono nel log del server."));
            }
            finally
            {
                lines.Writer.Complete();
            }
        }
    }

    /// <summary>Turns a short WAV recording (16 kHz, mono, 16-bit PCM) into text. An empty text means nobody spoke.</summary>
    [HttpPost("transcribe")]
    public async Task<ActionResult<TalkResponse>> Transcribe([FromQuery] string? lang)
    {
        if (!IsPlaying())
        {
            return Unauthorized(NotPlaying);
        }

        if (Request.ContentLength is not (> 0 and <= SpeechClient.MaxWavBytes))
        {
            return BadRequest(new TalkResponse(false, null, "La registrazione è vuota o supera i 15 secondi."));
        }

        try
        {
            using var wav = new MemoryStream();
            await Request.Body.CopyToAsync(wav);
            // These words are most likely for the AI
            _ = ai.ConnectAsync(configStore.Current);
            _ = speaker.ConnectAsync(configStore.Current);
            var clock = Stopwatch.StartNew();
            var text = await speech.TranscribeAsync(configStore.Current, wav.ToArray(), lang ?? configStore.Current.PlayerLanguage.Code, MateNames());
            Log($"trascrizione {configStore.Current.Speech}: {clock.Elapsed.TotalSeconds:0.00} s, per {wav.Length / 32000.0:0.0} s di voce");
            return new TalkResponse(true, text, null);
        }
        catch (AiException e)
        {
            Warn($"Voce: {e.Message} {e.InnerException?.Message}");
            return new TalkResponse(false, null, e.Message);
        }
    }

    /// <summary>Of the teammates who enter the raids, as a PMC or as a scav.</summary>
    private static IReadOnlyList<string> MateNames()
    {
        try
        {
            var squad = SquadProfiles.File.Load();
            return [.. squad.Active.Concat(squad.ActiveScavs).SelectMany(mate => new[] { mate.Nick ?? "", mate.Name }).Where(name => name.Length > 0)];
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException)
        {
            // The panel may be writing it: the words are understood anyway
            return [];
        }
    }

    /// <summary>Speaks a line. Answers with a WAV file (mono, 16-bit, at the rate written in its header), or with the usual JSON when it fails.</summary>
    [HttpPost("speak")]
    public async Task<IActionResult> Speak([FromBody] SpeakRequest request)
    {
        if (!IsPlaying())
        {
            return Unauthorized(NotPlaying);
        }

        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > VoiceClient.MaxTextLength)
        {
            return BadRequest(new TalkResponse(false, null, $"Il testo è vuoto o supera i {VoiceClient.MaxTextLength} caratteri."));
        }

        try
        {
            var times = new VoiceTimes();
            var wav = await speaker.SpeakAsync(configStore.Current, LineOf(request), times, HttpContext.RequestAborted);
            SayEngine(times);
            return File(wav, "audio/wav");
        }
        catch (AiException e)
        {
            Warn($"Voce NPC: {e.Message} {e.InnerException?.Message}");
            return Ok(new TalkResponse(false, null, e.Message));
        }
    }

    /// <summary>
    /// The same as speak, but the sound arrives while it is being made: a WAV header that doesn't tell the length
    /// (0xFFFFFFFF), then samples until the end. What fails before the first sound is told with the usual JSON.
    /// </summary>
    [HttpPost("speak/stream")]
    public async Task SpeakStream([FromBody] SpeakRequest request)
    {
        if (!IsPlaying() || string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > VoiceClient.MaxTextLength)
        {
            Response.StatusCode = IsPlaying() ? StatusCodes.Status400BadRequest : StatusCodes.Status401Unauthorized;
            await Response.WriteAsJsonAsync(IsPlaying() ? new TalkResponse(false, null, $"Il testo è vuoto o supera i {VoiceClient.MaxTextLength} caratteri.") : NotPlaying);
            return;
        }

        var stop = HttpContext.RequestAborted;
        var times = new VoiceTimes();
        try
        {
            await foreach (var piece in speaker.SpeakPiecesAsync(configStore.Current, LineOf(request), times, stop))
            {
                if (!Response.HasStarted)
                {
                    Response.ContentType = "audio/wav";
                    SayEngine(times);
                    await Response.Body.WriteAsync(WavFile.OpenHeader(piece.SampleRate), stop);
                }

                await Response.Body.WriteAsync(WavFile.Samples(piece.Samples), stop);
                await Response.Body.FlushAsync(stop);
            }

            if (!request.Background)
            {
                Log(times);
            }
        }
        catch (AiException e)
        {
            Warn($"Voce NPC: {e.Message} {e.InnerException?.Message}");
            if (Response.HasStarted)
            {
                // Otherwise a line cut in half would pass for a whole one
                HttpContext.Abort();
                return;
            }

            await Response.WriteAsJsonAsync(new TalkResponse(false, null, e.Message));
        }
        catch (Exception e) when (e is OperationCanceledException or IOException)
        {
            // Whoever was speaking is dead, or the raid is over
        }
    }

    [HttpGet("voices")]
    public VoicesResponse Voices()
    {
        if (IsPlaying())
        {
            // Only the game asks for this, every few seconds: there is time to load the models before the raid
            _ = memory.WarmAsync(configStore.Current);
        }

        var config = configStore.Current;
        return new(
            config.PlayerLanguage.Code,
            NpcVoice.All.Select(v => new VoiceInfo(v.Name, v.Native, v.Male, VoiceClient.LanguagesOf(v), !Power.Off && speaker.IsReady(config, v))),
            config.VoiceOnline ? $"{config.Voice}-{config.VoiceModel}-{VoiceCast.Edition}".ToLowerInvariant() : "local",
            config.VoiceOnline,
            config.VoiceOnline && config.Voice == VoiceProvider.ElevenLabs ? VoiceCast.AccentEdition : 0
        );
    }

    /// <summary>So that the plugin doesn't keep a stand-in under the online voice's name.</summary>
    private void SayEngine(VoiceTimes times)
    {
        if (times.Local)
        {
            Response.Headers["X-Pobratym-Engine"] = "local";
        }
    }

    private NpcLine LineOf(SpeakRequest request) =>
        new(request.Text, request.Lang ?? configStore.Current.PlayerLanguage.Code, request.Voice, request.Speed, request.Style, request.Character, !request.Background);

    /// <summary>Where the time goes between the player's words and the answer.</summary>
    private void Log(object times) => logger.Info($"[Pobratym] Tempi, {times}");

    private static readonly TalkResponse NotPlaying = new(false, null, "Manca il cookie PHPSESSID di un profilo esistente.");

    /// <summary>Only a game that is playing one of this server's profiles may spend the player's AI credit.</summary>
    private bool IsPlaying()
    {
        var session = Request.Cookies["PHPSESSID"];
        return session is not null && MongoId.IsValidMongoId(session) && saves.ProfileExists(session);
    }

    private void Warn(string problem)
    {
        // Refusing while turned off is not a problem
        if (!Power.Off)
        {
            logger.Warning("[Pobratym] " + problem);
        }
    }
}
