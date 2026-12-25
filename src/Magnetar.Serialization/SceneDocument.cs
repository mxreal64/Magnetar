using System.Text.Json;

namespace Magnetar.Serialization;

/// <summary>
/// Diff-friendly text scene representation supporting prefab base references and component overrides.
/// </summary>
public sealed class SceneDocument
{
    public int FormatVersion { get; set; } = 1;
    public string Name { get; set; } = "Untitled";
    public List<SceneEntityRecord> Entities { get; set; } = [];

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static SceneDocument FromJson(string json) =>
        JsonSerializer.Deserialize<SceneDocument>(json, JsonOpts)
        ?? throw new InvalidDataException("Failed to deserialize SceneDocument JSON.");
}

public sealed class SceneEntityRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Entity";
    public string? PrefabSource { get; set; }
    public Dictionary<string, JsonElement> Components { get; set; } = [];
}
