using Microsoft.AspNetCore.Components.Server.Circuits;
using Pobratym;
using Pobratym.Panel;
using Pobratym.Panel.Components;
using Pobratym.Panel.Preview;
using Pobratym.Team;

// Il pannello è un piccolo sito che vive solo su questo PC e si apre in una finestra sua.
// Porta fissa: se è occupata il pannello è già aperto, e basta riportarne su la finestra.
const string Url = "http://127.0.0.1:47615/";
var stay = args.Contains("--resta");

// Installato in user/mods/Pobratym/pannello: le impostazioni e i modelli sono nella cartella sopra
var given = Array.IndexOf(args, "--mod");
var parent = Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
ConfigStore.ModFolder =
    given >= 0 && given + 1 < args.Length ? Path.GetFullPath(args[given + 1])
    : parent is not null && File.Exists(Path.Combine(parent, "Pobratym.dll")) ? parent
    : AppContext.BaseDirectory;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.WebHost.UseUrls(Url);
// Risponde solo a chi lo chiama con l'indirizzo locale, non a un sito che punta qui il suo nome
builder.Configuration["AllowedHosts"] = "127.0.0.1;localhost";
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<ConfigStore>();
builder.Services.AddSingleton<AiClient>();
builder.Services.AddSingleton<SpeechClient>();
builder.Services.AddSingleton<VoiceClient>();
builder.Services.AddSingleton<Presence>();
builder.Services.AddScoped<CircuitHandler, PresenceHandler>();

builder.Services.AddSingleton<StartupProblem>();

// La mod sta in SPT_Runtime/user/mods/Pobratym: l'elenco degli oggetti del gioco è tre cartelle più su
var sptGiven = Array.IndexOf(args, "--spt");
var spt = sptGiven >= 0 && sptGiven + 1 < args.Length ? args[sptGiven + 1] : Path.Combine(ConfigStore.ModFolder, "..", "..", "..");
builder.Services.AddSingleton(new SquadFile(ConfigStore.ModFolder));
builder.Services.AddSingleton(new GameItems(Path.GetFullPath(spt)));

var app = builder.Build();
try
{
    app.Services.GetRequiredService<ConfigStore>().Load();
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
{
    app.Services.GetRequiredService<StartupProblem>().Message =
        $"Non riesco a leggere config.json in {ConfigStore.ModFolder}: {e.Message} Finché non lo sistemi, salvare lo sovrascrive.";
}

app.UseAntiforgery();
app.MapGet("/_framework/blazor.web.js", () => Results.Stream(typeof(Program).Assembly.GetManifestResourceStream("blazor.web.js")!, "text/javascript"));
// La mod è in SPT_Runtime/user/mods/Pobratym, il gioco quattro cartelle sopra
app.MapPreview(Path.GetFullPath(Path.Combine(ConfigStore.ModFolder, "../../../..")));
app.MapGet("/3d/pannello.js", () => Results.Stream(typeof(Program).Assembly.GetManifestResourceStream("pannello.js")!, "text/javascript"));
// Le foto dei fascicoli stanno accanto a team.json: solo nomi fatti dall'id del compagno, mai un percorso
app.MapGet("/foto/{name}", (string name) => Photos.IsName(name) && File.Exists(Photos.PathOf(name))
    ? Results.File(Photos.PathOf(name), Photos.TypeOf(name))
    : Results.NotFound());
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

try
{
    await app.StartAsync();
}
catch (IOException)
{
    PanelWindow.Open(Url);
    return;
}

if (!stay)
{
    PanelWindow.Open(Url);
    app.Services.GetRequiredService<Presence>().StopWhenAlone(app.Lifetime);
}

await app.WaitForShutdownAsync();
