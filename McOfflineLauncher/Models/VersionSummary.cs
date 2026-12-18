namespace McOfflineLauncher.Models;

public sealed class VersionSummary
{
    public string Name { get; set; } = string.Empty;
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = "release";
    public string JsonPath { get; set; } = string.Empty;
    public string? InheritsFrom { get; set; }
    public string? GameVersion { get; set; }
    public string? ModLoader { get; set; }
    public int RequiredJavaMajor { get; set; } = 8;
    public bool IsJavaMajorDefaulted { get; set; }
    public string? ParseWarning { get; set; }

    public string LoaderDisplayName => ModLoader?.ToLowerInvariant() switch
    {
        "fabric" => "Fabric",
        "neoforge" => "NeoForge",
        "forge" => "Forge",
        "quilt" => "Quilt",
        _ => "原版"
    };

    public string SmartMatchLabel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(GameVersion))
            {
                return string.IsNullOrWhiteSpace(ModLoader) ? string.Empty : LoaderDisplayName;
            }

            return string.IsNullOrWhiteSpace(ModLoader)
                ? GameVersion
                : $"{GameVersion} · {LoaderDisplayName}";
        }
    }

    public string DisplayName =>
        string.IsNullOrEmpty(ParseWarning)
            ? $"{Name}  (Java {RequiredJavaMajor}+)"
            : $"{Name}  [配置异常]";

    public override string ToString() => DisplayName;
}
