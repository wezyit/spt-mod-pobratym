using System.Reflection;

namespace Pobratym;

/// <summary>The files of one voice model, downloaded into the mod's folder. The lists are in core/voci/.</summary>
/// <param name="Name">Name of its folder, and of its list.</param>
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

    public string Folder => Path.Combine(ConfigStore.ModFolder, Name);
    public bool Ready => Directory.Exists(Folder);

    public string File(string name) => Path.Combine(Folder, name);

    /// <summary>Bytes to download, all files together.</summary>
    public long Size => Files().Sum(file => file.Size);

    /// <summary>Downloads what is missing.</summary>
    /// <param name="received">See <see cref="Download.FileAsync"/>; files that are already there count as received.</param>
    /// <param name="repair">Also checks the files of a model that seems ready, and replaces the damaged ones.</param>
    public async Task DownloadAsync(Action<long>? received = null, bool repair = false, CancellationToken stop = default)
    {
        if (Ready && (!repair || await IsIntactAsync(received, stop)))
        {
            return;
        }

        // What an interrupted download already saved is kept for the next attempt
        var partial = Folder + ".part";
        if (Ready)
        {
            if (Directory.Exists(partial))
            {
                Directory.Delete(partial, true);
            }

            Directory.Move(Folder, partial);
        }

        await Parallel.ForEachAsync(
            Files(),
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = stop },
            async (file, cancel) =>
            {
                var target = Path.Combine(partial, file.Path);
                if (await Download.IsIntactAsync(target, file.Hash, cancel))
                {
                    received?.Invoke(file.Size);
                    return;
                }

                await Download.FileAsync(Url + file.Path, target, file.Hash, received, cancel);
            }
        );
        Directory.Move(partial, Folder);
    }

    private async Task<bool> IsIntactAsync(Action<long>? received, CancellationToken stop)
    {
        foreach (var file in Files())
        {
            if (!await Download.IsIntactAsync(File(file.Path), file.Hash, stop))
            {
                return false;
            }
        }

        received?.Invoke(Size);
        return true;
    }

    /// <summary>The embedded list has one file per line: SHA-256, size in bytes, path.</summary>
    private List<(string Hash, long Size, string Path)> Files()
    {
        using var list = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream($"{Name}.txt")!);
        return list.ReadToEnd()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', 3, StringSplitOptions.TrimEntries))
            .Select(parts => (parts[0], long.Parse(parts[1]), parts[2]))
            .ToList();
    }
}
