using System.Text.RegularExpressions;

namespace Pobratym.Panel;

/// <summary>The pictures of the teammates' files: a "foto" folder next to team.json, one picture per teammate.</summary>
public static partial class Photos
{
    public const long MaxBytes = 4 * 1024 * 1024;

    public static string Folder => Path.Combine(ConfigStore.ModFolder, "foto");

    public static bool IsName(string name) => Name().IsMatch(name);

    public static string PathOf(string name) => Path.Combine(Folder, name);

    public static string TypeOf(string name) => Path.GetExtension(name) switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };

    /// <summary>Null for a file that is not a picture the panel shows.</summary>
    public static string? ExtensionOf(string contentType) => contentType switch { "image/png" => ".png", "image/webp" => ".webp", "image/jpeg" => ".jpg", _ => null };

    /// <summary>Saves the picture and returns the name to keep in the file. An older one of the same teammate is replaced.</summary>
    public static async Task<string> SaveAsync(string mateId, string extension, Stream picture)
    {
        Directory.CreateDirectory(Folder);
        foreach (var old in Directory.GetFiles(Folder, mateId + ".*"))
        {
            File.Delete(old);
        }

        var name = mateId + extension;
        await using var file = File.Create(PathOf(name));
        await picture.CopyToAsync(file);
        return name;
    }

    [GeneratedRegex(@"^[0-9a-f]{24}\.(png|jpg|webp)$")]
    private static partial Regex Name();
}
