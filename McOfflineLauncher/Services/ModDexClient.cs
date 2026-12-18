using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public sealed class ModDexClient : IDisposable
{
    public const string BaseApiUrl = "https://moddex.gg/api/v2";
    public const string ModrinthBaseApiUrl = "https://api.modrinth.com/v2";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _apiHttp;
    private readonly HttpClient _downloadHttp;
    private readonly bool _ownsClients;

    public ModDexClient(HttpClient? apiHttp = null, HttpClient? downloadHttp = null)
    {
        if (apiHttp is not null)
        {
            _apiHttp = apiHttp;
            _downloadHttp = downloadHttp ?? apiHttp;
            _ownsClients = false;
        }
        else
        {
            _apiHttp = CreateDefaultClient(TimeSpan.FromSeconds(15));
            _downloadHttp = CreateDefaultClient(TimeSpan.FromMinutes(3));
            _ownsClients = true;
        }
    }

    private static HttpClient CreateDefaultClient(TimeSpan timeout)
    {
        var client = new HttpClient
        {
            Timeout = timeout
        };
        // Compliant descriptive User-Agent per Modrinth & ModDex API guidelines
        client.DefaultRequestHeaders.UserAgent.ParseAdd("McOfflineLauncher/1.2.0 (https://github.com/liunico623-cmyk/McOfflineLauncher)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    public static string GetTargetSubfolderName(OnlineContentType contentType) => contentType switch
    {
        OnlineContentType.Mod => "mods",
        OnlineContentType.ResourcePack => "resourcepacks",
        OnlineContentType.ShaderPack => "shaderpacks",
        _ => "mods"
    };

    public static string BuildSearchUrl(
        string? query,
        string? loader = null,
        string? minecraftVersion = null,
        string? sort = null,
        int page = 1,
        int perPage = 15)
    {
        var queryParams = new List<string>
        {
            "type=mod",
            $"page={Math.Max(1, page)}",
            $"per_page={Math.Clamp(perPage, 1, 50)}"
        };

        string trimmedQuery = (query ?? string.Empty).Trim();
        if (trimmedQuery.Length >= 3)
        {
            queryParams.Add($"q={Uri.EscapeDataString(trimmedQuery)}");
        }

        if (!string.IsNullOrWhiteSpace(loader) && !string.Equals(loader, "all", StringComparison.OrdinalIgnoreCase))
        {
            queryParams.Add($"loaders={Uri.EscapeDataString(loader.Trim().ToLowerInvariant())}");
        }

        if (!string.IsNullOrWhiteSpace(minecraftVersion))
        {
            queryParams.Add($"minecraft_versions={Uri.EscapeDataString(minecraftVersion.Trim())}");
        }

        string effectiveSort = !string.IsNullOrWhiteSpace(sort)
            ? sort.Trim()
            : trimmedQuery.Length >= 3 ? "relevance" : "downloads_count";
        queryParams.Add($"sort={Uri.EscapeDataString(effectiveSort)}");

        return $"{BaseApiUrl}/projects?{string.Join("&", queryParams)}";
    }

    public static string BuildModrinthSearchUrl(
        OnlineContentType contentType,
        string? query,
        string? loader = null,
        string? minecraftVersion = null,
        string? sort = null,
        int page = 1,
        int perPage = 15)
    {
        string mrType = contentType switch
        {
            OnlineContentType.ResourcePack => "resourcepack",
            OnlineContentType.ShaderPack => "shader",
            _ => "mod"
        };

        int limit = Math.Clamp(perPage, 1, 50);
        int offset = (Math.Max(1, page) - 1) * limit;

        var facets = new List<List<string>>
        {
            new() { $"project_type:{mrType}" }
        };

        if (!string.IsNullOrWhiteSpace(minecraftVersion))
        {
            facets.Add([$"versions:{minecraftVersion.Trim()}"]);
        }

        if (!string.IsNullOrWhiteSpace(loader) && !string.Equals(loader, "all", StringComparison.OrdinalIgnoreCase))
        {
            facets.Add([$"categories:{loader.Trim().ToLowerInvariant()}"]);
        }

        string trimmedQuery = (query ?? string.Empty).Trim();
        string index = sort?.Trim().ToLowerInvariant() switch
        {
            "downloads_count" or "downloads" => "downloads",
            "last_updated_at" or "updated" => "updated",
            "bayesian_rating" or "follows" => "follows",
            _ => trimmedQuery.Length > 0 ? "relevance" : "downloads"
        };

        var queryParams = new List<string>
        {
            $"limit={limit}",
            $"offset={offset}",
            $"index={index}",
            $"facets={Uri.EscapeDataString(JsonSerializer.Serialize(facets))}"
        };

        if (!string.IsNullOrEmpty(trimmedQuery))
        {
            queryParams.Add($"query={Uri.EscapeDataString(trimmedQuery)}");
        }

        return $"{ModrinthBaseApiUrl}/search?{string.Join("&", queryParams)}";
    }

    public static string BuildModrinthVersionsUrl(
        string projectId,
        string? loader = null,
        string? minecraftVersion = null)
    {
        var queryParams = new List<string>();
        if (!string.IsNullOrWhiteSpace(minecraftVersion))
        {
            string arr = JsonSerializer.Serialize(new[] { minecraftVersion.Trim() });
            queryParams.Add($"game_versions={Uri.EscapeDataString(arr)}");
        }

        if (!string.IsNullOrWhiteSpace(loader) && !string.Equals(loader, "all", StringComparison.OrdinalIgnoreCase))
        {
            string arr = JsonSerializer.Serialize(new[] { loader.Trim().ToLowerInvariant() });
            queryParams.Add($"loaders={Uri.EscapeDataString(arr)}");
        }

        string suffix = queryParams.Count > 0 ? "?" + string.Join("&", queryParams) : string.Empty;
        return $"{ModrinthBaseApiUrl}/project/{Uri.EscapeDataString(projectId.Trim())}/version{suffix}";
    }

    public static string BuildFilesUrl(
        long projectId,
        string? platform = null,
        string? loader = null,
        string? minecraftVersion = null,
        int page = 1,
        int perPage = 25)
    {
        var queryParams = new List<string>
        {
            $"page={Math.Max(1, page)}",
            $"per_page={Math.Clamp(perPage, 1, 50)}"
        };

        if (!string.IsNullOrWhiteSpace(platform))
        {
            queryParams.Add($"platform={Uri.EscapeDataString(platform.Trim().ToLowerInvariant())}");
        }

        if (!string.IsNullOrWhiteSpace(loader) && !string.Equals(loader, "all", StringComparison.OrdinalIgnoreCase))
        {
            queryParams.Add($"loader={Uri.EscapeDataString(loader.Trim().ToLowerInvariant())}");
        }

        if (!string.IsNullOrWhiteSpace(minecraftVersion))
        {
            queryParams.Add($"minecraft_version={Uri.EscapeDataString(minecraftVersion.Trim())}");
        }

        return $"{BaseApiUrl}/projects/{projectId}/files?{string.Join("&", queryParams)}";
    }

    public static string? BuildModrinthCdnUrl(string? modrinthProjectId, string? modrinthVersionId, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(modrinthProjectId) ||
            string.IsNullOrWhiteSpace(modrinthVersionId) ||
            string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        string safeFile = Path.GetFileName(fileName.Trim());
        if (string.IsNullOrWhiteSpace(safeFile))
        {
            return null;
        }

        return $"https://cdn.modrinth.com/data/{Uri.EscapeDataString(modrinthProjectId.Trim())}/versions/{Uri.EscapeDataString(modrinthVersionId.Trim())}/{Uri.EscapeDataString(safeFile)}";
    }

    /// <summary>
    /// Searches online content by category:
    /// - Mod: ModDex API v2 (https://moddex.gg/api/v2)
    /// - ResourcePack / ShaderPack: Modrinth public API v2 (https://api.modrinth.com/v2)
    /// </summary>
    public async Task<ModDexPagedResponse<ModDexProject>> SearchAsync(
        OnlineContentType contentType,
        string? query,
        string? loader = null,
        string? minecraftVersion = null,
        string? sort = null,
        int page = 1,
        int perPage = 15,
        CancellationToken cancellationToken = default)
    {
        if (contentType is OnlineContentType.ResourcePack or OnlineContentType.ShaderPack)
        {
            return await SearchModrinthDirectAsync(contentType, query, loader, minecraftVersion, sort, page, perPage, cancellationToken);
        }

        string trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length is > 0 and < 3)
        {
            throw new ArgumentException("ModDex 搜索关键词至少需要 3 个字符（留空可浏览热门 Mod）。", nameof(query));
        }

        string url = BuildSearchUrl(trimmed, loader, minecraftVersion, sort, page, perPage);
        using var response = await _apiHttp.GetAsync(url, cancellationToken);
        await EnsureSuccessWithFriendlyMessageAsync(response, cancellationToken);

        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        var paged = JsonSerializer.Deserialize<ModDexPagedResponse<ModDexProject>>(json, JsonOptions)
            ?? new ModDexPagedResponse<ModDexProject>();

        foreach (var item in paged.Data)
        {
            item.ApiProvider = "moddex";
            item.ContentType = contentType;
        }

        return paged;
    }

    public Task<ModDexPagedResponse<ModDexProject>> SearchModsAsync(
        string? query,
        string? loader = null,
        string? minecraftVersion = null,
        string? sort = null,
        int page = 1,
        int perPage = 15,
        CancellationToken cancellationToken = default) =>
        SearchAsync(OnlineContentType.Mod, query, loader, minecraftVersion, sort, page, perPage, cancellationToken);

    public Task<ModDexPagedResponse<ModDexProject>> SearchModrinthAsync(
        OnlineContentType contentType,
        string? query,
        string? loader = null,
        string? minecraftVersion = null,
        string? sort = null,
        int page = 1,
        int perPage = 15,
        CancellationToken cancellationToken = default) =>
        SearchModrinthDirectAsync(contentType, query, loader, minecraftVersion, sort, page, perPage, cancellationToken);

    public async Task<ModDexPagedResponse<ModDexProject>> SearchModDexSupplementAsync(
        string? query,
        string? loader = null,
        string? minecraftVersion = null,
        string? sort = null,
        int page = 1,
        int perPage = 15,
        CancellationToken cancellationToken = default)
    {
        string trimmed = (query ?? string.Empty).Trim();
        // ModDex enforces 3-200 chars when q is supplied; skip cleanly for 1-2 char queries
        if (trimmed.Length is > 0 and < 3)
        {
            return new ModDexPagedResponse<ModDexProject>();
        }

        return await SearchAsync(OnlineContentType.Mod, trimmed, loader, minecraftVersion, sort, page, perPage, cancellationToken);
    }

    /// <summary>
    /// Merges background ModDex results (CurseForge + Modrinth index) into fast primary Modrinth results:
    /// - Enriches duplicate items with CurseForge metadata & ratings
    /// - Returns newly discovered unique items (e.g. CurseForge-exclusive mods) to append to the UI list.
    /// </summary>
    public static List<ModDexProject> MergeAggregatedResults(
        IList<ModDexProject> primaryProjects,
        IEnumerable<ModDexProject> secondaryProjects)
    {
        var byModrinthId = new Dictionary<string, ModDexProject>(StringComparer.OrdinalIgnoreCase);
        var bySlug = new Dictionary<string, ModDexProject>(StringComparer.OrdinalIgnoreCase);
        var byNormName = new Dictionary<string, ModDexProject>(StringComparer.OrdinalIgnoreCase);

        static string Norm(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            var chars = s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray();
            return new string(chars);
        }

        foreach (var p in primaryProjects)
        {
            if (!string.IsNullOrWhiteSpace(p.Modrinth?.Id)) byModrinthId[p.Modrinth.Id] = p;
            if (!string.IsNullOrWhiteSpace(p.Slug)) bySlug[p.Slug] = p;
            string n = Norm(p.Name);
            if (n.Length >= 2) byNormName[n] = p;
        }

        var newlyAdded = new List<ModDexProject>();
        foreach (var candidate in secondaryProjects)
        {
            ModDexProject? existing = null;
            if (!string.IsNullOrWhiteSpace(candidate.Modrinth?.Id))
            {
                byModrinthId.TryGetValue(candidate.Modrinth.Id, out existing);
            }
            if (existing is null && !string.IsNullOrWhiteSpace(candidate.Slug))
            {
                bySlug.TryGetValue(candidate.Slug, out existing);
            }
            if (existing is null)
            {
                string n = Norm(candidate.Name);
                if (n.Length >= 2) byNormName.TryGetValue(n, out existing);
            }

            if (existing is not null)
            {
                if (existing.CurseForge is null && candidate.CurseForge is not null)
                {
                    existing.CurseForge = candidate.CurseForge;
                }
                if (existing.Rating is null && candidate.Rating is { Count: > 0 })
                {
                    existing.Rating = candidate.Rating;
                }
                continue;
            }

            newlyAdded.Add(candidate);
            if (!string.IsNullOrWhiteSpace(candidate.Modrinth?.Id)) byModrinthId[candidate.Modrinth.Id] = candidate;
            if (!string.IsNullOrWhiteSpace(candidate.Slug)) bySlug[candidate.Slug] = candidate;
            string normName = Norm(candidate.Name);
            if (normName.Length >= 2) byNormName[normName] = candidate;
        }

        return newlyAdded;
    }

    private async Task<ModDexPagedResponse<ModDexProject>> SearchModrinthDirectAsync(
        OnlineContentType contentType,
        string? query,
        string? loader,
        string? minecraftVersion,
        string? sort,
        int page,
        int perPage,
        CancellationToken cancellationToken)
    {
        string url = BuildModrinthSearchUrl(contentType, query, loader, minecraftVersion, sort, page, perPage);
        using var response = await _apiHttp.GetAsync(url, cancellationToken);
        await EnsureSuccessWithFriendlyMessageAsync(response, cancellationToken);

        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        var mr = JsonSerializer.Deserialize<ModrinthSearchResponse>(json, JsonOptions)
            ?? new ModrinthSearchResponse();

        string webSegment = contentType switch
        {
            OnlineContentType.ShaderPack => "shader",
            OnlineContentType.ResourcePack => "resourcepack",
            _ => "mod"
        };
        int limit = Math.Clamp(perPage, 1, 50);
        int lastPage = Math.Max(1, (int)Math.Ceiling(mr.TotalHits / (double)limit));

        var result = new ModDexPagedResponse<ModDexProject>
        {
            Meta = new ModDexMeta
            {
                CurrentPage = Math.Max(1, page),
                LastPage = lastPage,
                PerPage = limit,
                Total = mr.TotalHits,
                Platform = "modrinth"
            }
        };

        foreach (var hit in mr.Hits)
        {
            string webUrl = $"https://modrinth.com/{webSegment}/{hit.Slug}";
            List<ModDexSlugName>? loadersList = null;
            if (hit.Categories is not null)
            {
                if (contentType == OnlineContentType.ShaderPack)
                {
                    loadersList = hit.Categories
                        .Where(c => c is "iris" or "optifine" or "canvas" or "vanilla")
                        .Select(c => new ModDexSlugName { Slug = c, Name = FormatLoaderDisplay(c) })
                        .ToList();
                }
                else if (contentType == OnlineContentType.Mod)
                {
                    loadersList = hit.Categories
                        .Where(c => c is "fabric" or "neoforge" or "forge" or "quilt")
                        .Select(c => new ModDexSlugName { Slug = c, Name = FormatLoaderDisplay(c) })
                        .ToList();
                }
            }

            result.Data.Add(new ModDexProject
            {
                Name = hit.Title,
                Slug = hit.Slug,
                Type = webSegment,
                LogoUrl = hit.IconUrl,
                Summary = hit.Description,
                DownloadsCount = hit.Downloads,
                LastUpdatedAt = hit.DateModified,
                MinecraftVersions = hit.Versions,
                Loaders = loadersList is { Count: > 0 } ? loadersList : null,
                Links = new ModDexLinks { Web = webUrl },
                Modrinth = new ModDexPlatformRef
                {
                    RawId = hit.ProjectId,
                    Slug = hit.Slug,
                    Url = webUrl
                },
                ApiProvider = "modrinth",
                ContentType = contentType
            });
        }

        return result;
    }

    private static string FormatLoaderDisplay(string slug) => slug.ToLowerInvariant() switch
    {
        "fabric" => "Fabric",
        "neoforge" => "NeoForge",
        "forge" => "Forge",
        "quilt" => "Quilt",
        "iris" => "Iris",
        "optifine" => "OptiFine",
        "canvas" => "Canvas",
        "vanilla" => "Vanilla",
        _ => slug
    };

    public async Task<ModDexPagedResponse<ModDexFile>> GetProjectFilesAsync(
        ModDexProject project,
        string? loader = null,
        string? minecraftVersion = null,
        string? installedTargetDirectory = null,
        int page = 1,
        int perPage = 25,
        CancellationToken cancellationToken = default)
    {
        var installedFiles = CollectInstalledFileNames(installedTargetDirectory);

        if (string.Equals(project.ApiProvider, "modrinth", StringComparison.OrdinalIgnoreCase))
        {
            return await GetModrinthDirectFilesAsync(project, loader, minecraftVersion, installedFiles, cancellationToken);
        }

        // For ModDex projects that are hosted on Modrinth, prefer fetching official Modrinth versions
        // directly so every version carries complete dependency metadata + official CDN URL + SHA-1.
        // Seamlessly fall back to ModDex /files if Modrinth fails or returns nothing.
        if (project.HasModrinth)
        {
            try
            {
                var mrResult = await GetModrinthDirectFilesAsync(project, loader, minecraftVersion, installedFiles, cancellationToken);
                if (mrResult.Data.Count > 0)
                {
                    return mrResult;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Fallback to ModDex /files below
            }
        }

        string? preferredPlatform = project.HasModrinth ? "modrinth" : null;
        string url = BuildFilesUrl(project.Id, preferredPlatform, loader, minecraftVersion, page, perPage);

        using var response = await _apiHttp.GetAsync(url, cancellationToken);
        await EnsureSuccessWithFriendlyMessageAsync(response, cancellationToken);

        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        var result = JsonSerializer.Deserialize<ModDexPagedResponse<ModDexFile>>(json, JsonOptions)
            ?? new ModDexPagedResponse<ModDexFile>();

        if (result.Data.Count == 0 && preferredPlatform == "modrinth" && project.HasCurseForge)
        {
            string cfUrl = BuildFilesUrl(project.Id, "curseforge", loader, minecraftVersion, page, perPage);
            using var cfResp = await _apiHttp.GetAsync(cfUrl, cancellationToken);
            if (cfResp.IsSuccessStatusCode)
            {
                string cfJson = await cfResp.Content.ReadAsStringAsync(cancellationToken);
                result = JsonSerializer.Deserialize<ModDexPagedResponse<ModDexFile>>(cfJson, JsonOptions) ?? result;
            }
        }

        foreach (var file in result.Data)
        {
            if (string.Equals(file.Platform, "modrinth", StringComparison.OrdinalIgnoreCase))
            {
                file.DirectCdnUrl = BuildModrinthCdnUrl(project.Modrinth?.Id, file.ModrinthVersionId, file.FileName);
            }

            if (!string.IsNullOrWhiteSpace(file.FileName))
            {
                file.IsInstalledLocally = installedFiles.Contains(Path.GetFileName(file.FileName));
            }
        }

        return result;
    }

    /// <summary>
    /// Marks the best matching file for the user's currently selected Minecraft version & loader
    /// as recommended and sorts compatible / release / newest versions to the top.
    /// </summary>
    public static void ApplySmartRecommendations(
        List<ModDexFile> files,
        string? targetGameVersion,
        string? targetLoader,
        OnlineContentType contentType)
    {
        if (files.Count == 0)
        {
            return;
        }

        foreach (var f in files)
        {
            f.IsRecommended = false;
            f.RecommendedTooltip = null;
        }

        string mcVer = (targetGameVersion ?? string.Empty).Trim();
        string loader = (targetLoader ?? string.Empty).Trim().ToLowerInvariant();
        bool hasTargetVersion = !string.IsNullOrEmpty(mcVer);
        bool checkLoader = contentType == OnlineContentType.Mod &&
                           !string.IsNullOrEmpty(loader) &&
                           !string.Equals(loader, "all", StringComparison.OrdinalIgnoreCase);

        if (!hasTargetVersion && !checkLoader)
        {
            return;
        }

        bool MatchesFile(ModDexFile f)
        {
            if (hasTargetVersion)
            {
                bool verHit = f.MinecraftVersions.Any(v => string.Equals(v.Trim(), mcVer, StringComparison.OrdinalIgnoreCase));
                if (!verHit)
                {
                    return false;
                }
            }

            if (checkLoader && f.Loaders.Count > 0)
            {
                bool loaderHit = f.Loaders.Any(l =>
                    string.Equals(l.Trim(), loader, StringComparison.OrdinalIgnoreCase) ||
                    (loader == "quilt" && string.Equals(l.Trim(), "fabric", StringComparison.OrdinalIgnoreCase)));
                if (!loaderHit)
                {
                    return false;
                }
            }

            return true;
        }

        static int ReleaseRank(string releaseType) => releaseType.ToLowerInvariant() switch
        {
            "release" => 0,
            "beta" => 1,
            "alpha" => 2,
            _ => 3
        };

        var ordered = files
            .OrderByDescending(MatchesFile)
            .ThenBy(f => ReleaseRank(f.ReleaseType))
            .ThenByDescending(f => f.ReleasedAt ?? DateTimeOffset.MinValue)
            .ToList();

        files.Clear();
        files.AddRange(ordered);

        // Highlight the top best matching version with the "★ 推荐" badge
        var best = files.FirstOrDefault(MatchesFile);
        if (best is not null)
        {
            best.IsRecommended = true;
            string reasonTarget = checkLoader && hasTargetVersion
                ? $"{mcVer} · {loader}"
                : hasTargetVersion ? mcVer : loader;
            best.RecommendedTooltip = $"推荐版本：自动匹配当前游戏环境（{reasonTarget}）";
        }
    }

    /// <summary>
    /// Resolves required Modrinth dependencies (including transitive required dependencies up to 2 hops)
    /// and checks whether each dependency is already installed in <paramref name="modsDirectory"/>.
    /// </summary>
    public async Task<List<ResolvedModDependency>> ResolveRequiredDependenciesAsync(
        ModDexFile file,
        string? preferredLoader,
        string? preferredMcVersion,
        string? modsDirectory,
        CancellationToken cancellationToken = default)
    {
        var results = new List<ResolvedModDependency>();
        var initialDeps = file.Dependencies.Where(d => d.IsRequired).ToList();
        if (initialDeps.Count == 0)
        {
            return results;
        }

        var installedFiles = CollectInstalledFileNames(modsDirectory);
        var installedModIds = ContentManagerService.CollectInstalledModIdentifiers(modsDirectory);

        string? effectiveLoader = !string.IsNullOrWhiteSpace(preferredLoader) && !string.Equals(preferredLoader, "all", StringComparison.OrdinalIgnoreCase)
            ? preferredLoader.Trim().ToLowerInvariant()
            : file.Loaders.FirstOrDefault()?.Trim().ToLowerInvariant();

        string? effectiveMcVer = !string.IsNullOrWhiteSpace(preferredMcVersion)
            ? preferredMcVersion.Trim()
            : file.MinecraftVersions.FirstOrDefault()?.Trim();

        var visitedProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(ModDexDependency Dep, int Depth)>();

        foreach (var dep in initialDeps)
        {
            queue.Enqueue((dep, 0));
        }

        const int maxDepth = 2;
        const int maxTotalDeps = 12;

        while (queue.Count > 0 && results.Count < maxTotalDeps)
        {
            var (dep, depth) = queue.Dequeue();

            string? projectId = dep.ProjectId?.Trim();
            string? versionId = dep.VersionId?.Trim();
            if (string.IsNullOrEmpty(projectId) && string.IsNullOrEmpty(versionId))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(projectId) && !visitedProjects.Add(projectId))
            {
                continue;
            }

            try
            {
                ModrinthVersionDto? selectedVer = null;

                // 1. If dependency pins an exact version_id, fetch it directly
                if (!string.IsNullOrEmpty(versionId))
                {
                    using var verResp = await _apiHttp.GetAsync($"{ModrinthBaseApiUrl}/version/{Uri.EscapeDataString(versionId)}", cancellationToken);
                    if (verResp.IsSuccessStatusCode)
                    {
                        string verJson = await verResp.Content.ReadAsStringAsync(cancellationToken);
                        selectedVer = JsonSerializer.Deserialize<ModrinthVersionDto>(verJson, JsonOptions);
                        if (string.IsNullOrEmpty(projectId) && !string.IsNullOrWhiteSpace(selectedVer?.ProjectId))
                        {
                            projectId = selectedVer.ProjectId.Trim();
                            if (!visitedProjects.Add(projectId))
                            {
                                continue;
                            }
                        }
                    }
                }

                // 2. Fetch project metadata (friendly Title & Slug)
                ModrinthProjectDto? projectInfo = null;
                if (!string.IsNullOrEmpty(projectId))
                {
                    using var projResp = await _apiHttp.GetAsync($"{ModrinthBaseApiUrl}/project/{Uri.EscapeDataString(projectId)}", cancellationToken);
                    if (projResp.IsSuccessStatusCode)
                    {
                        string projJson = await projResp.Content.ReadAsStringAsync(cancellationToken);
                        projectInfo = JsonSerializer.Deserialize<ModrinthProjectDto>(projJson, JsonOptions);
                    }
                }

                // 3. If no pinned version, query compatible versions for loader + MC version
                if (selectedVer is null && !string.IsNullOrEmpty(projectId))
                {
                    selectedVer = await FindBestModrinthVersionAsync(projectId, effectiveLoader, effectiveMcVer, cancellationToken);
                }

                string title = !string.IsNullOrWhiteSpace(projectInfo?.Title) ? projectInfo.Title : (projectId ?? "未知依赖");
                string slug = projectInfo?.Slug ?? string.Empty;

                if (selectedVer is null)
                {
                    results.Add(new ResolvedModDependency
                    {
                        ProjectId = projectId ?? string.Empty,
                        ProjectName = title,
                        Slug = slug,
                        IsAlreadyInstalled = IsDependencyInstalledLocally(slug, title, null, installedFiles, installedModIds),
                        ErrorMessage = $"未找到适配 {effectiveMcVer ?? "当前版本"} 的可下载文件"
                    });
                    continue;
                }

                var primaryFile = selectedVer.Files.FirstOrDefault(f => f.Primary) ?? selectedVer.Files.FirstOrDefault();
                ModDexFile? depFile = null;
                if (primaryFile is not null && !string.IsNullOrWhiteSpace(primaryFile.Url))
                {
                    string? sha1 = null;
                    primaryFile.Hashes?.TryGetValue("sha1", out sha1);
                    depFile = MapModrinthVersionToFile(selectedVer, primaryFile, sha1, slug, OnlineContentType.Mod, installedFiles);
                }

                bool alreadyInstalled = IsDependencyInstalledLocally(slug, title, depFile?.FileName, installedFiles, installedModIds);

                results.Add(new ResolvedModDependency
                {
                    ProjectId = projectId ?? string.Empty,
                    ProjectName = title,
                    Slug = slug,
                    File = depFile,
                    IsAlreadyInstalled = alreadyInstalled,
                    ErrorMessage = depFile is null ? "该依赖未提供直链文件" : null
                });

                // 4. Queue transitive required dependencies (if not already installed locally and within depth cap)
                if (!alreadyInstalled && depth < maxDepth && selectedVer.Dependencies is { Count: > 0 })
                {
                    foreach (var sub in selectedVer.Dependencies)
                    {
                        if (string.Equals(sub.DependencyType, "required", StringComparison.OrdinalIgnoreCase))
                        {
                            queue.Enqueue((new ModDexDependency
                            {
                                ProjectId = sub.ProjectId,
                                VersionId = sub.VersionId,
                                FileName = sub.FileName,
                                DependencyType = "required"
                            }, depth + 1));
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                results.Add(new ResolvedModDependency
                {
                    ProjectId = projectId ?? string.Empty,
                    ProjectName = projectId ?? "未知依赖",
                    ErrorMessage = $"解析失败：{ex.Message}"
                });
            }
        }

        return results;
    }

    private async Task<ModrinthVersionDto?> FindBestModrinthVersionAsync(
        string projectId,
        string? loader,
        string? mcVersion,
        CancellationToken cancellationToken)
    {
        string url = BuildModrinthVersionsUrl(projectId, loader, mcVersion);
        using var resp = await _apiHttp.GetAsync(url, cancellationToken);
        List<ModrinthVersionDto> versions = [];
        if (resp.IsSuccessStatusCode)
        {
            string json = await resp.Content.ReadAsStringAsync(cancellationToken);
            versions = JsonSerializer.Deserialize<List<ModrinthVersionDto>>(json, JsonOptions) ?? [];
        }

        // If quilt had no exact match, try fabric loader since Quilt supports Fabric mods
        if (versions.Count == 0 && string.Equals(loader, "quilt", StringComparison.OrdinalIgnoreCase))
        {
            string fabricUrl = BuildModrinthVersionsUrl(projectId, "fabric", mcVersion);
            using var fResp = await _apiHttp.GetAsync(fabricUrl, cancellationToken);
            if (fResp.IsSuccessStatusCode)
            {
                string json = await fResp.Content.ReadAsStringAsync(cancellationToken);
                versions = JsonSerializer.Deserialize<List<ModrinthVersionDto>>(json, JsonOptions) ?? [];
            }
        }

        if (versions.Count == 0)
        {
            return null;
        }

        static int Rank(string type) => type.ToLowerInvariant() switch
        {
            "release" => 0,
            "beta" => 1,
            "alpha" => 2,
            _ => 3
        };

        return versions
            .OrderBy(v => Rank(v.VersionType))
            .ThenByDescending(v => v.DatePublished ?? DateTimeOffset.MinValue)
            .FirstOrDefault();
    }

    private static bool IsDependencyInstalledLocally(
        string? slug,
        string? title,
        string? fileName,
        HashSet<string> installedFiles,
        HashSet<string> installedModIds)
    {
        if (!string.IsNullOrWhiteSpace(fileName) && installedFiles.Contains(Path.GetFileName(fileName)))
        {
            return true;
        }

        string normSlug = ContentManagerService.NormalizeToken(slug);
        if (normSlug.Length >= 3 && installedModIds.Contains(normSlug))
        {
            return true;
        }

        string normTitle = ContentManagerService.NormalizeToken(title);
        if (normTitle.Length >= 3 && installedModIds.Contains(normTitle))
        {
            return true;
        }

        // Prefix filename check (e.g. "fabric-api" matches "fabric-api-0.115.0+1.21.4.jar")
        if (!string.IsNullOrWhiteSpace(slug) && slug.Length >= 4)
        {
            string slugPrefix = slug.Trim();
            foreach (string existing in installedFiles)
            {
                if (existing.StartsWith(slugPrefix + "-", StringComparison.OrdinalIgnoreCase) ||
                    existing.StartsWith(slugPrefix + "_", StringComparison.OrdinalIgnoreCase) ||
                    existing.StartsWith(slugPrefix + ".", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private async Task<ModDexPagedResponse<ModDexFile>> GetModrinthDirectFilesAsync(
        ModDexProject project,
        string? loader,
        string? minecraftVersion,
        HashSet<string> installedFiles,
        CancellationToken cancellationToken)
    {
        string projectId = project.Modrinth?.Id ?? project.Slug;
        string? effectiveLoader = project.ContentType == OnlineContentType.ResourcePack ? null : loader;
        string url = BuildModrinthVersionsUrl(projectId, effectiveLoader, minecraftVersion);

        using var response = await _apiHttp.GetAsync(url, cancellationToken);
        await EnsureSuccessWithFriendlyMessageAsync(response, cancellationToken);

        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        var versions = JsonSerializer.Deserialize<List<ModrinthVersionDto>>(json, JsonOptions) ?? [];

        var result = new ModDexPagedResponse<ModDexFile>
        {
            Meta = new ModDexMeta
            {
                CurrentPage = 1,
                LastPage = 1,
                Total = versions.Count,
                Platform = "modrinth"
            }
        };

        foreach (var ver in versions.Take(35))
        {
            var primaryFile = ver.Files.FirstOrDefault(f => f.Primary) ?? ver.Files.FirstOrDefault();
            if (primaryFile is null || string.IsNullOrWhiteSpace(primaryFile.Url))
            {
                continue;
            }

            string? sha1 = null;
            primaryFile.Hashes?.TryGetValue("sha1", out sha1);

            result.Data.Add(MapModrinthVersionToFile(ver, primaryFile, sha1, project.Slug, project.ContentType, installedFiles));
        }

        return result;
    }

    private static ModDexFile MapModrinthVersionToFile(
        ModrinthVersionDto ver,
        ModrinthVersionFileDto primaryFile,
        string? sha1,
        string projectSlug,
        OnlineContentType contentType,
        HashSet<string> installedFiles)
    {
        string webSegment = contentType switch
        {
            OnlineContentType.ShaderPack => "shader",
            OnlineContentType.ResourcePack => "resourcepack",
            _ => "mod"
        };

        string fileName = primaryFile.Filename;
        var deps = ver.Dependencies?
            .Where(d => !string.IsNullOrWhiteSpace(d.ProjectId) || !string.IsNullOrWhiteSpace(d.VersionId))
            .Select(d => new ModDexDependency
            {
                ProjectId = d.ProjectId,
                VersionId = d.VersionId,
                FileName = d.FileName,
                DependencyType = string.IsNullOrWhiteSpace(d.DependencyType) ? "required" : d.DependencyType
            })
            .ToList() ?? [];

        return new ModDexFile
        {
            Platform = "modrinth",
            ModrinthVersionId = ver.Id,
            Sha1 = sha1,
            DisplayName = string.IsNullOrWhiteSpace(ver.Name) ? ver.VersionNumber : ver.Name,
            VersionNumber = ver.VersionNumber,
            ReleaseType = ver.VersionType,
            MinecraftVersions = ver.GameVersions,
            Loaders = ver.Loaders,
            FileName = fileName,
            FileSize = primaryFile.Size,
            ReleasedAt = ver.DatePublished,
            DirectCdnUrl = primaryFile.Url,
            PlatformUrl = $"https://modrinth.com/{webSegment}/{projectSlug}/version/{ver.Id}",
            IsInstalledLocally = !string.IsNullOrWhiteSpace(fileName) &&
                                 installedFiles.Contains(Path.GetFileName(fileName)),
            Dependencies = deps
        };
    }

    /// <summary>
    /// Batch-checks installed local Mod files against Modrinth's official /v2/version_files/update endpoint
    /// using SHA-1 hashes. Only returns updates that strictly support the active Minecraft version &amp; loader
    /// and differ from the installed file hash.
    /// </summary>
    public async Task<Dictionary<ContentItem, ModUpdateInfo>> CheckModUpdatesAsync(
        IReadOnlyList<ContentItem> modItems,
        string? gameVersion,
        string? loader,
        CancellationToken cancellationToken = default)
    {
        var updates = new Dictionary<ContentItem, ModUpdateInfo>();
        if (modItems.Count == 0 ||
            string.IsNullOrWhiteSpace(gameVersion) ||
            string.IsNullOrWhiteSpace(loader) ||
            string.Equals(loader, "all", StringComparison.OrdinalIgnoreCase))
        {
            return updates;
        }

        // Compute SHA-1 for each installed jar file
        var hashToItems = new Dictionary<string, List<ContentItem>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in modItems)
        {
            if (item.IsDirectory || string.IsNullOrWhiteSpace(item.FullPath) || !File.Exists(item.FullPath))
            {
                continue;
            }

            try
            {
                string sha1 = await ComputeFileSha1Async(item.FullPath, cancellationToken);
                if (!hashToItems.TryGetValue(sha1, out var list))
                {
                    list = [];
                    hashToItems[sha1] = list;
                }
                list.Add(item);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Skip unreadable or locked jar
            }
        }

        if (hashToItems.Count == 0)
        {
            return updates;
        }

        string normalizedLoader = loader.Trim().ToLowerInvariant();
        string[] loadersPayload = normalizedLoader == "quilt"
            ? ["quilt", "fabric"]
            : [normalizedLoader];

        var payload = new
        {
            hashes = hashToItems.Keys.ToArray(),
            algorithm = "sha1",
            loaders = loadersPayload,
            game_versions = new[] { gameVersion.Trim() }
        };

        string requestJson = JsonSerializer.Serialize(payload);
        using var content = new StringContent(requestJson, Encoding.UTF8, "application/json");
        using var response = await _apiHttp.PostAsync($"{ModrinthBaseApiUrl}/version_files/update", content, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return updates;
        }

        string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
        var map = JsonSerializer.Deserialize<Dictionary<string, ModrinthVersionDto>>(responseJson, JsonOptions);
        if (map is null || map.Count == 0)
        {
            return updates;
        }

        foreach (var (oldHash, latestVer) in map)
        {
            if (!hashToItems.TryGetValue(oldHash, out var matchedItems) || latestVer is null)
            {
                continue;
            }

            var primaryFile = latestVer.Files.FirstOrDefault(f => f.Primary) ?? latestVer.Files.FirstOrDefault();
            if (primaryFile is null || string.IsNullOrWhiteSpace(primaryFile.Url))
            {
                continue;
            }

            string? newSha1 = null;
            primaryFile.Hashes?.TryGetValue("sha1", out newSha1);

            // Already up-to-date if latest file SHA-1 equals local file SHA-1
            if (!string.IsNullOrWhiteSpace(newSha1) &&
                string.Equals(newSha1.Trim(), oldHash.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var info = new ModUpdateInfo
            {
                ProjectId = latestVer.ProjectId ?? latestVer.Id,
                LatestVersionId = latestVer.Id,
                LatestVersionNumber = latestVer.VersionNumber,
                DisplayName = string.IsNullOrWhiteSpace(latestVer.Name) ? latestVer.VersionNumber : latestVer.Name,
                FileName = primaryFile.Filename,
                DownloadUrl = primaryFile.Url,
                Sha1 = newSha1,
                FileSize = primaryFile.Size,
                ReleaseType = latestVer.VersionType
            };

            foreach (var item in matchedItems)
            {
                updates[item] = info;
            }
        }

        return updates;
    }

    /// <summary>
    /// Downloads the updated Mod file with SHA-1 verification, preserves enabled/disabled state,
    /// and removes the superseded old Mod file safely.
    /// </summary>
    public async Task<string> InstallModUpdateAsync(
        ContentItem oldItem,
        ModUpdateInfo update,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(oldItem.FullPath))
        {
            throw new InvalidOperationException("原 Mod 路径无效。");
        }

        string targetDir = Path.GetDirectoryName(oldItem.FullPath)
            ?? throw new InvalidOperationException("无法解析 Mod 所在目录。");

        string newFileName = Path.GetFileName(update.FileName.Trim());
        if (!oldItem.IsEnabled && !newFileName.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
        {
            newFileName += ".disabled";
        }

        var downloadFile = new ModDexFile
        {
            FileName = newFileName,
            Sha1 = update.Sha1,
            FileSize = update.FileSize,
            DirectCdnUrl = update.DownloadUrl
        };

        string savedPath = await DownloadModFileAsync(downloadFile, targetDir, progress, cancellationToken);

        // Remove superseded old jar if filename changed
        if (!string.Equals(Path.GetFullPath(oldItem.FullPath), Path.GetFullPath(savedPath), StringComparison.OrdinalIgnoreCase) &&
            File.Exists(oldItem.FullPath))
        {
            try
            {
                File.Delete(oldItem.FullPath);
            }
            catch
            {
                // Ignore if old file couldn't be removed immediately
            }
        }

        return savedPath;
    }

    internal static async Task<string> ComputeFileSha1Async(string filePath, CancellationToken cancellationToken)
    {
        await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        byte[] hash = await SHA1.HashDataAsync(fs, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public async Task<string> DownloadModFileAsync(
        ModDexFile file,
        string targetDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(file.DirectCdnUrl))
        {
            throw new InvalidOperationException("该文件暂不支持直链下载，请点击“网页下载”在浏览器中获取。");
        }

        if (string.IsNullOrWhiteSpace(targetDirectory))
        {
            throw new InvalidOperationException("目标目录无效，请先选择 .minecraft 目录。");
        }

        string safeFileName = Path.GetFileName(file.FileName.Trim());
        if (string.IsNullOrWhiteSpace(safeFileName) || safeFileName.Contains(".."))
        {
            throw new InvalidOperationException($"文件名不合法：{file.FileName}");
        }

        Directory.CreateDirectory(targetDirectory);
        string finalPath = Path.GetFullPath(Path.Combine(targetDirectory, safeFileName));
        string tempPath = finalPath + ".part";

        try
        {
            using var response = await _downloadHttp.GetAsync(file.DirectCdnUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            await EnsureSuccessWithFriendlyMessageAsync(response, cancellationToken);

            long totalBytes = response.Content.Headers.ContentLength ?? file.FileSize;
            using var netStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);

            await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long received = 0;
                int bytesRead;

                while ((bytesRead = await netStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                    sha1.AppendData(buffer, 0, bytesRead);
                    received += bytesRead;

                    if (totalBytes > 0)
                    {
                        progress?.Report(Math.Clamp((double)received / totalBytes, 0.0, 1.0));
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(file.Sha1))
            {
                string actualSha1 = Convert.ToHexString(sha1.GetHashAndReset()).ToLowerInvariant();
                if (!string.Equals(actualSha1, file.Sha1.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException($"文件 SHA-1 校验失败（期望 {file.Sha1}，实际 {actualSha1}），已中止安装。");
                }
            }

            File.Move(tempPath, finalPath, overwrite: true);
            progress?.Report(1.0);
            file.IsInstalledLocally = true;
            return finalPath;
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
            }

            throw;
        }
    }

    private static HashSet<string> CollectInstalledFileNames(string? targetDirectory)
    {
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(targetDirectory) || !Directory.Exists(targetDirectory))
        {
            return installed;
        }

        try
        {
            foreach (string f in Directory.EnumerateFiles(targetDirectory))
            {
                string name = Path.GetFileName(f);
                installed.Add(name);
                if (name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
                {
                    installed.Add(name[..^".disabled".Length]);
                }
            }
        }
        catch
        {
        }

        return installed;
    }

    private static async Task EnsureSuccessWithFriendlyMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string body = string.Empty;
        try { body = await response.Content.ReadAsStringAsync(ct); } catch { }

        string msg = response.StatusCode switch
        {
            HttpStatusCode.TooManyRequests => "请求过于频繁（429），请稍等几秒再试。",
            HttpStatusCode.UnprocessableEntity => $"筛选条件无效（422），请检查版本号或加载器格式。{ExtractErrorDetail(body)}",
            HttpStatusCode.ServiceUnavailable => "在线搜索服务暂时不可用（503），请稍后重试。",
            HttpStatusCode.NotFound => "未找到对应项目或文件（404）。",
            _ => $"网络请求失败（HTTP {(int)response.StatusCode}）。"
        };

        throw new HttpRequestException(msg);
    }

    private static string ExtractErrorDetail(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return string.Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("message", out var msgProp) && msgProp.ValueKind == JsonValueKind.String)
            {
                return $"（{msgProp.GetString()}）";
            }
        }
        catch
        {
        }

        return string.Empty;
    }

    public void Dispose()
    {
        if (_ownsClients)
        {
            _apiHttp.Dispose();
            _downloadHttp.Dispose();
        }
    }
}
