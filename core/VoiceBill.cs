using System.Text.Json;

namespace Pobratym;

/// <summary>What the online voices have cost this month, and why they don't work if they don't. The server and the panel share it.</summary>
/// <param name="Month">Such as "2026-12".</param>
/// <param name="Dollars">Counted with the list prices: the service's own page has the true figure.</param>
public sealed record VoiceSpending(string Month, int Lines = 0, long Characters = 0, double Seconds = 0, double Dollars = 0, string? Problem = null);

public static class VoiceBill
{
    private static readonly Lock Writing = new();

    private static string FilePath => Path.Combine(ConfigStore.ModFolder, "spesa-voci.json");

    private static string ThisMonth => DateTime.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    public static VoiceSpending Read()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<VoiceSpending>(File.ReadAllText(FilePath)) is { } spending)
            {
                return spending.Month == ThisMonth ? spending : new VoiceSpending(ThisMonth, Problem: spending.Problem);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // A damaged count starts again: it must not stop the voices
        }

        return new VoiceSpending(ThisMonth);
    }

    /// <summary>A line has been spoken, so the service works.</summary>
    internal static void Add(long characters, double seconds, double dollars) =>
        Change(now => now with
        {
            Lines = now.Lines + 1,
            Characters = now.Characters + characters,
            Seconds = now.Seconds + seconds,
            Dollars = now.Dollars + dollars,
            Problem = null,
        });

    internal static void Fail(string problem) => Change(now => now with { Problem = problem });

    private static void Change(Func<VoiceSpending, VoiceSpending> change)
    {
        lock (Writing)
        {
            try
            {
                var temporary = FilePath + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(change(Read())));
                File.Move(temporary, FilePath, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The panel is reading it: this line is lost from the count
            }
        }
    }
}
