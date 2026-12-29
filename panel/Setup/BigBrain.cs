using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Pobratym.Panel.Setup;

/// <summary>
/// DrakiaXYZ's mod that lets the player's orders into the teammates' brain. Optional. Its site gives the file only
/// to people, not to programs: the player downloads it, and it is put in its place here.
/// </summary>
public static class BigBrain
{
    public const string Page = "https://sp-mod.com/mod/902/bigbrain";
    public const long MaxZip = 20_000_000;

    private const string File = "DrakiaXYZ-BigBrain.dll";

    /// <summary>The first version made for SPT 5.0.</summary>
    private static readonly Version Oldest = new(2, 0);

    public static bool Fits(Version version) => version >= Oldest;

    /// <summary>The version installed, wherever the player has put it. Null when there is none.</summary>
    public static Version? InstalledIn(SptFolder spt)
    {
        try
        {
            var plugins = Path.Combine(spt.Game, "BepInEx", "plugins");
            var found = Directory.Exists(plugins) ? Directory.EnumerateFiles(plugins, File, SearchOption.AllDirectories).FirstOrDefault() : null;
            if (found is null)
            {
                return null;
            }

            using var library = System.IO.File.OpenRead(found);
            return VersionOf(library) ?? new Version(0, 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new Version(0, 0);
        }
    }

    /// <summary>Takes the one file that is needed out of the zip. Never replaces a copy that is already there.</summary>
    public static async Task<Version> InstallAsync(SptFolder spt, Stream chosen)
    {
        if (InstalledIn(spt) is not null)
        {
            throw new SetupException("BigBrain c'è già: non l'ho toccato.");
        }

        using var zip = new MemoryStream();
        await chosen.CopyToAsync(zip);
        using var library = new MemoryStream();
        try
        {
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
            var entry = archive.Entries.FirstOrDefault(entry => entry.Name.Equals(File, StringComparison.OrdinalIgnoreCase))
                ?? throw new SetupException("In questo zip non c'è BigBrain.");
            if (entry.Length > MaxZip)
            {
                throw new SetupException("Il file dentro questo zip è troppo grande per essere BigBrain.");
            }

            await using var packed = entry.Open();
            await packed.CopyToAsync(library);
        }
        catch (InvalidDataException e)
        {
            throw new SetupException("Questo file non è uno zip leggibile. Scaricalo di nuovo.", e);
        }

        library.Position = 0;
        var version = VersionOf(library) ?? throw new SetupException("Il file in questo zip non è BigBrain, o è rovinato.");
        if (!Fits(version))
        {
            throw new SetupException($"Questa è la {version.ToString(3)}, fatta per una SPT precedente. Serve la 2.0.0 o una più nuova.");
        }

        var target = Path.Combine(spt.Game, "BepInEx", "plugins", File);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await System.IO.File.WriteAllBytesAsync(target + ".tmp", library.ToArray());
        System.IO.File.Move(target + ".tmp", target);
        return version;
    }

    /// <summary>Reads the name and version without loading the file. Null when it isn't BigBrain.</summary>
    private static Version? VersionOf(Stream library)
    {
        try
        {
            using var image = new PEReader(library, PEStreamOptions.LeaveOpen);
            if (!image.HasMetadata)
            {
                return null;
            }

            var metadata = image.GetMetadataReader();
            var assembly = metadata.GetAssemblyDefinition();
            return metadata.GetString(assembly.Name) == "DrakiaXYZ-BigBrain" ? assembly.Version : null;
        }
        catch (Exception e) when (e is BadImageFormatException or InvalidOperationException)
        {
            return null;
        }
    }
}
