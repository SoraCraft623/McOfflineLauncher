using System.Text.Json.Serialization;

namespace McOfflineLauncher.Models;

public enum OnlineContentType
{
    Mod,
    ResourcePack,
    ShaderPack
}

public sealed class ModDexPagedResponse<T>
{
    [JsonPropertyName("data")]
    public List<T> Data { get; set; } = [];

    [JsonPropertyName("meta")]
    public ModDexMeta? Meta { get; set; }
}

public sealed class ModDexMeta
{
    [JsonPropertyName("current_page")]
    public int CurrentPage { get; set; } = 1;

    [JsonPropertyName("last_page")]
    public int LastPage { get; set; } = 1;

    [JsonPropertyName("per_page")]
    public int PerPage { get; set; } = 20;

    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("platform")]
    public string? Platform { get; set; }

    [JsonPropertyName("platforms")]
    public List<string>? Platforms { get; set; }
}

public sealed class ModDexProject
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("slug")]
    public string Slug { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "mod";

    [JsonPropertyName("logo_url")]
    public string? LogoUrl { get; set; }

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = string.Empty;

    [JsonPropertyName("downloads_count")]
    public long DownloadsCount { get; set; }

    [JsonPropertyName("last_updated_at")]
    public DateTimeOffset? LastUpdatedAt { get; set; }

    [JsonPropertyName("rating")]
    public ModDexRating? Rating { get; set; }

    [JsonPropertyName("links")]
    public ModDexLinks? Links { get; set; }

    [JsonPropertyName("modrinth")]
    public ModDexPlatformRef? Modrinth { get; set; }

    [JsonPropertyName("curseforge")]
    public ModDexPlatformRef? CurseForge { get; set; }

    [JsonPropertyName("loaders")]
    public List<ModDexSlugName>? Loaders { get; set; }

    [JsonPropertyName("minecraft_versions")]
    public List<string>? MinecraftVersions { get; set; }

    /// <summary>
    /// "moddex" (Mod / Modpack via moddex.gg) or "modrinth" (ResourcePack / ShaderPack via api.modrinth.com).
    /// </summary>
    [JsonIgnore]
    public string ApiProvider { get; set; } = "moddex";

    [JsonIgnore]
    public OnlineContentType ContentType { get; set; } = OnlineContentType.Mod;

    [JsonIgnore]
    public string? ChineseName { get; set; }

    public bool HasChineseName => !string.IsNullOrWhiteSpace(ChineseName);
    public bool HasModrinth => !string.IsNullOrWhiteSpace(Modrinth?.Id);
    public bool HasCurseForge => !string.IsNullOrWhiteSpace(CurseForge?.Url) || CurseForge?.Id is not null;
    public bool HasIcon => !string.IsNullOrWhiteSpace(LogoUrl);

    public string Monogram =>
        string.IsNullOrWhiteSpace(Name) ? "M" : Name.Trim()[0].ToString().ToUpperInvariant();

    public string DownloadsText => DownloadsCount switch
    {
        >= 100_000_000 => $"{DownloadsCount / 100_000_000.0:F1}亿",
        >= 10_000 => $"{DownloadsCount / 10_000.0:F1}万",
        _ => $"{DownloadsCount}"
    };

    public string RatingText =>
        Rating is { Count: > 0, Average: > 0 }
            ? $"★ {Rating.Average:F1}"
            : string.Empty;

    public string LoadersText =>
        Loaders is { Count: > 0 }
            ? string.Join(" / ", Loaders.Select(l => l.Name).Where(n => !string.IsNullOrWhiteSpace(n)))
            : ContentType switch
            {
                OnlineContentType.ResourcePack => "资源包",
                OnlineContentType.ShaderPack => "光影包",
                _ => "通用"
            };

    public string SourceBadge
    {
        get
        {
            if (HasModrinth && HasCurseForge)
            {
                return "Modrinth · CF";
            }

            if (string.Equals(ApiProvider, "modrinth", StringComparison.OrdinalIgnoreCase) || HasModrinth)
            {
                return "Modrinth";
            }

            if (HasCurseForge)
            {
                return "CurseForge";
            }

            return "ModDex";
        }
    }
}

public sealed class ModDexRating
{
    [JsonPropertyName("average")]
    public double? Average { get; set; }

    [JsonPropertyName("count")]
    public int Count { get; set; }
}

public sealed class ModDexLinks
{
    [JsonPropertyName("web")]
    public string? Web { get; set; }
}

public sealed class ModDexPlatformRef
{
    [JsonPropertyName("id")]
    public object? RawId { get; set; }

    [JsonPropertyName("slug")]
    public string? Slug { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonIgnore]
    public string? Id => RawId?.ToString();
}

public sealed class ModDexSlugName
{
    [JsonPropertyName("slug")]
    public string Slug { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}

public sealed class ModDexFile
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("platform")]
    public string Platform { get; set; } = string.Empty;

    [JsonPropertyName("modrinth_version_id")]
    public string? ModrinthVersionId { get; set; }

    [JsonPropertyName("sha1")]
    public string? Sha1 { get; set; }

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("version_number")]
    public string VersionNumber { get; set; } = string.Empty;

    [JsonPropertyName("release_type")]
    public string ReleaseType { get; set; } = "release";

    [JsonPropertyName("minecraft_versions")]
    public List<string> MinecraftVersions { get; set; } = [];

    [JsonPropertyName("loaders")]
    public List<string> Loaders { get; set; } = [];

    [JsonPropertyName("file_name")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("file_size")]
    public long FileSize { get; set; }

    [JsonPropertyName("released_at")]
    public DateTimeOffset? ReleasedAt { get; set; }

    [JsonPropertyName("download_url")]
    public string? DownloadUrl { get; set; }

    [JsonPropertyName("platform_url")]
    public string? PlatformUrl { get; set; }

    [JsonIgnore]
    public string? DirectCdnUrl { get; set; }

    [JsonIgnore]
    public bool IsInstalledLocally { get; set; }

    [JsonIgnore]
    public bool IsRecommended { get; set; }

    [JsonIgnore]
    public string? RecommendedTooltip { get; set; }

    [JsonIgnore]
    public List<ModDexDependency> Dependencies { get; set; } = [];

    [JsonIgnore]
    public bool CanDirectDownload => !string.IsNullOrWhiteSpace(DirectCdnUrl);

    public int RequiredDependencyCount => Dependencies.Count(d => d.IsRequired);
    public bool HasRequiredDependencies => RequiredDependencyCount > 0;
    public string DependencyBadgeText => RequiredDependencyCount > 0 ? $"需 {RequiredDependencyCount} 个前置" : string.Empty;
    public string DependencyTooltip => RequiredDependencyCount > 0
        ? $"此版本有 {RequiredDependencyCount} 个必需前置依赖，点击下载时会自动检测并提示一键补全"
        : string.Empty;

    public string TitleText => !string.IsNullOrWhiteSpace(DisplayName) ? DisplayName : FileName;

    public string ReleaseTypeBadge => ReleaseType.ToLowerInvariant() switch
    {
        "release" => "正式版",
        "beta" => "Beta",
        "alpha" => "Alpha",
        _ => ReleaseType
    };

    public string SizeText => FileSize switch
    {
        >= 1024L * 1024L => $"{FileSize / (1024.0 * 1024.0):F2} MB",
        >= 1024L => $"{FileSize / 1024.0:F1} KB",
        > 0 => $"{FileSize} B",
        _ => "未知大小"
    };

    public string MetadataLine
    {
        get
        {
            var parts = new List<string>();
            if (MinecraftVersions.Count > 0)
            {
                string mc = MinecraftVersions.Count > 3
                    ? $"{string.Join("/", MinecraftVersions.Take(3))}..."
                    : string.Join("/", MinecraftVersions);
                parts.Add($"MC {mc}");
            }
            if (Loaders.Count > 0)
            {
                parts.Add(string.Join("/", Loaders));
            }
            parts.Add(SizeText);
            if (!string.IsNullOrWhiteSpace(FileName))
            {
                parts.Add(FileName);
            }
            return string.Join(" · ", parts);
        }
    }

    public string ActionButtonText => IsInstalledLocally
        ? "已安装 ✓"
        : CanDirectDownload ? "下载" : "网页";

    public string PrimaryMcVersionBadge => MinecraftVersions.Count switch
    {
        0 => string.Empty,
        1 => $"MC {MinecraftVersions[0]}",
        2 => $"MC {MinecraftVersions[0]} / {MinecraftVersions[1]}",
        _ => $"MC {MinecraftVersions[0]} 等{MinecraftVersions.Count}版"
    };

    public string CompactFileInfo => $"{SizeText} · {FileName}";
}

public sealed class ModDexDependency
{
    public string? ProjectId { get; set; }
    public string? VersionId { get; set; }
    public string? FileName { get; set; }
    public string DependencyType { get; set; } = "required";

    public bool IsRequired => string.Equals(DependencyType, "required", StringComparison.OrdinalIgnoreCase);
    public bool IsOptional => string.Equals(DependencyType, "optional", StringComparison.OrdinalIgnoreCase);
    public bool IsIncompatible => string.Equals(DependencyType, "incompatible", StringComparison.OrdinalIgnoreCase);
}

public sealed class ResolvedModDependency
{
    public string ProjectId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public ModDexFile? File { get; set; }
    public bool IsAlreadyInstalled { get; set; }
    public string? ErrorMessage { get; set; }

    public bool CanDownload => !IsAlreadyInstalled && File is { CanDirectDownload: true };
}

// Internal DTOs for official Modrinth v2 API (Resource Packs, Shader Packs & Mod Dependency Metadata)
internal sealed class ModrinthSearchResponse
{
    [JsonPropertyName("hits")]
    public List<ModrinthSearchHit> Hits { get; set; } = [];

    [JsonPropertyName("offset")]
    public int Offset { get; set; }

    [JsonPropertyName("limit")]
    public int Limit { get; set; }

    [JsonPropertyName("total_hits")]
    public int TotalHits { get; set; }
}

internal sealed class ModrinthSearchHit
{
    [JsonPropertyName("project_id")]
    public string ProjectId { get; set; } = string.Empty;

    [JsonPropertyName("slug")]
    public string Slug { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("icon_url")]
    public string? IconUrl { get; set; }

    [JsonPropertyName("downloads")]
    public long Downloads { get; set; }

    [JsonPropertyName("categories")]
    public List<string>? Categories { get; set; }

    [JsonPropertyName("versions")]
    public List<string>? Versions { get; set; }

    [JsonPropertyName("date_modified")]
    public DateTimeOffset? DateModified { get; set; }
}

internal sealed class ModrinthProjectDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("slug")]
    public string Slug { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;
}

internal sealed class ModrinthVersionDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("project_id")]
    public string? ProjectId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("version_number")]
    public string VersionNumber { get; set; } = string.Empty;

    [JsonPropertyName("version_type")]
    public string VersionType { get; set; } = "release";

    [JsonPropertyName("game_versions")]
    public List<string> GameVersions { get; set; } = [];

    [JsonPropertyName("loaders")]
    public List<string> Loaders { get; set; } = [];

    [JsonPropertyName("date_published")]
    public DateTimeOffset? DatePublished { get; set; }

    [JsonPropertyName("files")]
    public List<ModrinthVersionFileDto> Files { get; set; } = [];

    [JsonPropertyName("dependencies")]
    public List<ModrinthDependencyDto>? Dependencies { get; set; }
}

internal sealed class ModrinthDependencyDto
{
    [JsonPropertyName("version_id")]
    public string? VersionId { get; set; }

    [JsonPropertyName("project_id")]
    public string? ProjectId { get; set; }

    [JsonPropertyName("file_name")]
    public string? FileName { get; set; }

    [JsonPropertyName("dependency_type")]
    public string? DependencyType { get; set; }
}

internal sealed class ModrinthVersionFileDto
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("filename")]
    public string Filename { get; set; } = string.Empty;

    [JsonPropertyName("primary")]
    public bool Primary { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("hashes")]
    public Dictionary<string, string>? Hashes { get; set; }
}
