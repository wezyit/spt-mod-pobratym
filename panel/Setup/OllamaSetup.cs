using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Pobratym.Panel.Setup;

/// <summary>For who prefers an AI on their own PC: installs Ollama if missing, and its model.</summary>
public static class OllamaSetup
{
    /// <summary>About what the suggested model takes; Ollama tells the true size only while downloading.</summary>
    public const long UsualSize = 3_400_000_000;

    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task InstallAsync(string url, CancellationToken stop)
    {
        if (await AnswersAsync(url, stop))
        {
            return;
        }

        const string byHand = "Installalo da ollama.com, avvialo e premi Riprova.";
        if (!OperatingSystem.IsWindows())
        {
            throw new SetupException($"Ollama non risponde. {byHand}");
        }

        var program = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama app.exe");
        if (!File.Exists(program))
        {
            try
            {
                var start = new ProcessStartInfo("winget.exe")
                {
                    ArgumentList = { "install", "--id", "Ollama.Ollama", "-e", "--silent", "--accept-source-agreements", "--accept-package-agreements" },
                    CreateNoWindow = true,
                };
                using var winget = Process.Start(start)!;
                await winget.WaitForExitAsync(stop);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Some versions of Windows have no winget
            }

            if (!File.Exists(program))
            {
                throw new SetupException($"Ollama non si è installato. {byHand}");
            }
        }

        if (!await AnswersAsync(url, stop))
        {
            Process.Start(new ProcessStartInfo(program) { UseShellExecute = true })?.Dispose();
        }

        for (var i = 0; i < 30; i++)
        {
            if (await AnswersAsync(url, stop))
            {
                return;
            }

            await Task.Delay(1000, stop);
        }

        throw new SetupException("Ollama è installato ma non risponde. Aprilo dal menu Start e premi Riprova.");
    }

    /// <summary>Ollama itself continues an interrupted download and checks the files.</summary>
    public static async Task PullAsync(ModConfig config, Action<long> received, CancellationToken stop)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, config.Url.TrimEnd('/') + "/api/pull")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { model = config.Model }), Encoding.UTF8, "application/json"),
            };
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop);
            response.EnsureSuccessStatusCode();
            using var lines = new StreamReader(await response.Content.ReadAsStreamAsync(stop));
            Dictionary<string, long> parts = [];
            while (await lines.ReadLineAsync(stop) is { } line)
            {
                using var json = JsonDocument.Parse(line);
                var news = json.RootElement;
                if (news.TryGetProperty("error", out var error))
                {
                    throw new SetupException($"Il modello non si è scaricato: {error.GetString()}");
                }

                if (news.TryGetProperty("digest", out var digest) && news.TryGetProperty("completed", out var completed))
                {
                    var part = digest.GetString()!;
                    received(completed.GetInt64() - parts.GetValueOrDefault(part));
                    parts[part] = completed.GetInt64();
                }

                if (news.TryGetProperty("status", out var status) && status.GetString() == "success")
                {
                    return;
                }
            }

            throw new SetupException("Il download del modello si è interrotto. Premi Riprova: riparte da dove era arrivato.");
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException)
        {
            throw new SetupException($"Il modello non si è scaricato: {e.Message}");
        }
    }

    private static async Task<bool> AnswersAsync(string url, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var answer = await Http.GetAsync(url.TrimEnd('/') + "/api/version", timeout.Token);
            return answer.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !stop.IsCancellationRequested)
        {
            return false;
        }
    }
}
