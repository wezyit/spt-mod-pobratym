using Comfort.Common;
using EFT;
using EFT.UI.Screens;
using UnityEngine;
using Subtitles = Pobratym.Client.Raid.Subtitles;

namespace Pobratym.Client.Menu;

/// <summary>
/// Puts on the player what they asked for in the control panel while the game is open. The server changes the profile, then the
/// game loads everything again from it with its own function, the one it uses at the end of a raid.
/// Only on the main menu, where nothing is half done. If the game ever stops halfway, a file remembers it and from then on the
/// server waits for the game to be closed, as it does without this.
/// </summary>
internal static class Dressing
{
    private const float LongestLoad = 90f;
    private static readonly string Marker = Path.Combine(BepInEx.Paths.CachePath, "Pobratym", "ricarica-in-prova");
    private static float _next = 5f;
    private static bool _asking;
    private static bool? _allowed;
    private static Il2CppSystem.Threading.Tasks.Task? _loading;
    private static float _since;
    private static float _shownMenuAt;
    private static string? _message;

    public static void Tick(ServerLink server, bool inRaid)
    {
        if (_loading != null)
        {
            Follow();
            return;
        }

        if (inRaid || _asking || Time.unscaledTime < _next)
        {
            return;
        }

        _next = Time.unscaledTime + 3f;
        if (IsOnMainMenu() && Allowed())
        {
            Ask(server);
        }
    }

    private static bool IsOnMainMenu() =>
        !Singleton<GameWorld>.Instantiated && EftScreenManager.Instance is { } screens && screens.CheckCurrentScreen(EEftScreenType.MainMenu);

    private static bool Allowed()
    {
        if (_allowed is { } known)
        {
            return known;
        }

        _allowed = !File.Exists(Marker);
        if (_allowed == false)
        {
            Plugin.Logger.LogWarning($"Last time the game did not come back after loading the profile again: equipment from the panel waits for the game to be closed. Delete {Marker} to try again.");
        }

        return _allowed.Value;
    }

    private static async void Ask(ServerLink server)
    {
        _asking = true;
        try
        {
            var wanted = await server.WearAsync(false, TimeSpan.FromSeconds(5)).ConfigureAwait(false) is { Wanted: true };
            if (!wanted)
            {
                return;
            }

            // The player may have left the menu in the meantime
            var ready = new TaskCompletionSource<bool>();
            MainThread.Run(() => ready.SetResult(IsOnMainMenu()));
            if (!await ready.Task.ConfigureAwait(false))
            {
                return;
            }

            var reply = await server.WearAsync(true, TimeSpan.FromSeconds(60)).ConfigureAwait(false);
            MainThread.Run(() =>
            {
                if (reply is null)
                {
                    // It may have been done all the same: what the game knows can no longer be trusted
                    Reload("Controlla che equipaggiamento e stash siano come li hai scelti nel pannello.");
                }
                else if (reply.Done)
                {
                    Reload(reply.Message);
                }
                else if (reply.Message is { Length: > 0 } problem)
                {
                    Subtitles.Problem(problem);
                }
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
        }
        finally
        {
            _asking = false;
        }
    }

    private static void Reload(string? message)
    {
        try
        {
            if (!TarkovApplication.Exist(out var game) || game == null)
            {
                throw new InvalidOperationException("The game's application was not found");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Marker)!);
            File.WriteAllText(Marker, DateTimeOffset.Now.ToString("O"));
            _message = message;
            _since = Time.unscaledTime;
            _shownMenuAt = 0f;
            Plugin.Logger.LogInfo("Equipment put on by the server: loading the profile again");
            _loading = game.RecreateCurrentBackend();
        }
        catch (Exception e)
        {
            Failed(e.ToString());
        }
    }

    private static void Follow()
    {
        var waited = Time.unscaledTime - _since;
        if (_loading!.IsFaulted || _loading.IsCanceled)
        {
            Failed(_loading.Exception?.ToString() ?? "canceled");
        }
        else if (_loading.IsCompleted && IsOnMainMenu())
        {
            _loading = null;
            File.Delete(Marker);
            Plugin.Logger.LogInfo($"Profile loaded again in {waited:0.0} s");
            Subtitles.Note(_message ?? "Equipaggiamento indossato.");
        }
        else if (_loading.IsCompleted && _shownMenuAt == 0f && waited > 3f)
        {
            // The game leaves to whoever asked what to show next
            _shownMenuAt = Time.unscaledTime;
            Plugin.Logger.LogInfo("Loaded, but not on the main menu: showing it");
            if (TarkovApplication.Exist(out var game) && game != null)
            {
                game.ShowMenuScreen();
            }
        }
        else if (waited > LongestLoad)
        {
            Failed("it took too long");
        }
    }

    /// <summary>The file stays: the profile on the server is right, but only a new start of the game will show it.</summary>
    private static void Failed(string why)
    {
        _loading = null;
        _allowed = false;
        Plugin.Logger.LogError($"The profile could not be loaded again: {why}");
        Subtitles.Problem("Quello che hai scelto nel pannello è già nel profilo, ma il gioco non lo ha ricaricato: chiudilo e riaprilo prima di entrare in raid.");
    }
}
