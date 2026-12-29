using System.Text;
using System.Text.Json;

namespace Pobratym;

/// <param name="Bytes">All the memory it takes.</param>
/// <param name="VideoBytes">The part of it on the graphics card.</param>
public sealed record OllamaModel(string Name, long Bytes, long VideoBytes);

/// <summary>What Ollama, a program of its own that others can use too, keeps in memory.</summary>
public static class OllamaMemory
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Null when the model is not in memory, or Ollama doesn't answer in time.</summary>
    public static async Task<OllamaModel?> FindAsync(string url, string model, TimeSpan patience)
    {
        using var timeout = new CancellationTokenSource(patience);
        try
        {
            using var json = JsonDocument.Parse(await Http.GetStringAsync(url.Trim().TrimEnd('/') + "/api/ps", timeout.Token));
            foreach (var entry in json.RootElement.GetProperty("models").EnumerateArray())
            {
                var name = entry.GetProperty("name").GetString() ?? "";
                // "qwen3" and "qwen3:latest" are the same model
                if (name == model || name == model + ":latest")
                {
                    return new OllamaModel(name, Number(entry, "size"), Number(entry, "size_vram"));
                }
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or UriFormatException)
        {
            // Nothing to show or to free
        }

        return null;
    }

    public static async Task UnloadAsync(string url, string model)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var body = new StringContent(JsonSerializer.Serialize(new { model, keep_alive = 0 }), Encoding.UTF8, "application/json");
        try
        {
            using var response = await Http.PostAsync(url.Trim().TrimEnd('/') + "/api/generate", body, timeout.Token);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            // Ollama unloads an unused model by itself after five minutes
        }
    }

    private static long Number(JsonElement entry, string name) => entry.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;
}
