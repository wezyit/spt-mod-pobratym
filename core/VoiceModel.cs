using System.Reflection;

namespace Pobratym;

/// <summary>The files of one voice model, downloaded into the mod's folder. The lists are in core/voci/.</summary>
/// <param name="Name">Name of its folder, and of its list.</param>
/// <param name="Main">The file that makes the difference between this model and what an earlier version downloaded.</param>
/// <param name="Before">That file's name in the earlier version, which still works.</param>
internal sealed record VoiceModel(string Name, string Url, string Main, string? Before = null)
{
    // Not the int8 one: it is a third of the size, but takes three times as long to speak
    public static readonly VoiceModel Kokoro = new(
        "kokoro",
        "https://huggingface.co/csukuangfj/kokoro-multi-lang-v1_0/resolve/8da34122463e59320677a45b8b86ff182ba07c82/",
        "model.onnx",
        "model.int8.onnx"
    );

    public static readonly VoiceModel Supertonic = new(
        "supertonic",
        "https://huggingface.co/csukuangfj2/sherpa-onnx-supertonic-3-tts-int8-2026-05-11/resolve/cca5a0e6c96e1d2c720986bf7e75fcc81dee3ae4/",
        "vector_estimator.int8.onnx"
    );

    public string Folder => Path.Combine(ConfigStore.ModFolder, Name);

    /// <summary>It can speak, perhaps with the files of an earlier version.</summary>
    public bool Ready => Directory.Exists(Folder);

    /// <summary>It has the files of this version.</summary>
    public bool UpToDate => System.IO.File.Exists(File(Main));

    public string MainFile => File(UpToDate || Before is null ? Main : Before);

    public string File(string name) => Path.Combine(Folder, name);

    /// <summary>Bytes of all its files together.</summary>
    public long Size => Files().Sum(file => file.Size);

    /// <summary>Bytes still to download, apart from what an interrupted download left.</summary>
    public long Missing => UpToDate ? 0 : Ready ? Files().Single(file => file.Path == Main).Size : Size;

    /// <summary>Downloads what is missing.</summary>
    /// <param name="received">See <see cref="Download.FileAsync"/>; files that are already there count as received.</param>
    /// <param name="repair">Also checks the files of a model that seems ready, and replaces the damaged ones.</param>
    public async Task DownloadAsync(Action<long>? received = null, bool repair = false, CancellationToken stop = default)
    {
        if (UpToDate && (!repair || await IsIntactAsync(received, stop)))
        {
            return;
        }

        // What an interrupted download already saved is kept for the next attempt
        var partial = Folder + ".part";
        if (Ready && !UpToDate)
        {
            // The voices keep working while the new file arrives
            received?.Invoke(Size - Missing);
            await Download.FileAsync(Url + Main, File(Main), Files().Single(file => file.Path == Main).Hash, received, stop);
            try
            {
                System.IO.File.Delete(File(Before!));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A running server is still using it: it only takes room
            }

            return;
        }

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
