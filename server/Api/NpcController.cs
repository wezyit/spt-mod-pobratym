using Microsoft.AspNetCore.Mvc;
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

/// <summary>
/// Lets the client plugin use the AI chosen in the settings without ever seeing the player's key.
/// Plain JSON in and out, with none of the packing that the game's own routes use.
/// </summary>
[ApiController]
[Route("pobratym/npc")]
public sealed class NpcController(ConfigStore configStore, AiClient ai, SpeechClient speech, SaveServer saves, ISptLogger<NpcController> logger) : ControllerBase
{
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
            return new TalkResponse(true, await ai.AskAsync(configStore.Current, request.System, turns, request.Json), null);
        }
        catch (AiException e)
        {
            logger.Warning($"[Pobratym] NPC: {e.Message} {e.InnerException?.Message}");
            return new TalkResponse(false, null, e.Message);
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
            return new TalkResponse(true, await speech.TranscribeAsync(configStore.Current, wav.ToArray(), lang), null);
        }
        catch (AiException e)
        {
            logger.Warning($"[Pobratym] Voce: {e.Message} {e.InnerException?.Message}");
            return new TalkResponse(false, null, e.Message);
        }
    }

    private static readonly TalkResponse NotPlaying = new(false, null, "Manca il cookie PHPSESSID di un profilo esistente.");

    /// <summary>Only a game that is playing one of this server's profiles may spend the player's AI credit.</summary>
    private bool IsPlaying()
    {
        var session = Request.Cookies["PHPSESSID"];
        return session is not null && MongoId.IsValidMongoId(session) && saves.ProfileExists(session);
    }
}
