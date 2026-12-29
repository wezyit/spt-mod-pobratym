using System.Text.Json;

namespace Pobratym.Client.Talks;

/// <summary>How the AI read the player's words, with a line ready for either outcome.</summary>
public sealed record AiReply(Intent Intent, float Persuasion, string Yes, string No)
{
    /// <summary>Returns null when the model did not answer with the JSON it was asked for.</summary>
    public static AiReply? Parse(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(text[start..(end + 1)]);
            var root = json.RootElement;
            var intent = Text(root, "intent").ToLowerInvariant() switch
            {
                "peace" => Intent.Peace,
                "surrender" => Intent.Surrender,
                "give_loot" => Intent.GiveLoot,
                "leave" => Intent.Leave,
                "insult" => Intent.Insult,
                _ => Intent.None,
            };
            var persuasion = root.TryGetProperty("persuasion", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetSingle() : 0f;
            return new AiReply(intent, Math.Clamp(persuasion, -1f, 1f), Text(root, "yes"), Text(root, "no"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string Text(JsonElement root, string name)
    {
        var value = root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
        // The game would read angle brackets as formatting
        value = value.Replace('<', '‹').Replace('>', '›');
        return value.Length > 200 ? value[..200] + "…" : value;
    }
}
