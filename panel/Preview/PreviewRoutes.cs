using Pobratym.Models;

namespace Pobratym.Panel.Preview;

/// <summary>What the 3D preview in the page asks for. The models are read from the game on this PC, never copied elsewhere.</summary>
public static class PreviewRoutes
{
    /// <param name="sptFolder">The folder with EscapeFromTarkov_Data and SPT_Runtime.</param>
    public static void MapPreview(this WebApplication app, string sptFolder)
    {
        var reader = new Lazy<ModelReader>(() => new ModelReader(new GameFiles(sptFolder)));
        app.MapGet("/3d/viewer.js", () => Script("viewer.js"));
        app.MapGet("/3d/three.js", () => Script("three.js"));
        app.MapGet("/3d/modello", (string chiave) => Answer(() => reader.Value.ReadModel(chiave)));
        app.MapGet("/3d/texture", (string chiave, string file, long id) => Answer(() => reader.Value.ReadTexture(chiave, file, id)));
    }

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
