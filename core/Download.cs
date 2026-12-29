using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Pobratym;

/// <summary>Downloads big files so that an interruption never costs more than what was missing.</summary>
internal static class Download
{
    private const int Attempts = 4;

    /// <summary>A connection that stays silent this long is given up and tried again.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(45);

    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>
    /// Saves the address as <paramref name="target"/>, only if its content is the expected one. Until then the data is
    /// in a ".part" file beside it, from which the next attempt continues.
    /// </summary>
    /// <param name="received">Told how many bytes have arrived since the last time; negative if some are thrown away.</param>
    public static async Task FileAsync(string url, string target, string hash, Action<long>? received, CancellationToken stop)
    {
        var partial = target + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var counted = 0L;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                counted = await ContinueAsync(url, partial, counted, received, stop);
                if (await IsIntactAsync(partial, hash, stop))
                {
                    File.Move(partial, target, true);
                    return;
                }

                // Continuing damaged data would never make it right
                File.Delete(partial);
                received?.Invoke(-counted);
                counted = 0;
                throw new InvalidDataException("il file arrivato è danneggiato.");
            }
            catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or TimeoutException && attempt < Attempts && !stop.IsCancellationRequested)
            {
                // A crowded site only answers again after a while
                var crowded = e is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests };
                await Task.Delay(TimeSpan.FromSeconds(attempt * (crowded ? 10 : 2)), stop);

                // The failed attempt may have added data that it had no time to return
                counted = File.Exists(partial) ? new FileInfo(partial).Length : 0;
            }
        }
    }

    public static async Task<bool> IsIntactAsync(string path, string hash, CancellationToken stop)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, stop)).Equals(hash, StringComparison.OrdinalIgnoreCase);
    }

    /// <param name="counted">How much of the partial file <paramref name="received"/> already knows about.</param>
    /// <returns>The length of the partial file.</returns>
    private static async Task<long> ContinueAsync(string url, string partial, long counted, Action<long>? received, CancellationToken stop)
    {
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(stop);
        silence.CancelAfter(Silence);
        try
        {
            await using var written = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (written.Length > 0)
            {
                request.Headers.Range = new RangeHeaderValue(written.Length, null);
            }

            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, silence.Token);
            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                // The file is already whole, or wrong: the hash tells
                received?.Invoke(written.Length - counted);
                return written.Length;
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new HttpRequestException("il sito dei modelli ha troppe richieste. Riprova tra qualche minuto.", null, response.StatusCode);
            }

            response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.PartialContent)
            {
                written.SetLength(0);
            }

            written.Seek(0, SeekOrigin.End);
            received?.Invoke(written.Length - counted);

            await using var source = await response.Content.ReadAsStreamAsync(silence.Token);
            var buffer = new byte[128 * 1024];
            for (int read; (read = await source.ReadAsync(buffer, silence.Token)) > 0;)
            {
                await written.WriteAsync(buffer.AsMemory(0, read), silence.Token);
                received?.Invoke(read);
                silence.CancelAfter(Silence);
            }

            return written.Length;
        }
        catch (OperationCanceledException e) when (!stop.IsCancellationRequested)
        {
            throw new TimeoutException("la connessione si è fermata.", e);
        }
    }
}
