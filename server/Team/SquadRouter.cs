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
    int Distance, int Chase, string Fire, string Initiative, string Nick, int Number, IEnumerable<PastGrievance> Grudges, int Medicine);

/// <summary>A raid in which the player shot them.</summary>
public sealed record PastGrievance(string Raid, int Days, string Map, int Hits, bool Killed, string Part, int Teased);

/// <param name="Hits">In the whole raid so far.</param>
public sealed record GrievanceRequest(string Mate, string Raid, string? Map, int Hits, bool Killed, string? Part);

public sealed record TeasedRequest(string Mate, string Raid);

public sealed record SquadResponse(bool Ok, List<MateDetails> Mates, string? Error);

/// <summary>What the plugin needs to know of the teammates besides their body. Plain JSON.</summary>
[ApiController]
[Route("pobratym/team")]
public sealed class TeamController(SaveServer saves) : ControllerBase
{
    private static readonly GrievancesFile Memories = new(Path.GetDirectoryName(SquadProfiles.File.Path)!);

    /// <summary>The player has shot a teammate.</summary>
    [HttpPost("grievance")]
    public ActionResult<TalkResponse> Remember([FromBody] GrievanceRequest told) => Write(told.Mate, told.Raid, () => Memories.Remember(
        new Grievance(told.Mate, told.Raid, DateTimeOffset.Now, Short(told.Map), Math.Clamp(told.Hits, 1, 999), told.Killed, Short(told.Part))));

    /// <summary>Someone has just reminded the player of it.</summary>
    [HttpPost("teased")]
    public ActionResult<TalkResponse> Teased([FromBody] TeasedRequest told) => Write(told.Mate, told.Raid, () => Memories.Tease(told.Mate, told.Raid));

    private ActionResult<TalkResponse> Write(string mate, string raid, Action write)
    {
        var session = Request.Cookies["PHPSESSID"];
        if (session is null || !MongoId.IsValidMongoId(session) || !saves.ProfileExists(session))
        {
            return Unauthorized(new TalkResponse(false, null, "Manca il cookie PHPSESSID di un profilo esistente."));
        }

        if (!GameId.IsValid(mate) || raid is not { Length: > 0 and <= 40 })
        {
            return BadRequest(new TalkResponse(false, null, "Compagno o raid non validi."));
        }

        try
        {
            write();
            return new TalkResponse(true, null, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new TalkResponse(false, null, $"{GrievancesFile.Name} non si può scrivere: {e.Message}");
        }
    }

    private static string Short(string? text) => text is null ? "" : text.Length > 60 ? text[..60] : text;

    /// <summary>By the calendar: last night is yesterday.</summary>
    private static int DaysSince(DateTimeOffset at) => Math.Max(0, (DateTime.Today - at.ToLocalTime().Date).Days);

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
            var rules = SquadProfiles.Difficulty.Current.Rules;
            squad.Most = rules.MostMates;
            var numbers = squad.Numbers;
            var grievances = Memories.Load();
            return new SquadResponse(true, [.. (scav ? squad.ActiveScavs : squad.Active).Select(mate => new MateDetails(mate.Id, mate.Name,
                mate.Style.ToString(), mate.Temper.ToString(), mate.Voice, mate.Language, mate.Talkativeness, mate.Origin.ToString(), Math.Clamp(mate.HotHeaded, 0, 100), mate.Dossier.ForTheAi(), mate.Medic, scav,
                mate.Tactics.DistanceOf(mate), mate.Tactics.ChaseOf(mate), mate.Tactics.Fire.ToString(), mate.Tactics.Initiative.ToString(),
                mate.Nick ?? "", scav ? 0 : numbers.GetValueOrDefault(mate.Id),
                grievances.Where(one => one.Mate == mate.Id).Select(one => new PastGrievance(one.Raid, DaysSince(one.At), one.Map, one.Hits, one.Killed, one.Part, one.Teased)), rules.Medicine))], null);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return new SquadResponse(false, [], $"{SquadFile.Name} non è leggibile: {e.Message}");
        }
    }
}
