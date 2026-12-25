using System.Text.Json;

namespace Magnetar.Assets;

/// <summary>Stable 128-bit asset identifier persisted in <c>.meta</c> sidecar files.</summary>
public readonly record struct AssetGuid(Guid Value)
{
    public static readonly AssetGuid Empty = new(Guid.Empty);
    public bool IsValid => Value != Guid.Empty;

    public static AssetGuid New() => new(Guid.NewGuid());
    public static AssetGuid Parse(string text) => new(Guid.Parse(text));
    public override string ToString() => Value.ToString("N");
}

/// <summary>Sidecar metadata stored alongside every source asset as <c>&lt;asset&gt;.meta</c>.</summary>
public sealed class AssetMeta
{
    public string Guid { get; set; } = string.Empty;
    public string Importer { get; set; } = "Default";
    public int Version { get; set; } = 1;
    public Dictionary<string, string> Settings { get; set; } = [];

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static AssetMeta GetOrCreateForFile(string assetFilePath, string importer = "Default")
    {
        string metaPath = $"{assetFilePath}.meta";
        if (File.Exists(metaPath))
        {
            string json = File.ReadAllText(metaPath);
            AssetMeta? loaded = JsonSerializer.Deserialize<AssetMeta>(json);
            if (loaded is not null && System.Guid.TryParse(loaded.Guid, out _))
            {
                return loaded;
            }
        }

        var meta = new AssetMeta
        {
            Guid = AssetGuid.New().ToString(),
            Importer = importer,
            Version = 1
        };
        File.WriteAllText(metaPath, JsonSerializer.Serialize(meta, JsonOpts));
        return meta;
    }
}
