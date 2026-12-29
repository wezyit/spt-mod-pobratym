namespace Pobratym.Panel.Tray;

public static class TrayRoutes
{
    public static void MapTray(this WebApplication app)
    {
        // An open page waits here for as long as the program lives, to know when to close
        app.MapGet("/vivo", async (HttpContext context, TrayMenu tray) =>
        {
            context.Response.ContentType = "text/event-stream";
            await context.Response.WriteAsync(": ci sono\n\n", context.RequestAborted);
            await context.Response.Body.FlushAsync(context.RequestAborted);
            using var end = CancellationTokenSource.CreateLinkedTokenSource(tray.Quitting, context.RequestAborted);
            await Task.Delay(Timeout.Infinite, end.Token).ContinueWith(_ => { }, TaskScheduler.Default);
            if (tray.Quitting.IsCancellationRequested)
            {
                await context.Response.WriteAsync("event: chiudi\ndata: 1\n\n", CancellationToken.None);
                await context.Response.Body.FlushAsync(CancellationToken.None);
            }
        });

        // The installer asks it before replacing the files. A web page can't: browsers don't let it add this header.
        app.MapPost("/esci", (HttpContext context, TrayMenu tray) =>
        {
            if (context.Request.Headers["X-Pobratym"] != "installa")
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            _ = Task.Run(tray.QuitAsync);
            return Results.Ok();
        }).DisableAntiforgery();
    }
}
