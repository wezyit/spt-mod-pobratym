using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace Pobratym;

/// <summary>
/// Gives the teammates' bodies and equipment. It speaks as the game's own routes do, because the client
/// lets the game's code read the answer.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Routers)]
public sealed class SquadRouter(JsonUtil json, HttpResponseUtil http, SquadProfiles profiles, ISptLogger<SquadRouter> logger) : StaticRouter(json,
[
    new RouteAction<EmptyRequestData>("/client/pobratym/squad", (_, _, session, _, _) =>
    {
        try
        {
            return ValueTask.FromResult(http.GetBody(profiles.Generate(session)));
        }
        catch (Exception e)
        {
            // Better a raid alone than an error screen
            logger.Error($"[Pobratym] Niente compagni in questo raid: {e.Message}", e);
            return ValueTask.FromResult(http.GetBody(new List<object>()));
        }
    }),
]);

/// <param name="Id">Also the profile id of the bot in the raid.</param>
public sealed record MateDetails(string Id, string Name, string Style, string Temper, string Voice, string Language, int Talkativeness, string Origin, int HotHeaded, string Background);

public sealed record SquadResponse(bool Ok, List<MateDetails> Mates, string? Error);

/// <summary>What the plugin needs to know of the teammates besides their body. Plain JSON.</summary>
[ApiController]
[Route("pobratym/team")]
public sealed class TeamController(SaveServer saves) : ControllerBase
{
    [HttpGet]
    public ActionResult<SquadResponse> Get()
    {
        var session = Request.Cookies["PHPSESSID"];
        if (session is null || !MongoId.IsValidMongoId(session) || !saves.ProfileExists(session))
        {
            return Unauthorized(new SquadResponse(false, [], "Manca il cookie PHPSESSID di un profilo esistente."));
        }

        try
        {
            return new SquadResponse(true, [.. SquadProfiles.File.Load().Active.Select(mate => new MateDetails(mate.Id, mate.Name,
                mate.Style.ToString(), mate.Temper.ToString(), mate.Voice, mate.Language, mate.Talkativeness, mate.Origin.ToString(), Math.Clamp(mate.HotHeaded, 0, 100), mate.Dossier.ForTheAi()))], null);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return new SquadResponse(false, [], $"{SquadFile.Name} non è leggibile: {e.Message}");
        }
    }
}
