using System.Text.Json.Serialization;

namespace Pobratym.Team;

/// <summary>Ids from <see cref="Catalog.Clothes"/>. Null, or something their side can't wear, is what the game picks.</summary>
public sealed class Outfit
{
    public string? Upper { get; set; }
    public string? Lower { get; set; }
    public string? Head { get; set; }

    public Outfit Copy() => new() { Upper = Upper, Lower = Lower, Head = Head };
}

public enum ClothingKind { Upper, Lower, Head }

/// <param name="Model">The file with its 3D model, null when it has none.</param>
public sealed record ClothingChoice(string Id, string Name, string? Model);

/// <summary>What the raid needs to know of an outfit: ids of body parts, null for the ones to leave as they are.</summary>
public sealed record BodyParts(string? Head, string? Body, string? Hands, string? Feet);

internal sealed class RawClothing
{
    [JsonPropertyName("_id")] public string Id { get; set; } = "";
    [JsonPropertyName("_name")] public string Name { get; set; } = "";
    [JsonPropertyName("_parent")] public string? Parent { get; set; }
    [JsonPropertyName("_type")] public string Type { get; set; } = "";
    [JsonPropertyName("_props")] public RawClothingProps Props { get; set; } = new();
}

internal sealed class RawClothingProps
{
    public string[]? Side { get; set; }
    public string? Body { get; set; }
    public string? Hands { get; set; }
    public string? Feet { get; set; }
    // A path for bodies, a name for voices
    public System.Text.Json.JsonElement? Prefab { get; set; }
}
