using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;

namespace Pobratym.Panel;

public enum SptState
{
    Off,
    Starting,
    Ready,
    Failed,
}

/// <summary>
/// Starts the SPT server and its launcher from the panel, and says how far they are.
/// Both are started as programs of their own: they stay open when the panel closes.
/// </summary>
public sealed class SptStarter(GameItems items)
{
    private const string Server = "SPT.Server", Launcher = "SPT.Launcher", Game = "EscapeFromTarkov";
    private const int UsualPort = 6969;
    /// <summary>The first start after an update of SPT or of the mods is slow.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(4);

    private readonly object _gate = new();
    private Task? _waiting;
    private long _startedAt;
    private string? _problem;
    private bool _thenLauncher;

    /// <summary>Raised from any thread when the state may have changed.</summary>
    public event Action? Changed;

    public string Folder => items.Folder;
    public string? Problem => _problem;
    /// <summary>Whether the start under way ends by opening the launcher.</summary>
    public bool ThenLauncher => Waiting && _thenLauncher;
    public bool Waiting => _waiting is { IsCompleted: false };
    public int SecondsWaiting => (int)((Environment.TickCount64 - _startedAt) / 1000);

    public SptState State =>
        Stranger() is not null ? _problem is null ? SptState.Off : SptState.Failed
        : Answers() ? SptState.Ready
        : Waiting || IsOpen(Server) ? SptState.Starting
        : _problem is not null ? SptState.Failed
        : SptState.Off;

    public bool LauncherOpen => IsOpen(Launcher);
    public bool GameOpen => IsOpen(Game);

    /// <summary>The server, then the launcher as soon as the server answers. What is already open is left alone.</summary>
    public Task PlayAsync() => StartAsync(true);

    public Task StartServerAsync() => StartAsync(false);

    /// <returns>What to tell the player, or null when the launcher is open now.</returns>
    public string? OpenLauncher()
    {
        if (GameOpen)
        {
            return "Il gioco è già aperto.";
        }

        if (Stranger() is { } other)
        {
            return OtherServer(other);
        }

        if (LauncherOpen)
        {
            return "Il launcher è già aperto: guarda tra le finestre.";
        }

        return Run(Launcher);
    }

    private Task StartAsync(bool thenLauncher)
    {
        lock (_gate)
        {
            if (Waiting)
            {
                return _waiting!;
            }

            _problem = null;
            _thenLauncher = thenLauncher;
            _startedAt = Environment.TickCount64;
            return _waiting = Task.Run(() => WaitAsync(thenLauncher));
        }
    }

    private async Task WaitAsync(bool thenLauncher)
    {
        try
        {
            if (Stranger() is { } other)
            {
                _problem = OtherServer(other);
                return;
            }

            if (!Answers())
            {
                // One that is still loading is waited for, never doubled
                if (!IsOpen(Server) && Run(Server) is { } problem)
                {
                    _problem = problem;
                    return;
                }

                Changed?.Invoke();
                var limit = Environment.TickCount64 + (long)Patience.TotalMilliseconds;
                var seen = false;
                while (!Answers())
                {
                    await Task.Delay(1000);
                    var open = IsOpen(Server);
                    seen |= open;
                    if (!open && (seen || Environment.TickCount64 - _startedAt > 15_000) && !Answers())
                    {
                        _problem = "Il server SPT si è chiuso prima di essere pronto. Avvialo a mano da SPT_Runtime per leggere l'errore nella sua finestra.";
                        return;
                    }

                    if (Environment.TickCount64 > limit)
                    {
                        _problem = "Il server SPT è aperto ma dopo quattro minuti non risponde ancora. Guarda la sua finestra.";
                        return;
                    }

                    Changed?.Invoke();
                }
            }

            if (thenLauncher && !GameOpen && !LauncherOpen)
            {
                _problem = Run(Launcher);
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _problem = $"Non riesco ad avviare SPT: {e.Message}";
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Starts a program of SPT_Runtime in its own window, with that folder as its own.</summary>
    private string? Run(string name)
    {
        var file = Path.Combine(Folder, OperatingSystem.IsWindows() ? name + ".exe" : name);
        if (!File.Exists(file))
        {
            return $"Non trovo {Path.GetFileName(file)} in {Folder}.";
        }

        try
        {
            // Through the shell it is nobody's child: it gets its own window and outlives the panel
            using var started = Process.Start(new ProcessStartInfo(file) { WorkingDirectory = Folder, UseShellExecute = OperatingSystem.IsWindows() });
            return null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return $"Non riesco ad avviare {Path.GetFileName(file)}: {e.Message}";
        }
    }

    /// <summary>Only the programs of this SPT: some players have two, for different versions of the game.</summary>
    private bool IsOpen(string name) => PathsOf(name).Any(IsHere);

    /// <summary>Where the open server of another SPT is. Both listen on the same port, so this one can't start.</summary>
    private string? Stranger()
    {
        var servers = PathsOf(Server);
        return servers.Any(IsHere) ? null : servers.FirstOrDefault();
    }

    private static string OtherServer(string path) =>
        $"È già aperto il server di un'altra installazione di SPT ({Path.GetDirectoryName(path)}). Chiudilo, poi riprova.";

    /// <summary>The game is one folder above SPT_Runtime. A program that doesn't say where it is counts as ours, so as never to open two.</summary>
    private bool IsHere(string? path)
    {
        var root = Path.GetFullPath(Path.Combine(Folder, "..")).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path is null || path.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static List<string?> PathsOf(string name)
    {
        List<string?> paths = [];
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                try
                {
                    paths.Add(process.MainModule?.FileName);
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    paths.Add(null);
                }
            }
        }

        return paths;
    }

    /// <summary>The one written in the settings of the server.</summary>
    private int Port()
    {
        try
        {
            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, "SPT_Data", "configs", "http.json")), options);
            return settings.RootElement.TryGetProperty("port", out var port) && port.TryGetInt32(out var number) ? number : UsualPort;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return UsualPort;
        }
    }

    /// <summary>The server listens only once it has finished loading.</summary>
    private bool Answers()
    {
        try
        {
            using var client = new TcpClient();
            return client.ConnectAsync("127.0.0.1", Port()).Wait(250) && client.Connected;
        }
        catch (Exception e) when (e is SocketException or AggregateException or ObjectDisposedException)
        {
            return false;
        }
    }
}
