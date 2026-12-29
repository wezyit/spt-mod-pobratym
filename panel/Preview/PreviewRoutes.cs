using Pobratym.Models;
using Pobratym.Team;

namespace Pobratym.Panel.Preview;

/// <summary>What the 3D preview in the page asks for. The models are read from the game on this PC, never copied elsewhere.</summary>
public static class PreviewRoutes
{
    /// <param name="sptFolder">The folder with EscapeFromTarkov_Data and SPT_Runtime.</param>
    /// <param name="iconFolder">Where the pictures of the items are kept.</param>
    public static void MapPreview(this WebApplication app, string sptFolder, string iconFolder)
    {
        var files = new Lazy<GameFiles>(() => new GameFiles(sptFolder), LazyThreadSafetyMode.PublicationOnly);
        var reader = new Lazy<ModelReader>(() => new ModelReader(files.Value), LazyThreadSafetyMode.PublicationOnly);
        app.MapGet("/3d/viewer.js", () => Script("viewer.js"));
        app.MapGet("/3d/three.js", () => Script("three.js"));
        app.MapGet("/3d/icone.js", () => Script("icone.js"));
        app.MapGet("/3d/modello", (string chiave) => Answer(() => reader.Value.ReadModel(chiave)));
        app.MapGet("/3d/texture", (string chiave, string file, long id, int? salta) => Answer(() => reader.Value.ReadTexture(chiave, file, id, salta ?? 0)));

        // The page draws the pictures, because only the browser has a graphics card at hand. The first time it gets the list of
        // pieces to draw and sends the picture back; from then on it gets the picture.
        var icons = new Icons(iconFolder, key => files.Value.ChangedAt(key));
        app.MapGet("/3d/icona", async (string id, string? build, string? arma, int? w, int? h, GameItems items, HttpResponse response) =>
        {
            var pieces = PiecesOf(await items.GetAsync(), id, build, arma);
            if (pieces.Count == 0)
            {
                return Results.NotFound();
            }

            // The same address can give a new picture after a game update
            response.Headers.CacheControl = "no-store";
            try
            {
                var path = icons.PathOf(id, pieces, w, h);
                return File.Exists(path) ? Results.File(path, Icons.Type) : Results.Json(pieces);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                return Results.NotFound();
            }
        });
        app.MapPut("/3d/icona", async (string id, string? build, string? arma, int? w, int? h, GameItems items, HttpRequest request) =>
        {
            var pieces = PiecesOf(await items.GetAsync(), id, build, arma);
            if (pieces.Count == 0)
            {
                return Results.NotFound();
            }

            try
            {
                return await icons.SaveAsync(icons.PathOf(id, pieces, w, h), request.Body) ? Results.NoContent() : Results.BadRequest();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Without the copy the picture is just drawn again next time
                return Results.Text(e.Message, statusCode: StatusCodes.Status507InsufficientStorage);
            }
        });
    }

    private static IReadOnlyList<ModelPiece> PiecesOf(Catalog? catalog, string id, string? build, string? weapon) =>
        catalog is null ? [] : weapon is null ? catalog.ModelOf(id, build) : WeaponBuild.FromPicture(id, weapon) is { } own ? catalog.ModelOf(own) : [];

    private static IResult Script(string name) => Results.Stream(typeof(PreviewRoutes).Assembly.GetManifestResourceStream(name)!, "text/javascript");

    private static IResult Answer(Func<byte[]> read)
    {
        try
        {
            return Results.Bytes(read(), "application/octet-stream");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return Results.Text(e.Message, statusCode: StatusCodes.Status404NotFound);
        }
    }
}
