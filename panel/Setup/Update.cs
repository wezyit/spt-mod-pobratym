using System.Diagnostics;
using System.IO.Compression;

namespace Pobratym.Panel.Setup;

/// <summary>Updates the installed mod from the zip of a newer version, by starting that version's own installer.</summary>
/// <param name="Program">The installer inside the unpacked zip.</param>
public sealed record Update(string Version, string Program)
{
    public const long MaxZip = 300_000_000;

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pobratym", "aggiornamento");

    /// <summary>The SPT this panel is installed in, or null when it runs from elsewhere.</summary>
    public static SptFolder? Here => SptFolder.Open(Path.Combine(ConfigStore.ModFolder, "..", "..", ".."), out _);

    /// <summary>Unpacks a zip chosen by the player and checks that it is one of ours.</summary>
    public static async Task<Update> OpenAsync(Stream zip)
    {
        var target = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        var file = Path.Combine(target, "pacchetto.zip");
        try
        {
            await using (var saved = File.Create(file))
            {
                await zip.CopyToAsync(saved);
            }

            await ZipFile.ExtractToDirectoryAsync(file, target);
            File.Delete(file);
        }
        catch (InvalidDataException)
        {
            Discard(target);
            throw new SetupException("Questo file non è uno zip, oppure è incompleto. Riscaricalo e riprova.");
        }

        var package = Path.Combine(target, "Pobratym", "file");
        var program = Path.Combine(package, "mod", "pannello", "PobratymPannello.exe");
        var version = Installation.VersionOf(Path.Combine(package, "mod"));
        if (version is null || !File.Exists(program))
        {
            Discard(target);
            throw new SetupException("In questo zip non c'è Pobratym. Scegli il file Pobratym-….zip così come l'hai scaricato.");
        }

        // Older installers don't know how to update on their own
        if (System.Version.Parse(version) < new Version(0, 11, 0))
        {
            Discard(target);
            throw new SetupException($"La versione {version} è troppo vecchia per questo pulsante: estrai lo zip e apri Installa Pobratym.bat.");
        }

        return new Update(version, program);
    }

    /// <summary>From here on the new version goes on by itself: it also closes this panel.</summary>
    public void Start(SptFolder spt) =>
        System.Diagnostics.Process.Start(new ProcessStartInfo(Program) { ArgumentList = { "--installa", "--aggiorna", spt.Runtime } })?.Dispose();

    /// <summary>Deletes what earlier updates have left, once their installer has had the time to close.</summary>
    public static async Task CleanUpAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(30));
        if (Directory.Exists(Folder))
        {
            foreach (var old in Directory.GetDirectories(Folder).Where(old => Directory.GetCreationTimeUtc(old) < DateTime.UtcNow.AddSeconds(-30)))
            {
                Discard(old);
            }
        }
    }

    private static void Discard(string folder)
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Still in use: the next start tries again
        }
    }
}
