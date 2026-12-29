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
    new RouteAction<EmptyRequestData>("/client/pobratym/squad", (_, _, session, _, _) => ValueTask.FromResult(Answer(http, profiles, logger, session, false))),
    new RouteAction<EmptyRequestData>("/client/pobratym/squad/scav", (_, _, session, _, _) => ValueTask.FromResult(Answer(http, profiles, logger, session, true))),
])
{
    private static string Answer(HttpResponseUtil http, SquadProfiles profiles, ISptLogger<SquadRouter> logger, MongoId session, bool scav)
    {
        try
        {
            return http.GetBody(profiles.Generate(session, scav));
        }
        catch (Exception e)
        {
            // Better a raid alone than an error screen
            logger.Error($"[Pobratym] Niente compagni in questo raid: {e.Message}", e);
            return http.GetBody(new List<object>());
        }
    }
}

/// <param name="Id">Also the profile id of the bot in the raid.</param>
public sealed record MateDetails(string Id, string Name, string Style, string Temper, string Voice, string Language, int Talkativeness, string Origin, int HotHeaded, string Background, bool Medic, bool Scav,
    int Distance, int Chase, string Fire, string Initiative, string Nick, int Number);

public sealed record SquadResponse(bool Ok, List<MateDetails> Mates, string? Error);

/// <summary>What the plugin needs to know of the teammates besides their body. Plain JSON.</summary>
[ApiController]
[Route("pobratym/team")]
public sealed class TeamController(SaveServer saves) : ControllerBase
{
    /// <param name="scav">For a raid as a scav.</param>
    [HttpGet]
    public ActionResult<SquadResponse> Get(bool scav = false)
    {
        var session = Request.Cookies["PHPSESSID"];
        if (session is null || !MongoId.IsValidMongoId(session) || !saves.ProfileExists(session))
        {
            return Unauthorized(new SquadResponse(false, [], "Manca il cookie PHPSESSID di un profilo esistente."));
        }

        try
        {
            var squad = SquadProfiles.File.Load();
            var numbers = squad.Numbers;
            return new SquadResponse(true, [.. (scav ? squad.ActiveScavs : squad.Active).Select(mate => new MateDetails(mate.Id, mate.Name,
                mate.Style.ToString(), mate.Temper.ToString(), mate.Voice, mate.Language, mate.Talkativeness, mate.Origin.ToString(), Math.Clamp(mate.HotHeaded, 0, 100), mate.Dossier.ForTheAi(), mate.Medic, scav,
                mate.Tactics.DistanceOf(mate), mate.Tactics.ChaseOf(mate), mate.Tactics.Fire.ToString(), mate.Tactics.Initiative.ToString(),
                mate.Nick ?? "", scav ? 0 : numbers.GetValueOrDefault(mate.Id)))], null);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return new SquadResponse(false, [], $"{SquadFile.Name} non è leggibile: {e.Message}");
        }
    }
}
