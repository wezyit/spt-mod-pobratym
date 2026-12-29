using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;

namespace Pobratym;

/// <param name="Wanted">There is equipment to put on: the plugin asks for it when the game is on its main menu.</param>
/// <param name="Done">It has been put on, and the game must load the profile again.</param>
public sealed record WearResponse(bool Wanted, bool Done, string? Message);

/// <summary>For the plugin, while the game is open and out of a raid: puts on the player what they asked for in the panel.</summary>
[ApiController]
[Route("pobratym/player/wear")]
public sealed class PlayerController(GearDelivery delivery, GameWatch game, SaveServer saves) : ControllerBase
{
    [HttpGet]
    public ActionResult<WearResponse> Get()
    {
        if (Session() is not { } session)
        {
            return Unauthorized(new WearResponse(false, false, null));
        }

        try
        {
            return new WearResponse(delivery.IsWearWanted(session), false, null);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            // The panel is writing it
            return new WearResponse(false, false, null);
        }
    }

    /// <summary>Only for a client that loads the profile again right after.</summary>
    [HttpPost]
    public async Task<ActionResult<WearResponse>> Post(CancellationToken cancellationToken)
    {
        if (Session() is not { } session)
        {
            return Unauthorized(new WearResponse(false, false, null));
        }

        if (game.IsInRaid(session))
        {
            return new WearResponse(true, false, "In raid non si può.");
        }

        try
        {
            return await delivery.WearNowAsync(session, cancellationToken) is { } done ? new WearResponse(false, done.Ok, done.Message) : new WearResponse(false, false, null);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return new WearResponse(true, false, null);
        }
    }

    private string? Session() => Request.Cookies["PHPSESSID"] is { } session && MongoId.IsValidMongoId(session) && saves.ProfileExists(session) ? session : null;
}
