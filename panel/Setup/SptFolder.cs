using System.Diagnostics;

namespace Pobratym.Panel.Setup;

/// <summary>An SPT 5.0 on this PC.</summary>
/// <param name="Runtime">The folder with the server: SPT_Runtime, inside the game's.</param>
public sealed record SptFolder(string Runtime)
{
    public string Game => Path.GetDirectoryName(Runtime)!;
    public string Mod => Path.Combine(Runtime, "user", "mods", "Pobratym");
    public string Plugin => Path.Combine(Game, "BepInEx", "plugins", "Pobratym");

    /// <summary>Accepts the game's folder or the server's.</summary>
    /// <param name="problem">For the player to read, when it isn't an SPT 5.0.</param>
    public static SptFolder? Open(string folder, out string? problem)
    {
        problem = null;
        try
        {
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder.Trim().Trim('"')));
            string? other = null;
            foreach (var candidate in new[] { folder, Path.Combine(folder, "SPT_Runtime") })
            {
                var core = Path.Combine(candidate, "SPTarkov.Server.Core.dll");
                if (!File.Exists(core))
                {
                    continue;
                }

                var version = FileVersionInfo.GetVersionInfo(core).FileVersion ?? "";
                if (version.StartsWith("5.0."))
                {
                    return new SptFolder(candidate);
                }

                other = version;
            }

            // SPT 4 keeps its server in another folder
            other ??= File.Exists(Path.Combine(folder, "SPT", "SPTarkov.Server.Core.dll")) || File.Exists(Path.Combine(folder, "SPT.Server.exe")) ? "precedente alla 5.0" : null;
            problem = other is null
                ? "In questa cartella non trovo SPT. Scegli quella che contiene SPT_Runtime."
                : $"Questa è una SPT {other}: Pobratym funziona solo con la 5.0. Non ho toccato nulla.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            problem = $"Non riesco ad aprire questa cartella: {e.Message}";
        }

        return null;
    }

    /// <summary>Looks where people usually put SPT: at the top of each disk, or in a games folder there.</summary>
    public static IReadOnlyList<SptFolder> Find()
    {
        List<SptFolder> found = [];
        foreach (var drive in DriveInfo.GetDrives().Where(drive => drive.IsReady && drive.DriveType is DriveType.Fixed or DriveType.Removable))
        {
            foreach (var parent in new[] { "", "Games", "Giochi", "Game", "Program Files" })
            {
                try
                {
                    found.AddRange(
                        from folder in Directory.EnumerateDirectories(Path.Combine(drive.Name, parent))
                        let name = Path.GetFileName(folder)
                        where name.Contains("spt", StringComparison.OrdinalIgnoreCase) || name.Contains("tarkov", StringComparison.OrdinalIgnoreCase)
                        let spt = Open(folder, out _)
                        where spt is not null
                        select spt
                    );
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Not there, or not ours to read
                }
            }
        }

        return [.. found.Distinct()];
    }

    /// <summary>Windows' own dialog. Shown by PowerShell, because this program has no windows of its own.</summary>
    /// <returns>Null when the player cancels.</returns>
    public static async Task<string?> AskAsync()
    {
        const string script = """
            [Console]::OutputEncoding = [Text.Encoding]::UTF8
            Add-Type -AssemblyName System.Windows.Forms
            $owner = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true }
            $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
            $dialog.Description = 'Scegli la cartella di SPT 5.0'
            if ($dialog.ShowDialog($owner) -eq 'OK') { $dialog.SelectedPath }
            """;
        var start = new ProcessStartInfo("powershell.exe")
        {
            ArgumentList = { "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-EncodedCommand", Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)) },
            RedirectStandardOutput = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            CreateNoWindow = true,
        };
        using var dialog = Process.Start(start)!;
        var chosen = (await dialog.StandardOutput.ReadToEndAsync()).Trim().TrimStart('\uFEFF');
        return chosen.Length > 0 ? chosen : null;
    }
}
