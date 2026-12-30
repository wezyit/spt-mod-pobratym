using Microsoft.AspNetCore.Components.Server.Circuits;
using Pobratym;
using Pobratym.Panel;
using Pobratym.Panel.Components;
using Pobratym.Panel.Preview;
using Pobratym.Panel.Setup;
using Pobratym.Panel.Tray;
using Pobratym.Team;

// Il pannello è un piccolo sito che vive solo su questo PC e si apre in una finestra sua.
// Porta fissa: se è occupata il pannello è già aperto, e basta riportarne su la finestra.
// Dallo zip parte con --installa: è lo stesso programma, ma mostra l'installazione e usa un'altra porta.
var installing = args.Contains("--installa");
var url = installing ? "http://127.0.0.1:47616/" : "http://127.0.0.1:47615/";
var page = installing ? url + "installa" : url;
var stay = args.Contains("--resta");

// Installato in user/mods/Pobratym/pannello: le impostazioni e i modelli sono nella cartella sopra
var given = Array.IndexOf(args, "--mod");
var parent = Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
ConfigStore.ModFolder =
    given >= 0 && given + 1 < args.Length ? Path.GetFullPath(args[given + 1])
    : parent is not null && File.Exists(Path.Combine(parent, "Pobratym.dll")) ? parent
    : AppContext.BaseDirectory;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.WebHost.UseUrls(url);
// Risponde solo a chi lo chiama con l'indirizzo locale, non a un sito che punta qui il suo nome
builder.Configuration["AllowedHosts"] = "127.0.0.1;localhost";
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<ConfigStore>();
builder.Services.AddSingleton<AiClient>();
builder.Services.AddSingleton<SpeechClient>();
builder.Services.AddSingleton<VoiceClient>();
builder.Services.AddSingleton<NpcSpeaker>();
builder.Services.AddSingleton<ModelMemory>();
builder.Services.AddSingleton<TrayMenu>();
builder.Services.AddSingleton<Presence>();
builder.Services.AddScoped<CircuitHandler, PresenceHandler>();

builder.Services.AddSingleton<StartupProblem>();
// Nello zip il programma è in file/mod/pannello
var updateGiven = Array.IndexOf(args, "--aggiorna");
var toUpdate = updateGiven >= 0 && updateGiven + 1 < args.Length ? args[updateGiven + 1] : null;
var package = installing ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..")) : null;
builder.Services.AddSingleton(services => new Installation(package, toUpdate, services.GetRequiredService<SpeechClient>(), services.GetRequiredService<VoiceClient>()));
// Le finestre ancora aperte non devono trattenere il programma quando si esce
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(3));

// La mod sta in SPT_Runtime/user/mods/Pobratym: l'elenco degli oggetti del gioco è tre cartelle più su
var sptGiven = Array.IndexOf(args, "--spt");
var spt = sptGiven >= 0 && sptGiven + 1 < args.Length ? args[sptGiven + 1] : Path.Combine(ConfigStore.ModFolder, "..", "..", "..");
builder.Services.AddSingleton(new SquadFile(ConfigStore.ModFolder));
builder.Services.AddSingleton(new DifficultyFile(ConfigStore.ModFolder));
builder.Services.AddSingleton(new GameItems(Path.GetFullPath(spt)));
builder.Services.AddSingleton<SptStarter>();

var app = builder.Build();
try
{
    // Durante l'installazione la cartella della mod non è ancora stata scelta
    if (!installing)
    {
        // Prima di config.json, che viene scritto se manca: così si distingue un aggiornamento da una prima installazione
        app.Services.GetRequiredService<DifficultyFile>().Prepare();
        app.Services.GetRequiredService<ConfigStore>().Load();
    }
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
{
    app.Services.GetRequiredService<StartupProblem>().Message =
        $"Non riesco a leggere config.json in {ConfigStore.ModFolder}: {e.Message} Finché non lo sistemi, salvare lo sovrascrive.";
}

app.UseAntiforgery();
app.MapGet("/_framework/blazor.web.js", () => Results.Stream(typeof(Program).Assembly.GetManifestResourceStream("blazor.web.js")!, "text/javascript"));
// La mod è in SPT_Runtime/user/mods/Pobratym, il gioco quattro cartelle sopra
app.MapPreview(Path.GetFullPath(Path.Combine(ConfigStore.ModFolder, "../../../..")), Path.Combine(ConfigStore.ModFolder, "icone"));
app.MapGet("/3d/pannello.js", () => Results.Stream(typeof(Program).Assembly.GetManifestResourceStream("pannello.js")!, "text/javascript"));
// I modelli che il pannello porta con sé (il banco di ricarica; autore e licenza in licenze/)
app.MapGet("/modelli/{file}", (HttpContext context, string file) =>
{
    if (typeof(Program).Assembly.GetManifestResourceStream("modelli/" + file) is not { } model)
    {
        return Results.NotFound();
    }

    context.Response.Headers.CacheControl = "private, max-age=86400";
    return Results.Stream(model, "model/gltf-binary");
});
// I suoni registrati del banco e della pressa, e il loro indice: stanno dentro il programma
app.MapGet("/suoni/{file}", (string file) => typeof(Program).Assembly.GetManifestResourceStream("suoni/" + file) is { } sound
    ? Results.Stream(sound, file.EndsWith(".json") ? "application/json" : file.EndsWith(".ogg") ? "audio/ogg" : file.EndsWith(".mp3") ? "audio/mpeg" : "audio/wav")
    : Results.NotFound());
app.MapGet("/3d/pressa.js", () => Results.Stream(typeof(Program).Assembly.GetManifestResourceStream("pressa.js")!, "text/javascript"));
app.MapGet("/3d/glb.js", () => Results.Stream(typeof(Program).Assembly.GetManifestResourceStream("glb.js")!, "text/javascript"));
app.MapGet("/3d/banco.js", () => Results.Stream(typeof(Program).Assembly.GetManifestResourceStream("banco.js")!, "text/javascript"));
app.MapGet("/3d/stash.js", () => Results.Stream(typeof(Program).Assembly.GetManifestResourceStream("stash.js")!, "text/javascript"));
// Le foto dei fascicoli stanno accanto a team.json: solo nomi fatti dall'id del compagno, mai un percorso
app.MapGet("/foto/{name}", (string name) => Photos.IsName(name) && File.Exists(Photos.PathOf(name))
    ? Results.File(Photos.PathOf(name), Photos.TypeOf(name))
    : Results.NotFound());
app.MapTray();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

try
{
    await app.StartAsync();
}
catch (IOException)
{
    PanelWindow.Open(page);
    return;
}

var inTray = false;
if (!installing)
{
    // Chi riapre il programma lo vuole acceso, anche se l'ultima volta è uscito spegnendo tutto
    Power.TurnOn();
    _ = Update.CleanUpAsync();
    inTray = app.Services.GetRequiredService<TrayMenu>().Show(url);
}

if (!stay)
{
    PanelWindow.Open(page);
}

if (!stay && !inTray)
{
    app.Services.GetRequiredService<Presence>().StopWhenAlone(app.Lifetime);
}

await app.WaitForShutdownAsync();
