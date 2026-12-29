using System.Diagnostics;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Services.Profile;

namespace Pobratym;

/// <summary>
/// Whether the game is open. It keeps its own copy of the profile, so changing the server's while it plays would be undone or break it.
/// </summary>
[Injectable]
public sealed class GameWatch(ProfileActivityService activity)
{
    // For a game that runs on another computer: it writes to the server at least every two minutes and a half
    private const int MinutesClosed = 3;
    private const string Process = "EscapeFromTarkov";
    private static bool _seenHere;

    public bool IsClosed(string profile)
    {
        if (!activity.ActiveWithinLastMinutes(profile, MinutesClosed))
        {
            return true;
        }

        // Once it has been seen on this computer, there is no need to wait: it is gone when its process is
        var running = IsRunning();
        _seenHere |= running;
        return _seenHere && !running;
    }

    /// <summary>To be called now and then: a game that has never been seen here may be running elsewhere.</summary>
    public static void Look() => _seenHere |= IsRunning();

    public bool IsInRaid(MongoId profile) => activity.IsInRaid(profile);

    private static bool IsRunning()
    {
        var found = System.Diagnostics.Process.GetProcessesByName(Process);
        foreach (var process in found)
        {
            process.Dispose();
        }

        return found.Length > 0;
    }
}
