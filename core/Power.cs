using System.Diagnostics;
using System.Text.Json;

namespace Pobratym;

/// <summary>
/// The player can turn Pobratym off to free memory, also while SPT runs. The panel and the server are two programs, so
/// the switch is a file in the mod's folder: while it is there, neither of them uses an AI or loads a model.
/// </summary>
public static class Power
{
    private static string Switch => Path.Combine(ConfigStore.ModFolder, "spento");
    private static string Report => Path.Combine(ConfigStore.ModFolder, "memoria.json");

    public static bool Off => File.Exists(Switch);

    public static void TurnOff() => File.WriteAllText(Switch, "");

    public static void TurnOn() => File.Delete(Switch);

    internal static void Require()
    {
        if (Off)
        {
            throw new AiException("Pobratym è spento. Riaccendilo dalla sua icona, vicino all'orologio di Windows.");
        }
    }

    /// <summary>Tells the panel what this server holds in memory.</summary>
    public static void Write(ServerMemory memory)
    {
        var temporary = Report + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(memory));
        File.Move(temporary, Report, true);
    }

    /// <summary>Null when no SPT server with Pobratym is running.</summary>
    public static ServerMemory? Read()
    {
        try
        {
            var memory = JsonSerializer.Deserialize<ServerMemory>(File.ReadAllText(Report));
            if (memory is null)
            {
                return null;
            }

            // Windows gives the number of a closed program to new ones: the starting time tells them apart
            using var server = Process.GetProcessById(memory.Process);
            return Math.Abs((server.StartTime.ToUniversalTime() - memory.Started).TotalSeconds) < 2 ? memory : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}

/// <param name="Process">Number and starting time of the server's process.</param>
/// <param name="Models">Names of the loaded models, for the player to read.</param>
/// <param name="Bytes">About how much they take.</param>
public sealed record ServerMemory(int Process, DateTime Started, IReadOnlyList<string> Models, long Bytes);

/// <summary>Measures and frees what the AI, the voices and the transcription keep in memory in this program.</summary>
public sealed class ModelMemory(AiClient ai, SpeechClient speech, VoiceClient voice)
{
    private readonly int _process = Environment.ProcessId;
    private readonly DateTime _started = Process.GetCurrentProcess().StartTime.ToUniversalTime();
    private long _before = Environment.WorkingSet;

    public ServerMemory Measure()
    {
        string[] models = [.. voice.Loaded, .. speech.Loaded];
        var now = Environment.WorkingSet;
        if (models.Length == 0)
        {
            // What the program takes on its own, to be subtracted once there are models
            _before = now;
        }

        return new ServerMemory(_process, _started, models, models.Length == 0 ? 0 : Math.Max(0, now - _before));
    }

    private int _warming;

    /// <summary>Loads what the raid will need. Does nothing if it is loaded, or if it is being loaded.</summary>
    public async Task WarmAsync(ModConfig config)
    {
        if (Power.Off || Interlocked.Exchange(ref _warming, 1) == 1)
        {
            return;
        }

        try
        {
            if (!config.VoiceOnline)
            {
                // As a reserve they are loaded only if they are needed: they take over a gigabyte
                await voice.WarmAsync();
            }

            await speech.WarmAsync(config);
        }
        catch (AiException)
        {
            // Whoever needs it will be told
        }
        finally
        {
            _warming = 0;
        }
    }

    /// <summary>Waits for the sentence in progress, if there is one, then unloads everything.</summary>
    public async Task FreeAsync()
    {
        await Task.WhenAll(voice.UnloadAsync(), speech.UnloadAsync(), ai.UnloadAsync());
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
    }
}
