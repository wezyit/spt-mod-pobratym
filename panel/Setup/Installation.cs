using Pobratym.Team;
using System.Diagnostics;

namespace Pobratym.Panel.Setup;

public enum StepState
{
    Waiting,
    Working,
    Done,
    Failed,
}

/// <summary>One line of the page that shows the installation going on.</summary>
/// <param name="total">Bytes to download, or 0 when there is nothing to count.</param>
public sealed class SetupStep(string name, long total, Func<Action<long>, CancellationToken, Task> work)
{
    private long _received;

    public string Name => name;
    public long Total => total;
    public long Received => Math.Clamp(Interlocked.Read(ref _received), 0, total);
    public StepState State { get; private set; }
    public string? Problem { get; private set; }

    internal async Task RunAsync(CancellationToken stop)
    {
        (State, Problem) = (StepState.Working, null);
        Interlocked.Exchange(ref _received, 0);
        try
        {
            await work(bytes => Interlocked.Add(ref _received, bytes), stop);
            State = StepState.Done;
        }
        catch (Exception e)
        {
            State = StepState.Failed;
            Problem = e switch
            {
                AiException or SetupException => e.Message,
                UnauthorizedAccessException => $"Windows non mi lascia scrivere qui: {e.Message}",
                IOException => $"{e.Message} Se SPT o il gioco sono aperti, chiudili e riprova.",
                _ => e.Message,
            };
        }
    }
}

/// <summary>A failure whose message can be shown to the player as it is.</summary>
public sealed class SetupException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>What the player has chosen in the pages before the installation.</summary>
/// <param name="Update">True to replace only the program: the settings on disk stay as they are.</param>
public sealed record SetupChoices(SptFolder Spt, ModConfig Config, bool Voices, bool Shortcuts, bool Update = false)
{
    /// <summary>The same things that are already installed, in the version of this package.</summary>
    public static SetupChoices ToUpdate(SptFolder spt, ModConfig config) => new(spt, config, VoiceClient.AnyModel, false, true);
}

/// <summary>Installs the mod from the unpacked zip, started with --installa from its "file" folder.</summary>
/// <param name="package">The folder "file" of the zip: it holds "mod" and "plugin". Null when this is the ordinary panel.</param>
/// <param name="toUpdate">The SPT whose panel has asked for an update, to be done at once; otherwise null.</param>
public sealed class Installation(string? package, string? toUpdate, SpeechClient speech, VoiceClient voice)
{
    private static readonly string[] Settings = ["config.json", "team.json", DifficultyFile.Name, LockersFile.Name, "deliveries.json", "catalog.json", "spento", "memoria.json", GrievancesFile.Name, "spesa-voci.json", "voci-gemini.json", ProfileCopies.OrderName];

    private CancellationToken _stop;

    public bool Active => package is not null;
    public bool HasPlugin => package is not null && Directory.Exists(Path.Combine(package, "plugin"));
    public IReadOnlyList<SetupStep> Steps { get; private set; } = [];
    public string? ToUpdate => toUpdate;
    public bool Updating { get; private set; }
    public SptFolder? Spt { get; private set; }
    public bool Running { get; private set; }
    public bool Finished => Steps.Count > 0 && Steps.All(step => step.State == StepState.Done);

    public static long SpeechSize => SpeechClient.LocalModelSize;
    public static long VoicesSize => VoiceClient.ModelSize;

    /// <summary>The mod's version in that folder, such as "0.9.2"; null when it isn't there.</summary>
    public static string? VersionOf(string mod)
    {
        var library = Path.Combine(mod, "Pobratym.dll");
        return File.Exists(library) && Version.TryParse(FileVersionInfo.GetVersionInfo(library).FileVersion, out var version) ? version.ToString(3) : null;
    }

    /// <summary>The settings of an earlier installation in that folder, or new ones.</summary>
    public static ModConfig ReadSettings(SptFolder spt)
    {
        ConfigStore.ModFolder = spt.Mod;
        var store = new ConfigStore();
        try
        {
            if (File.Exists(Path.Combine(spt.Mod, "config.json")))
            {
                store.Load();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // Unreadable settings are replaced by the new ones
        }

        return store.Current;
    }

    /// <returns>What stops the installation from starting, for the player to read; null when nothing does.</returns>
    public static string? FindObstacle(SetupChoices choices)
    {
        if (FindOpenGame(choices.Spt) is { } open)
        {
            return open;
        }

        var needed = 100_000_000
            + (choices.Config.Speech == SpeechProvider.Local && !SpeechClient.LocalModelReady ? SpeechSize : 0)
            + (choices.Voices ? VoiceClient.MissingSize : 0);
        try
        {
            var free = new DriveInfo(choices.Spt.Runtime).AvailableFreeSpace;
            return free < needed ? $"Sul disco di SPT mancano {(needed - free) / 1_000_000 + 1} MB di spazio libero." : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null; // a network folder doesn't tell: copying will
        }
    }

    /// <summary>The server and the game keep the mod's files locked.</summary>
    public static string? FindOpenGame(SptFolder spt) =>
        IsOpen("SPT.Server", spt.Game) ? "Il server SPT è aperto. Chiudilo e riprova."
        : IsOpen("EscapeFromTarkov", spt.Game) ? "Il gioco è aperto. Chiudilo e riprova."
        : null;

    public async Task RunAsync(SetupChoices choices, CancellationToken stop)
    {
        if (Running)
        {
            return;
        }

        _stop = stop;
        Spt = choices.Spt;
        Updating = choices.Update;
        List<SetupStep> steps = [new("Mod e plugin per il gioco", 0, (_, cancel) => CopyAsync(choices, cancel))];
        if (choices.Config.Speech == SpeechProvider.Local)
        {
            steps.Add(new("Whisper, per capire la tua voce", SpeechSize, (received, cancel) => speech.DownloadLocalModelAsync(received, true, cancel)));
        }

        if (choices.Voices)
        {
            steps.Add(new("Voci degli NPC", VoicesSize, (received, cancel) => voice.DownloadModelAsync(received, true, cancel)));
        }

        if (choices.Config.Provider == AiProvider.Ollama && !choices.Update)
        {
            steps.Add(new("Ollama", 0, (_, cancel) => OllamaSetup.InstallAsync(choices.Config.Url, cancel)));
            steps.Add(new($"Modello {choices.Config.Model}", OllamaSetup.UsualSize, (received, cancel) => OllamaSetup.PullAsync(choices.Config, received, cancel)));
        }

        if (choices.Shortcuts)
        {
            steps.Add(new("Collegamenti sul desktop e nel menu Start", 0, (_, _) => Task.Run(() => Shortcuts.Create(PanelProgram(choices.Spt)), CancellationToken.None)));
        }

        Steps = steps;
        await ContinueAsync();
    }

    /// <summary>Does what is not done yet: at first everything, later what has failed.</summary>
    public async Task ContinueAsync()
    {
        Running = true;
        try
        {
            foreach (var step in Steps.Where(step => step.State != StepState.Done))
            {
                await step.RunAsync(_stop);
                if (step == Steps[0] && step.State == StepState.Failed)
                {
                    return; // without the mod's files the rest has no place to go
                }
            }
        }
        finally
        {
            Running = false;
        }
    }

    public static string PanelProgram(SptFolder spt) => Path.Combine(spt.Mod, "pannello", "PobratymPannello.exe");

    private async Task CopyAsync(SetupChoices choices, CancellationToken stop)
    {
        await CloseInstalledPanelAsync(stop);
        await Task.Run(() =>
        {
            CopyFolder(Path.Combine(package!, "mod"), choices.Spt.Mod, stop);
            if (HasPlugin)
            {
                CopyFolder(Path.Combine(package!, "plugin"), choices.Spt.Plugin, stop);
            }
        }, stop);
        ConfigStore.ModFolder = choices.Spt.Mod;
        // Before the settings are written: it tells an update from a new installation
        new DifficultyFile(choices.Spt.Mod).Prepare();
        if (!choices.Update)
        {
            new ConfigStore().Save(choices.Config);
        }

        Power.TurnOn();
    }

    /// <summary>An older panel still beside the clock keeps its files locked: it is asked to quit.</summary>
    private static async Task CloseInstalledPanelAsync(CancellationToken stop)
    {
        if (!Others().Any())
        {
            return;
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        http.DefaultRequestHeaders.Add("X-Pobratym", "installa");
        try
        {
            using var answer = await http.PostAsync("http://127.0.0.1:47615/esci", null, stop);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !stop.IsCancellationRequested)
        {
            // Versions before the icon end by themselves a little after their window is closed
        }

        for (var i = 0; i < 50 && Others().Any(); i++)
        {
            await Task.Delay(500, stop);
        }

        if (Others().Any())
        {
            throw new SetupException("Il pannello di Pobratym è ancora aperto. Chiudi la sua finestra e riprova.");
        }
    }

    private static IEnumerable<int> Others()
    {
        foreach (var process in Process.GetProcessesByName("PobratymPannello"))
        {
            using (process)
            {
                if (process.Id != Environment.ProcessId)
                {
                    yield return process.Id;
                }
            }
        }
    }

    private static void CopyFolder(string from, string to, CancellationToken stop)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            stop.ThrowIfCancellationRequested();
            var name = Path.GetRelativePath(from, file);
            if (Settings.Contains(name))
            {
                continue;
            }

            var target = Path.Combine(to, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
    }

    /// <summary>Only the copy in that folder matters: another SPT can stay open.</summary>
    private static bool IsOpen(string name, string folder)
    {
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule is { } program && !program.FileName.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Started as administrator, it doesn't say where it is
                }

                return true;
            }
        }

        return false;
    }
}
