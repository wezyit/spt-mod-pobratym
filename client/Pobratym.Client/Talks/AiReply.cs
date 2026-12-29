using System.Text.Json;

namespace Pobratym.Client.Talks;

/// <summary>How the AI read the player's words, with a line ready for each outcome.</summary>
/// <param name="Gift">The number of the thing that comes with a yes, 0 for nothing.</param>
/// <param name="Condition">What they say when the player must lower the weapon first.</param>
public sealed record AiReply(Intent Intent, float Persuasion, string Yes, string No, int Gift = 0, string Condition = "")
{
    /// <summary>Returns null when the model did not answer with the JSON it was asked for.</summary>
    public static AiReply? Parse(string text) => Fields(text) is { } fields ? From(fields) : null;

    /// <summary>What there is so far: the answer comes one field at a time.</summary>
    public static AiReply From(IReadOnlyDictionary<string, JsonElement> fields)
    {
        var intent = Text(fields, "intent").ToLowerInvariant() switch
        {
            "peace" => Intent.Peace,
            "surrender" => Intent.Surrender,
            "give_loot" => Intent.GiveLoot,
            "ask_gift" => Intent.Gift,
            "trade" => Intent.Trade,
            "leave" => Intent.Leave,
            "insult" => Intent.Insult,
            _ => Intent.None,
        };
        var persuasion = fields.TryGetValue("persuasion", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetSingle() : 0f;
        var gift = fields.TryGetValue("gift", out var g) && g.ValueKind == JsonValueKind.Number && g.TryGetInt32(out var number) ? number : 0;
        return new AiReply(intent, Math.Clamp(persuasion, -1f, 1f), Text(fields, "yes"), Text(fields, "no"), gift, Text(fields, "condition"));
    }

    /// <summary>True once the lines are all that is missing.</summary>
    public static bool CanDecide(IReadOnlyDictionary<string, JsonElement> fields) =>
        fields.ContainsKey("intent") && fields.ContainsKey("persuasion") && fields.ContainsKey("gift");

    /// <summary>The field with the words for that outcome.</summary>
    public static string LineOf(Outcome outcome) => outcome switch
    {
        Outcome.Conditional => "condition",
        Outcome.Refused => "no",
        _ => "yes",
    };

    public string For(Outcome outcome) => outcome switch
    {
        Outcome.Conditional => Condition,
        Outcome.Refused => No,
        _ => Yes,
    };

    /// <summary>The fields of the JSON object in a text, in their order. Null when there is none.</summary>
    internal static Dictionary<string, JsonElement>? Fields(string text)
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
            var fields = new Dictionary<string, JsonElement>();
            foreach (var field in json.RootElement.EnumerateObject())
            {
                fields[field.Name] = field.Value.Clone();
            }

            return fields;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Text(IReadOnlyDictionary<string, JsonElement> fields, string name) =>
        fields.TryGetValue(name, out var value) ? Clean(value) : "";

    internal static string Text(JsonElement root, string name) => root.TryGetProperty(name, out var value) ? Clean(value) : "";

    private static string Clean(JsonElement field)
    {
        // A bare number is that of a ready line
        var value = field.ValueKind == JsonValueKind.String ? field.GetString()!.Trim() : field.ValueKind == JsonValueKind.Number ? "#" + field.GetRawText() : "";
        // Only a sigh is no answer
        value = Delivery.Strip(value).Length == 0 ? "" : value;
        // The game would read angle brackets as formatting
        value = value.Replace('<', '‹').Replace('>', '›');
        return value.Length > 200 ? value[..200] + "…" : value;
    }
}
