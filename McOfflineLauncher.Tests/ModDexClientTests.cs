using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using McOfflineLauncher.Models;
using McOfflineLauncher.Services;
using Xunit;

namespace McOfflineLauncher.Tests;

public sealed class ModDexClientTests : IDisposable
{
    private readonly string _tempDir;

    public ModDexClientTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"mc_moddex_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void UrlBuilders_FormatSearchFilesAndModrinthCdnCorrectly()
    {
        string searchUrl = ModDexClient.BuildSearchUrl("sodium", "fabric", "1.21.1", "downloads_count", page: 2, perPage: 15);
        Assert.StartsWith("https://moddex.gg/api/v2/projects?", searchUrl);
        Assert.Contains("type=mod", searchUrl);
        Assert.Contains("q=sodium", searchUrl);
        Assert.Contains("loaders=fabric", searchUrl);
        Assert.Contains("minecraft_versions=1.21.1", searchUrl);
        Assert.Contains("sort=downloads_count", searchUrl);
        Assert.Contains("page=2", searchUrl);

        string filesUrl = ModDexClient.BuildFilesUrl(22259, "modrinth", "fabric", "1.21.1");
        Assert.Contains("/projects/22259/files?", filesUrl);
        Assert.Contains("platform=modrinth", filesUrl);
        Assert.Contains("loader=fabric", filesUrl);
        Assert.Contains("minecraft_version=1.21.1", filesUrl);

        string? cdn = ModDexClient.BuildModrinthCdnUrl("AANobbMI", "WpLMZKBh", "sodium-fabric-0.9.4+mc26.3.jar");
        Assert.Equal("https://cdn.modrinth.com/data/AANobbMI/versions/WpLMZKBh/sodium-fabric-0.9.4%2Bmc26.3.jar", cdn);
    }

    [Fact]
    public async Task SearchModsAsync_ShortQueryUnder3Chars_ThrowsArgumentException()
    {
        using var client = new ModDexClient(new HttpClient(new StubHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK))));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SearchModsAsync("ab"));
    }

    [Fact]
    public async Task SearchAndDownload_ParsesResponseVerifiesSha1AndInstallsJar()
    {
        byte[] jarPayload = Encoding.UTF8.GetBytes("fake-sodium-jar-content");
        string expectedSha1 = Convert.ToHexString(SHA1.HashData(jarPayload)).ToLowerInvariant();

        string searchJson = """
        {
          "data": [
            {
              "id": 22259,
              "name": "Sodium",
              "slug": "sodium",
              "type": "mod",
              "summary": "Fast rendering mod",
              "downloads_count": 430359548,
              "rating": { "average": 4.85, "count": 13 },
              "links": { "web": "https://moddex.gg/mod/sodium" },
              "modrinth": { "id": "AANobbMI", "slug": "sodium", "url": "https://modrinth.com/mod/sodium" },
              "loaders": [{ "slug": "fabric", "name": "Fabric" }]
            }
          ],
          "meta": { "current_page": 1, "last_page": 1, "per_page": 15, "total": 1 }
        }
        """;

        string filesJson = $$"""
        {
          "data": [
            {
              "id": 1001,
              "platform": "modrinth",
              "modrinth_version_id": "WpLMZKBh",
              "sha1": "{{expectedSha1}}",
              "display_name": "Sodium 0.9.4",
              "version_number": "0.9.4",
              "release_type": "release",
              "minecraft_versions": ["1.21.1"],
              "loaders": ["fabric"],
              "file_name": "sodium-fabric-0.9.4+mc1.21.1.jar",
              "file_size": {{jarPayload.Length}},
              "platform_url": "https://modrinth.com/mod/sodium/version/WpLMZKBh"
            }
          ],
          "meta": { "current_page": 1, "last_page": 1, "total": 1 }
        }
        """;

        var handler = new StubHandler((req, _) =>
        {
            string url = req.RequestUri!.ToString();
            if (url.Contains("/api/v2/projects?"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(searchJson, Encoding.UTF8, "application/json") };
            }
            if (url.Contains("/api/v2/projects/22259/files"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(filesJson, Encoding.UTF8, "application/json") };
            }
            if (url.StartsWith("https://cdn.modrinth.com/data/AANobbMI/versions/WpLMZKBh/"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(jarPayload) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        using var client = new ModDexClient(http, http);

        var projects = await client.SearchModsAsync("sodium", "fabric", "1.21.1");
        var sodium = Assert.Single(projects.Data);
        Assert.Equal("Sodium", sodium.Name);
        Assert.True(sodium.HasModrinth);

        var files = await client.GetProjectFilesAsync(sodium, "fabric", "1.21.1", _tempDir);
        var file = Assert.Single(files.Data);
        Assert.True(file.CanDirectDownload);
        Assert.False(file.IsInstalledLocally);

        string installedPath = await client.DownloadModFileAsync(file, _tempDir);
        Assert.True(File.Exists(installedPath));
        Assert.Equal(jarPayload, File.ReadAllBytes(installedPath));
        Assert.True(file.IsInstalledLocally);
    }

    [Fact]
    public async Task DownloadModFileAsync_Sha1Mismatch_ThrowsAndRemovesPartFile()
    {
        byte[] payload = Encoding.UTF8.GetBytes("corrupted-bytes");
        var handler = new StubHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) });

        using var http = new HttpClient(handler);
        using var client = new ModDexClient(http, http);

        var file = new ModDexFile
        {
            FileName = "bad.jar",
            Sha1 = "0000000000000000000000000000000000000000",
            DirectCdnUrl = "https://cdn.modrinth.com/data/test/versions/v1/bad.jar"
        };

        await Assert.ThrowsAsync<IOException>(() => client.DownloadModFileAsync(file, _tempDir));
        Assert.False(File.Exists(Path.Combine(_tempDir, "bad.jar")));
        Assert.False(File.Exists(Path.Combine(_tempDir, "bad.jar.part")));
    }

    [Fact]
    public async Task SearchAndDownload_ModrinthResourcePackAndShaderUrls_WorkCleanly()
    {
        // Verify URL builders for resourcepack and shader
        string rpUrl = ModDexClient.BuildModrinthSearchUrl(OnlineContentType.ResourcePack, "fresh", null, "1.21.1");
        Assert.StartsWith("https://api.modrinth.com/v2/search?", rpUrl);
        Assert.Contains("project_type%3Aresourcepack", rpUrl);
        Assert.Contains("versions%3A1.21.1", rpUrl);

        string shUrl = ModDexClient.BuildModrinthSearchUrl(OnlineContentType.ShaderPack, "comp", "iris", "1.21.1");
        Assert.Contains("project_type%3Ashader", shUrl);
        Assert.Contains("categories%3Airis", shUrl);

        Assert.Equal("mods", ModDexClient.GetTargetSubfolderName(OnlineContentType.Mod));
        Assert.Equal("resourcepacks", ModDexClient.GetTargetSubfolderName(OnlineContentType.ResourcePack));
        Assert.Equal("shaderpacks", ModDexClient.GetTargetSubfolderName(OnlineContentType.ShaderPack));

        // Mock Modrinth resourcepack search + version list + direct zip download with SHA-1 check
        byte[] zipPayload = Encoding.UTF8.GetBytes("fake-resourcepack-zip");
        string expectedSha1 = Convert.ToHexString(SHA1.HashData(zipPayload)).ToLowerInvariant();

        string mrSearchJson = """
        {
          "hits": [
            {
              "project_id": "50dA9Sha",
              "slug": "fresh-animations",
              "title": "Fresh Animations",
              "description": "Animated entities",
              "downloads": 53798416,
              "versions": ["1.21.1"]
            }
          ],
          "offset": 0,
          "limit": 15,
          "total_hits": 1
        }
        """;

        string mrVersionsJson = $$"""
        [
          {
            "id": "xfE3qfr5",
            "name": "Fresh Animations 1.11.2",
            "version_number": "1.11.2",
            "version_type": "release",
            "game_versions": ["1.21.1"],
            "loaders": ["minecraft"],
            "files": [
              {
                "url": "https://cdn.modrinth.com/data/50dA9Sha/versions/xfE3qfr5/FreshAnimations.zip",
                "filename": "FreshAnimations.zip",
                "primary": true,
                "size": {{zipPayload.Length}},
                "hashes": { "sha1": "{{expectedSha1}}" }
              }
            ]
          }
        ]
        """;

        var handler = new StubHandler((req, _) =>
        {
            string u = req.RequestUri!.ToString();
            if (u.StartsWith("https://api.modrinth.com/v2/search"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(mrSearchJson, Encoding.UTF8, "application/json") };
            if (u.StartsWith("https://api.modrinth.com/v2/project/50dA9Sha/version"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(mrVersionsJson, Encoding.UTF8, "application/json") };
            if (u == "https://cdn.modrinth.com/data/50dA9Sha/versions/xfE3qfr5/FreshAnimations.zip")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zipPayload) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        using var client = new ModDexClient(http, http);

        var res = await client.SearchAsync(OnlineContentType.ResourcePack, "fresh", null, "1.21.1");
        var pack = Assert.Single(res.Data);
        Assert.Equal("modrinth", pack.ApiProvider);
        Assert.Equal("Fresh Animations", pack.Name);

        var files = await client.GetProjectFilesAsync(pack, null, "1.21.1", _tempDir);
        var zipFile = Assert.Single(files.Data);
        Assert.True(zipFile.CanDirectDownload);

        string installed = await client.DownloadModFileAsync(zipFile, _tempDir);
        Assert.True(File.Exists(installed));
        Assert.Equal(zipPayload, File.ReadAllBytes(installed));
    }

    [Fact]
    public void ApplySmartRecommendations_PrioritizesMatchingReleaseAndMarksOnlyTopOne()
    {
        var files = new List<ModDexFile>
        {
            new()
            {
                FileName = "mod-1.20.1-fabric.jar",
                ReleaseType = "release",
                MinecraftVersions = ["1.20.1"],
                Loaders = ["fabric"],
                ReleasedAt = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
            },
            new()
            {
                FileName = "mod-1.21.4-fabric-beta.jar",
                ReleaseType = "beta",
                MinecraftVersions = ["1.21.4"],
                Loaders = ["fabric"],
                ReleasedAt = new DateTimeOffset(2025, 10, 1, 0, 0, 0, TimeSpan.Zero)
            },
            new()
            {
                FileName = "mod-1.21.4-fabric-release.jar",
                ReleaseType = "release",
                MinecraftVersions = ["1.21.4"],
                Loaders = ["fabric"],
                ReleasedAt = new DateTimeOffset(2025, 9, 1, 0, 0, 0, TimeSpan.Zero)
            },
            new()
            {
                FileName = "mod-1.21.4-neoforge-release.jar",
                ReleaseType = "release",
                MinecraftVersions = ["1.21.4"],
                Loaders = ["neoforge"],
                ReleasedAt = new DateTimeOffset(2025, 11, 1, 0, 0, 0, TimeSpan.Zero)
            }
        };

        ModDexClient.ApplySmartRecommendations(files, "1.21.4", "fabric", OnlineContentType.Mod);

        Assert.Equal("mod-1.21.4-fabric-release.jar", files[0].FileName);
        Assert.True(files[0].IsRecommended);
        Assert.Equal("mod-1.21.4-fabric-beta.jar", files[1].FileName);
        Assert.False(files[1].IsRecommended);
        Assert.Single(files, f => f.IsRecommended);
    }

    [Fact]
    public async Task ResolveRequiredDependenciesAsync_DetectsLocalInstalledAndMissingDeps()
    {
        // Create a local fake Fabric API jar with fabric.mod.json ("id": "fabric-api")
        string existingJarPath = Path.Combine(_tempDir, "fabric-api-0.115.0+1.21.4.jar");
        using (var zip = ZipFile.Open(existingJarPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("fabric.mod.json");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("""{ "schemaVersion": 1, "id": "fabric-api", "name": "Fabric API" }""");
        }

        string fabricApiProjectJson = """{ "id": "P7dR8mSH", "slug": "fabric-api", "title": "Fabric API" }""";
        string sodiumProjectJson = """{ "id": "AANobbMI", "slug": "sodium", "title": "Sodium" }""";
        string sodiumVersionsJson = """
        [
          {
            "id": "sodVer1",
            "project_id": "AANobbMI",
            "name": "Sodium 0.6.13",
            "version_number": "0.6.13",
            "version_type": "release",
            "game_versions": ["1.21.4"],
            "loaders": ["fabric"],
            "files": [
              {
                "url": "https://cdn.modrinth.com/data/AANobbMI/versions/sodVer1/sodium-fabric-0.6.13.jar",
                "filename": "sodium-fabric-0.6.13.jar",
                "primary": true,
                "size": 102400,
                "hashes": { "sha1": "abc123" }
              }
            ],
            "dependencies": []
          }
        ]
        """;
        string fabricApiVersionsJson = """
        [
          {
            "id": "fapiVer1",
            "project_id": "P7dR8mSH",
            "name": "Fabric API 0.116.0",
            "version_number": "0.116.0",
            "version_type": "release",
            "game_versions": ["1.21.4"],
            "loaders": ["fabric"],
            "files": [
              {
                "url": "https://cdn.modrinth.com/data/P7dR8mSH/versions/fapiVer1/fabric-api-0.116.0+1.21.4.jar",
                "filename": "fabric-api-0.116.0+1.21.4.jar",
                "primary": true,
                "size": 204800,
                "hashes": { "sha1": "def456" }
              }
            ],
            "dependencies": []
          }
        ]
        """;

        var handler = new StubHandler((req, _) =>
        {
            string u = req.RequestUri!.ToString();
            if (u == "https://api.modrinth.com/v2/project/P7dR8mSH")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(fabricApiProjectJson, Encoding.UTF8, "application/json") };
            if (u == "https://api.modrinth.com/v2/project/AANobbMI")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sodiumProjectJson, Encoding.UTF8, "application/json") };
            if (u.StartsWith("https://api.modrinth.com/v2/project/P7dR8mSH/version"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(fabricApiVersionsJson, Encoding.UTF8, "application/json") };
            if (u.StartsWith("https://api.modrinth.com/v2/project/AANobbMI/version"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sodiumVersionsJson, Encoding.UTF8, "application/json") };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        using var client = new ModDexClient(http, http);

        var irisFile = new ModDexFile
        {
            FileName = "iris-fabric-1.8.8.jar",
            MinecraftVersions = ["1.21.4"],
            Loaders = ["fabric"],
            Dependencies =
            [
                new ModDexDependency { ProjectId = "P7dR8mSH", DependencyType = "required" },
                new ModDexDependency { ProjectId = "AANobbMI", DependencyType = "required" },
                new ModDexDependency { ProjectId = "optionalId", DependencyType = "optional" }
            ]
        };

        var resolved = await client.ResolveRequiredDependenciesAsync(irisFile, "fabric", "1.21.4", _tempDir);

        Assert.Equal(2, resolved.Count);
        var fapi = Assert.Single(resolved, d => d.ProjectId == "P7dR8mSH");
        Assert.True(fapi.IsAlreadyInstalled);
        Assert.False(fapi.CanDownload);

        var sodium = Assert.Single(resolved, d => d.ProjectId == "AANobbMI");
        Assert.False(sodium.IsAlreadyInstalled);
        Assert.True(sodium.CanDownload);
        Assert.Equal("sodium-fabric-0.6.13.jar", sodium.File!.FileName);
    }

    [Fact]
    public void MergeAggregatedResults_DeduplicatesAndAppendsUniqueCurseForgeProjects()
    {
        var primary = new List<ModDexProject>
        {
            new()
            {
                Name = "Sodium",
                Slug = "sodium",
                ApiProvider = "modrinth",
                Modrinth = new ModDexPlatformRef { RawId = "AANobbMI", Slug = "sodium" }
            }
        };

        var secondary = new List<ModDexProject>
        {
            new()
            {
                Name = "Sodium",
                Slug = "sodium",
                ApiProvider = "moddex",
                Modrinth = new ModDexPlatformRef { RawId = "AANobbMI", Slug = "sodium" },
                CurseForge = new ModDexPlatformRef { RawId = 394468, Url = "https://www.curseforge.com/minecraft/mc-mods/sodium" },
                Rating = new ModDexRating { Average = 4.9, Count = 20 }
            },
            new()
            {
                Name = "Twilight Forest",
                Slug = "twilight-forest",
                ApiProvider = "moddex",
                CurseForge = new ModDexPlatformRef { RawId = 227639, Url = "https://www.curseforge.com/minecraft/mc-mods/the-twilight-forest" }
            }
        };

        var added = ModDexClient.MergeAggregatedResults(primary, secondary);

        Assert.Single(added);
        Assert.Equal("Twilight Forest", added[0].Name);
        Assert.Equal("CurseForge", added[0].SourceBadge);
        Assert.True(primary[0].HasCurseForge);
        Assert.Equal("Modrinth · CF", primary[0].SourceBadge);
        Assert.NotNull(primary[0].Rating);
    }

    [Fact]
    public void ChineseModDictionary_TranslatesChineseQueriesAndProvidesChineseSubtitles()
    {
        var dict = new ChineseModDictionary();

        var exact = dict.TranslateQueryToEnglish("机械动力");
        Assert.True(exact.WasTranslated);
        Assert.Equal("create", exact.EffectiveQuery);

        var alias = dict.TranslateQueryToEnglish("小地图");
        Assert.True(alias.WasTranslated);
        Assert.Contains("minimap", alias.EffectiveQuery, StringComparison.OrdinalIgnoreCase);

        var theme = dict.TranslateQueryToEnglish("恐怖 生物");
        Assert.True(theme.WasTranslated);
        Assert.Contains("horror", theme.EffectiveQuery);
        Assert.Contains("mobs", theme.EffectiveQuery);

        var passthrough = dict.TranslateQueryToEnglish("sodium");
        Assert.False(passthrough.WasTranslated);
        Assert.Equal("sodium", passthrough.EffectiveQuery);

        Assert.Equal("钠", dict.LookupChineseName("sodium", "Sodium"));
        Assert.Equal("鲜活动画", dict.LookupChineseName("fresh-animations", "Fresh Animations"));
    }

    [Fact]
    public async Task CheckModUpdatesAndInstall_DetectsNewerVersionSkipsUpToDateAndPreservesDisabledState()
    {
        byte[] oldModBytes = Encoding.UTF8.GetBytes("old-sodium-0.6.10");
        string oldSha1 = Convert.ToHexString(SHA1.HashData(oldModBytes)).ToLowerInvariant();
        string oldJarPath = Path.Combine(_tempDir, "sodium-0.6.10.jar.disabled");
        File.WriteAllBytes(oldJarPath, oldModBytes);

        byte[] upToDateBytes = Encoding.UTF8.GetBytes("lithium-latest");
        string upToDateSha1 = Convert.ToHexString(SHA1.HashData(upToDateBytes)).ToLowerInvariant();
        string upToDatePath = Path.Combine(_tempDir, "lithium-0.14.0.jar");
        File.WriteAllBytes(upToDatePath, upToDateBytes);

        byte[] newModBytes = Encoding.UTF8.GetBytes("new-sodium-0.6.13");
        string newSha1 = Convert.ToHexString(SHA1.HashData(newModBytes)).ToLowerInvariant();

        string updateRespJson = $$"""
        {
          "{{oldSha1}}": {
            "id": "verNew123",
            "project_id": "AANobbMI",
            "name": "Sodium 0.6.13",
            "version_number": "0.6.13",
            "version_type": "release",
            "game_versions": ["1.21.4"],
            "loaders": ["fabric"],
            "files": [
              {
                "url": "https://cdn.modrinth.com/data/AANobbMI/versions/verNew123/sodium-0.6.13.jar",
                "filename": "sodium-0.6.13.jar",
                "primary": true,
                "size": {{newModBytes.Length}},
                "hashes": { "sha1": "{{newSha1}}" }
              }
            ]
          },
          "{{upToDateSha1}}": {
            "id": "verSame",
            "project_id": "gvQqBUqZ",
            "name": "Lithium 0.14.0",
            "version_number": "0.14.0",
            "version_type": "release",
            "game_versions": ["1.21.4"],
            "loaders": ["fabric"],
            "files": [
              {
                "url": "https://cdn.modrinth.com/data/gvQqBUqZ/versions/verSame/lithium-0.14.0.jar",
                "filename": "lithium-0.14.0.jar",
                "primary": true,
                "size": {{upToDateBytes.Length}},
                "hashes": { "sha1": "{{upToDateSha1}}" }
              }
            ]
          }
        }
        """;

        var handler = new StubHandler((req, _) =>
        {
            string u = req.RequestUri!.ToString();
            if (u == "https://api.modrinth.com/v2/version_files/update" && req.Method == HttpMethod.Post)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(updateRespJson, Encoding.UTF8, "application/json") };
            if (u == "https://cdn.modrinth.com/data/AANobbMI/versions/verNew123/sodium-0.6.13.jar")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(newModBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        using var client = new ModDexClient(http, http);

        var oldItem = new ContentItem { FullPath = oldJarPath, FileName = "sodium-0.6.10.jar.disabled", DisplayName = "Sodium", IsEnabled = false };
        var latestItem = new ContentItem { FullPath = upToDatePath, FileName = "lithium-0.14.0.jar", DisplayName = "Lithium", IsEnabled = true };

        var updates = await client.CheckModUpdatesAsync([oldItem, latestItem], "1.21.4", "fabric");

        // Only outdated Sodium should be returned; already up-to-date Lithium is skipped
        Assert.Single(updates);
        Assert.True(updates.TryGetValue(oldItem, out var updateInfo));
        Assert.Equal("AANobbMI:verNew123", updateInfo!.IgnoreKey);

        // Installing update downloads new jar preserving .disabled state and removes superseded old jar
        string savedPath = await client.InstallModUpdateAsync(oldItem, updateInfo);
        Assert.EndsWith("sodium-0.6.13.jar.disabled", savedPath);
        Assert.True(File.Exists(savedPath));
        Assert.Equal(newModBytes, File.ReadAllBytes(savedPath));
        Assert.False(File.Exists(oldJarPath));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request, cancellationToken));
    }
}
