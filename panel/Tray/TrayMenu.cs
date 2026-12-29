using System.Globalization;

namespace Pobratym.Panel.Tray;

/// <summary>What the icon beside the clock says and does: memory in use, off and on, the panel, quit.</summary>
public sealed class TrayMenu(ConfigStore store, ModelMemory memory, SptStarter spt, IHostApplicationLifetime lifetime)
{
    private static readonly TimeSpan ServerPatience = TimeSpan.FromSeconds(12);
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>Set once the player has asked to quit, so that the pages can close themselves.</summary>
    public CancellationToken Quitting => lifetime.ApplicationStopping;

    /// <returns>False where there is no such icon: then the program must end with its window.</returns>
    public bool Show(string url)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var icon = new TrayIcon(Tip, () => Items(url), () => PanelWindow.Open(url));
        lifetime.ApplicationStopping.Register(icon.Dispose);
        return icon.Show();
    }

    public static string Tip() => Power.Off ? "Pobratym: spento" : Power.Read() is { Bytes: > 0 } server ? $"Pobratym: acceso, circa {Size(server.Bytes)}" : "Pobratym: acceso";

    public IReadOnlyList<TrayItem> Items(string url)
    {
        List<TrayItem> items = [new(Power.Off ? "Pobratym è spento" : "Pobratym è acceso"), new(DescribeServer())];
        if (DescribeOllama() is { } ollama)
        {
            items.Add(new(ollama));
        }

        items.Add(TrayItem.Line);
        items.Add(new("Apri il pannello", () => PanelWindow.Open(url), true));
        items.Add(spt.GameOpen ? new("Il gioco è aperto") : spt.Waiting ? new("SPT si sta avviando…") : new("Gioca: avvia SPT", () => _ = PlayAsync(url)));
        items.Add(Power.Off ? new("Riaccendi", Power.TurnOn) : new("Spegni e libera la memoria", () => _ = TurnOffAsync()));
        items.Add(TrayItem.Line);
        items.Add(new("Spegni tutto ed esci", () => _ = QuitAsync()));
        return items;
    }

    /// <summary>The panel says what went wrong, because the icon can't.</summary>
    private async Task PlayAsync(string url)
    {
        await spt.PlayAsync();
        if (spt.Problem is not null)
        {
            PanelWindow.Open(url);
        }
    }

    /// <summary>Turns the mod off, waits until the server has really freed the memory, then ends this program.</summary>
    public async Task QuitAsync()
    {
        try
        {
            await TurnOffAsync();
            var limit = Environment.TickCount64 + (long)ServerPatience.TotalMilliseconds;
            while (Power.Read() is { Models.Count: > 0 } && Environment.TickCount64 < limit)
            {
                await Task.Delay(300);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Non riesco a spegnere la mod: {e.Message}");
        }

        lifetime.StopApplication();
    }

    /// <summary>The server notices by itself; here only what the panel has loaded for its own tests is freed.</summary>
    private async Task TurnOffAsync()
    {
        Power.TurnOff();
        await memory.FreeAsync();
    }

    private static string DescribeServer() =>
        Power.Read() switch
        {
            null => "Server SPT non avviato: nessun modello in memoria",
            { Models.Count: 0 } => "Nessun modello in memoria",
            var server => $"{string.Join(", ", server.Models)}: circa {Size(server.Bytes)} di RAM",
        };

    private string? DescribeOllama()
    {
        var config = store.Current;
        if (config.Provider != AiProvider.Ollama)
        {
            return null;
        }

        var found = Task.Run(() => OllamaMemory.FindAsync(config.Url, config.Model, TimeSpan.FromMilliseconds(700))).Result;
        return found is null
            ? "Ollama: modello non in memoria"
            : $"Ollama, {found.Name}: {Size(found.VideoBytes)} di VRAM, {Size(found.Bytes - found.VideoBytes)} di RAM";
    }

    private static string Size(long bytes) =>
        bytes >= 1_000_000_000 ? (bytes / 1e9).ToString("0.0", Italian) + " GB" : (bytes / 1_000_000).ToString(Italian) + " MB";
}
