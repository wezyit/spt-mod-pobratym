using Microsoft.AspNetCore.Components.Server.Circuits;
using Pobratym;
using Pobratym.Panel;
using Pobratym.Panel.Components;

// Il pannello è un piccolo sito che vive solo su questo PC e si apre in una finestra sua.
// Porta fissa: se è occupata il pannello è già aperto, e basta riportarne su la finestra.
const string Url = "http://127.0.0.1:47615/";
var stay = args.Contains("--resta");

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

var app = builder.Build();
app.Services.GetRequiredService<ConfigStore>().Load();
app.UseAntiforgery();
app.MapStaticAssets();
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
