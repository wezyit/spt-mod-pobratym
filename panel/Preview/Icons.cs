using System.Security.Cryptography;
using System.Text;
using Pobratym.Team;

namespace Pobratym.Panel.Preview;

/// <summary>The pictures of the items, drawn once by the page and kept on this PC. The folder can be deleted at any time.</summary>
public sealed class Icons(string folder, Func<string, DateTime> changedAt)
{
    public const string Type = "image/webp";
    private const int MaxBytes = 1024 * 1024;

    // To be raised when the pictures are drawn in another way, so that the old ones are not used
    private const int Look = 1;

    /// <summary>The name changes with the pieces and with their files, so a game or mod update makes a new picture.</summary>
    public string PathOf(string id, IReadOnlyList<ModelPiece> pieces, int? width, int? height)
    {
        var text = new StringBuilder().Append(Look);
        foreach (var piece in pieces)
        {
            text.Append('|').Append(piece.Slot).Append(':').Append(piece.Model).Append(':').Append(changedAt(piece.Model).Ticks);
        }

        var stamp = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
        // The id comes from the game's or a mod's data: only what is safe in a file name is kept
        var name = string.Concat(id.Where(char.IsAsciiLetterOrDigit).Take(40));
        return Path.Combine(folder, $"{name}-{stamp}-{Side(width, 160)}x{Side(height, 120)}.webp");
    }

    /// <summary>False when it is not a WebP picture of a sensible size.</summary>
    public async Task<bool> SaveAsync(string path, Stream picture)
    {
        using var data = new MemoryStream();
        var buffer = new byte[16 * 1024];
        for (int read; (read = await picture.ReadAsync(buffer)) > 0;)
        {
            data.Write(buffer, 0, read);
            if (data.Length > MaxBytes)
            {
                return false;
            }
        }

        var bytes = data.ToArray();
        if (bytes.Length < 16 || !bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            return false;
        }

        Directory.CreateDirectory(folder);
        // Two pages may be saving the same one
        var draft = $"{path}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(draft, bytes);
        File.Move(draft, path, overwrite: true);
        return true;
    }

    private static int Side(int? asked, int normal) => Math.Clamp(asked ?? normal, 16, 512);
}
