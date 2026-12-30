using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;

namespace Pobratym;

/// <param name="Weapon">Id of the weapon in the game's database.</param>
public sealed record CopyRequest(string? Weapon, List<BuildPart?>? Parts);

/// <param name="Name">What the build is called in the panel.</param>
/// <param name="Known">There was already one just like it, and nothing was saved.</param>
/// <param name="Missing">What the weapon lacks to be used, if anything: it is saved all the same.</param>
public sealed record CopyResponse(bool Ok, string? Name, bool Known, string? Missing, string? Error);

/// <summary>For the plugin: saves the weapon in the player's hands among the builds of the panel. The weapon itself isn't touched.</summary>
[ApiController]
[Route("pobratym/armory/copy")]
public sealed class ArmoryController(SaveServer saves, ISptLogger<ArmoryController> logger) : ControllerBase
{
    [HttpPost]
    public ActionResult<CopyResponse> Post([FromBody] CopyRequest request)
    {
        if (Request.Cookies["PHPSESSID"] is not { } session || !MongoId.IsValidMongoId(session) || !saves.ProfileExists(session))
        {
            return Unauthorized(Failed("Manca il cookie PHPSESSID di un profilo esistente."));
        }

        if (WeaponBuild.FromGame(request.Weapon, request.Parts) is not { } copy)
        {
            return BadRequest(Failed("Non riesco a leggere quest'arma."));
        }

        try
        {
            // Big, and rarely needed: it is not kept
            var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
            var (build, known) = SquadProfiles.File.AddCopy(copy, $"{catalog.ShortNameOf(copy.Weapon)} copiata");
            var missing = new Armory(catalog).Check(build).FirstOrDefault();
            logger.Info($"[Pobratym] Arma copiata dal gioco: {build.Name}, {build.Parts.Count} pezzi{(known ? ", c'era già" : "")}{(missing is null ? "" : ". " + missing)}");
            return new CopyResponse(true, build.Name, known, missing, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.Warning($"[Pobratym] Arma non copiata: {e.Message}");
            return Failed("Non riesco a salvarla: " + e.Message);
        }
    }

    private static CopyResponse Failed(string why) => new(false, null, false, null, why);
}
