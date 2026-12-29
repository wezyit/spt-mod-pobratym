using System.Reflection;
using System.Security.Cryptography;

namespace Pobratym;

/// <summary>The files of one voice model, downloaded into the mod's folder. The lists are in core/voci/.</summary>
/// <param name="Name">Name of its folder, and of its list.</param>
/// <param name="Url">installer/installa.ps1 has the same address.</param>
internal sealed record VoiceModel(string Name, string Url)
{
    public static readonly VoiceModel Kokoro = new(
        "kokoro",
        "https://huggingface.co/csukuangfj/kokoro-int8-multi-lang-v1_0/resolve/d384ef19c482b7ada4a247f3441a652c9c3a7c87/"
    );

    public static readonly VoiceModel Supertonic = new(
        "supertonic",
        "https://huggingface.co/csukuangfj2/sherpa-onnx-supertonic-3-tts-int8-2026-05-11/resolve/cca5a0e6c96e1d2c720986bf7e75fcc81dee3ae4/"
    );

    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public string Folder => Path.Combine(ConfigStore.ModFolder, Name);
    public bool Ready => Directory.Exists(Folder);

    public string File(string name) => Path.Combine(Folder, name);

    public async Task DownloadAsync()
    {
        if (Ready)
        {
            return;
        }

        // What an interrupted download already saved is kept for the next attempt
        var partial = Folder + ".part";
        await Parallel.ForEachAsync(
            Files(),
            new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (file, _) =>
            {
                var target = Path.Combine(partial, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (await IsIntactAsync(target, file.Hash))
                {
                    return;
                }

                await using (var source = await Http.GetStreamAsync(Url + file.Path, CancellationToken.None))
                await using (var written = System.IO.File.Create(target))
                {
                    await source.CopyToAsync(written, CancellationToken.None);
                }

                if (!await IsIntactAsync(target, file.Hash))
                {
                    throw new AiException("Le voci scaricate sono danneggiate. Riprova.");
                }
            }
        );
        Directory.Move(partial, Folder);
    }

    /// <summary>The embedded list has one file per line: SHA-256, then path.</summary>
    private List<(string Hash, string Path)> Files()
    {
        using var list = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream($"{Name}.txt")!);
        return list.ReadToEnd()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', 2, StringSplitOptions.TrimEntries))
            .Select(parts => (parts[0], parts[1]))
            .ToList();
    }

    private static async Task<bool> IsIntactAsync(string path, string hash)
    {
        if (!System.IO.File.Exists(path))
        {
            return false;
        }

        await using var file = System.IO.File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file)).Equals(hash, StringComparison.OrdinalIgnoreCase);
    }
}
