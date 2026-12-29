using System.Text.Json;

namespace Pobratym.Client.Talks;

/// <summary>How the AI read the player's words, with a line ready for either outcome.</summary>
/// <param name="Gift">The number of the thing that comes with a yes, 0 for nothing.</param>
public sealed record AiReply(Intent Intent, float Persuasion, string Yes, string No, int Gift = 0)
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
                "ask_gift" => Intent.Gift,
                "leave" => Intent.Leave,
                "insult" => Intent.Insult,
                _ => Intent.None,
            };
            var persuasion = root.TryGetProperty("persuasion", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetSingle() : 0f;
            var gift = root.TryGetProperty("gift", out var g) && g.ValueKind == JsonValueKind.Number && g.TryGetInt32(out var number) ? number : 0;
            return new AiReply(intent, Math.Clamp(persuasion, -1f, 1f), Text(root, "yes"), Text(root, "no"), gift);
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
