using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using McOfflineLauncher.Models;
using McOfflineLauncher.Services;
using Xunit;

namespace McOfflineLauncher.Tests;

public sealed class V130FeaturesTests : IDisposable
{
    private readonly string _tempDir;

    public V130FeaturesTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"mc_v130_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    #region NBT & Worlds Manager Tests

    private static byte[] BuildGzipLevelDat(
        string levelName,
        int gameType,
        sbyte hardcore,
        string mcVersion,
        long lastPlayedMs,
        long seed)
    {
        using var raw = new MemoryStream();

        static void WriteShort(Stream s, short v)
        {
            Span<byte> b = stackalloc byte[2];
            BinaryPrimitives.WriteInt16BigEndian(b, v);
            s.Write(b);
        }

        static void WriteInt(Stream s, int v)
        {
            Span<byte> b = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(b, v);
            s.Write(b);
        }

        static void WriteLong(Stream s, long v)
        {
            Span<byte> b = stackalloc byte[8];
            BinaryPrimitives.WriteInt64BigEndian(b, v);
            s.Write(b);
        }

        static void WriteStr(Stream s, string str)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(str);
            WriteShort(s, (short)bytes.Length);
            s.Write(bytes);
        }

        static void WriteTagHeader(Stream s, byte type, string name)
        {
            s.WriteByte(type);
            WriteStr(s, name);
        }

        // Root Compound ""
        WriteTagHeader(raw, 10, string.Empty);
        // Data Compound
        WriteTagHeader(raw, 10, "Data");

        WriteTagHeader(raw, 8, "LevelName");
        WriteStr(raw, levelName);

        WriteTagHeader(raw, 3, "GameType");
        WriteInt(raw, gameType);

        WriteTagHeader(raw, 1, "hardcore");
        raw.WriteByte(unchecked((byte)hardcore));

        WriteTagHeader(raw, 4, "LastPlayed");
        WriteLong(raw, lastPlayedMs);

        // Nested Version compound
        WriteTagHeader(raw, 10, "Version");
        WriteTagHeader(raw, 8, "Name");
        WriteStr(raw, mcVersion);
        raw.WriteByte(0); // End Version

        // Nested WorldGenSettings compound
        WriteTagHeader(raw, 10, "WorldGenSettings");
        WriteTagHeader(raw, 4, "seed");
        WriteLong(raw, seed);
        raw.WriteByte(0); // End WorldGenSettings

        raw.WriteByte(0); // End Data
        raw.WriteByte(0); // End Root

        using var gzOut = new MemoryStream();
        using (var gz = new GZipStream(gzOut, CompressionLevel.Optimal, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(gz);
        }

        return gzOut.ToArray();
    }

    [Fact]
    public void WorldManager_ParsesGzipLevelDat_BackupsRestoresImportsAndDeletesSafely()
    {
        string gameDir = Path.Combine(_tempDir, "game");
        string worldDir = Path.Combine(gameDir, "saves", "MySurvival");
        Directory.CreateDirectory(worldDir);

        long lastPlayed = new DateTimeOffset(2026, 6, 15, 12, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        File.WriteAllBytes(
            Path.Combine(worldDir, "level.dat"),
            BuildGzipLevelDat("§a云落生存世界", gameType: 0, hardcore: 0, mcVersion: "1.21.4", lastPlayedMs: lastPlayed, seed: -123456789012345L));
        File.WriteAllText(Path.Combine(worldDir, "region_stub.mca"), "chunk-data-v1");

        var svc = new WorldManagerService();
        var worlds = svc.ScanWorlds(gameDir);

        Assert.Single(worlds);
        var w = worlds[0];
        Assert.Equal("云落生存世界", w.DisplayName);
        Assert.Equal("生存模式", w.GameModeText);
        Assert.Equal("1.21.4", w.GameVersion);
        Assert.Equal(-123456789012345L, w.Seed);
        Assert.True(w.SizeBytes > 0);
        Assert.Equal(0, w.BackupCount);

        // 1. Backup world
        string backupZip = svc.BackupWorld(w, gameDir);
        Assert.True(File.Exists(backupZip));
        Assert.Equal(1, svc.ScanWorlds(gameDir)[0].BackupCount);

        // 2. Import backup as a new copy (unique name, does not clobber original)
        string importedDir = svc.ImportWorldZip(backupZip, gameDir);
        Assert.True(Directory.Exists(importedDir));
        Assert.NotEqual(worldDir, importedDir);
        Assert.Equal(2, svc.ScanWorlds(gameDir).Count);

        // 3. Mutate original and restore backup with overwrite
        File.WriteAllText(Path.Combine(worldDir, "region_stub.mca"), "corrupted");
        svc.RestoreWorldBackup(backupZip, gameDir, targetFolderName: "MySurvival", overwriteExisting: true);
        Assert.Equal("chunk-data-v1", File.ReadAllText(Path.Combine(worldDir, "region_stub.mca")));

        // 4. Delete imported world
        var importedItem = svc.ScanWorlds(gameDir).First(x => string.Equals(x.FolderPath, importedDir, StringComparison.OrdinalIgnoreCase));
        svc.DeleteWorld(importedItem, gameDir);
        Assert.Single(svc.ScanWorlds(gameDir));
    }

    [Fact]
    public void WorldManager_RejectsZipWithPathTraversalOrMissingLevelDat()
    {
        string gameDir = Path.Combine(_tempDir, "game_sec");
        string badZip = Path.Combine(_tempDir, "evil.zip");
        using (var archive = ZipFile.Open(badZip, ZipArchiveMode.Create))
        {
            var e = archive.CreateEntry("../../evil.txt");
            using var w = new StreamWriter(e.Open());
            w.Write("bad");
        }

        var svc = new WorldManagerService();
        Assert.Throws<InvalidDataException>(() => svc.ImportWorldZip(badZip, gameDir));

        string noLevelZip = Path.Combine(_tempDir, "nolevel.zip");
        using (var archive = ZipFile.Open(noLevelZip, ZipArchiveMode.Create))
        {
            var e = archive.CreateEntry("World/readme.txt");
            using var w = new StreamWriter(e.Open());
            w.Write("not a world");
        }
        Assert.Throws<InvalidDataException>(() => svc.ImportWorldZip(noLevelZip, gameDir));
    }

    #endregion

    #region Screenshots Tests

    [Fact]
    public void ScreenshotManager_ScansNewestFirst_IgnoresNonImages_AndDeletesSafely()
    {
        string gameDir = Path.Combine(_tempDir, "shots_game");
        string shotsDir = Path.Combine(gameDir, "screenshots");
        Directory.CreateDirectory(shotsDir);

        string oldImg = Path.Combine(shotsDir, "2026-01-01.png");
        string newImg = Path.Combine(shotsDir, "2026-05-01.png");
        string txt = Path.Combine(shotsDir, "notes.txt");
        File.WriteAllBytes(oldImg, [1, 2, 3]);
        File.WriteAllBytes(newImg, [4, 5, 6, 7]);
        File.WriteAllText(txt, "ignore me");
        File.SetLastWriteTimeUtc(oldImg, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newImg, new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc));

        var svc = new ScreenshotManagerService();
        var items = svc.ScanScreenshots(gameDir, loadThumbnails: false);

        Assert.Equal(2, items.Count);
        Assert.Equal("2026-05-01.png", items[0].FileName);
        Assert.Equal("2026-01-01.png", items[1].FileName);

        svc.DeleteScreenshot(items[0], gameDir);
        Assert.Single(svc.ScanScreenshots(gameDir, loadThumbnails: false));

        // Refuse deleting files outside screenshots directory
        string outsideFile = Path.Combine(gameDir, "outside.png");
        File.WriteAllBytes(outsideFile, [1]);
        Assert.Throws<InvalidOperationException>(() =>
            svc.DeleteScreenshot(new ScreenshotItem { FullPath = outsideFile }, gameDir));
    }

    #endregion

    #region Update Checker Tests

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(fn(request));
    }

    [Fact]
    public async Task UpdateChecker_DetectsNewerRelease_IgnoresSameOrPrerelease()
    {
        Assert.True(UpdateCheckerService.IsNewerVersion("1.2.1", "v1.3.0"));
        Assert.False(UpdateCheckerService.IsNewerVersion("1.3.0", "v1.3.0"));
        Assert.False(UpdateCheckerService.IsNewerVersion("1.3.0", "v1.2.1"));

        using var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
            {
              "tag_name": "v1.4.0",
              "name": "v1.4.0 Release",
              "html_url": "https://github.com/SoraCraft623/McOfflineLauncher/releases/tag/v1.4.0",
              "draft": false,
              "prerelease": false
            }
            """, Encoding.UTF8, "application/json")
        }));

        using var checker = new UpdateCheckerService(http);
        var res = await checker.CheckForUpdateAsync(currentVersionOverride: "1.3.0");
        Assert.NotNull(res);
        Assert.True(res!.HasUpdate);
        Assert.Equal("1.4.0", res.LatestVersion);
        Assert.EndsWith("/tag/v1.4.0", res.ReleaseUrl);

        var sameRes = await checker.CheckForUpdateAsync(currentVersionOverride: "1.4.0");
        Assert.NotNull(sameRes);
        Assert.False(sameRes!.HasUpdate);
    }

    #endregion

    #region CLI StartupOptions, Shortcuts, Direct Connect & Per-Version Profile Tests

    [Fact]
    public void StartupOptions_And_ShortcutService_ParseAndFormatCleanly()
    {
        var opts = StartupOptions.Parse(["--launch", "1.21.4-fabric", "--server", "127.0.0.1:25565", "--demo"]);
        Assert.Equal("1.21.4-fabric", opts.LaunchVersion);
        Assert.Equal("127.0.0.1:25565", opts.DirectConnectServer);
        Assert.True(opts.DemoMode);

        var eqOpts = StartupOptions.Parse(["--launch=1.20.1", "--server=play.local"]);
        Assert.Equal("1.20.1", eqOpts.LaunchVersion);
        Assert.Equal("play.local", eqOpts.DirectConnectServer);
        Assert.False(eqOpts.DemoMode);

        Assert.Equal("--launch \"1.21.4\" --server \"127.0.0.1:25565\"",
            ShortcutService.BuildLaunchArguments("1.21.4", "127.0.0.1:25565"));
        Assert.Equal("Minecraft - 1.21_test.lnk",
            ShortcutService.SanitizeShortcutFileName("1.21:test"));

        string shortcutDir = Path.Combine(_tempDir, "desktop");
        string lnkPath = ShortcutService.CreateDesktopShortcut(
            "自然之需",
            executablePath: @"C:\Launcher\McOfflineLauncher.exe",
            directConnectServer: "127.0.0.1:25565",
            targetDirectoryOverride: shortcutDir);
        Assert.True(File.Exists(lnkPath));
        Assert.EndsWith("Minecraft - 自然之需.lnk", lnkPath);
        var (savedTarget, savedArgs) = ShortcutService.ReadShortcut(lnkPath);
        Assert.Equal(@"C:\Launcher\McOfflineLauncher.exe", savedTarget, ignoreCase: true);
        Assert.Contains("--launch \"自然之需\"", savedArgs);
        Assert.Contains("--server \"127.0.0.1:25565\"", savedArgs);
    }

    [Fact]
    public void LaunchArgumentBuilder_DirectConnect_UsesQuickPlayFor120Plus_AndServerPortForLegacy()
    {
        string mcDir = Path.Combine(_tempDir, "mc_direct");
        Directory.CreateDirectory(Path.Combine(mcDir, "versions", "1.21.4"));
        Directory.CreateDirectory(Path.Combine(mcDir, "versions", "1.12.2"));
        Directory.CreateDirectory(Path.Combine(mcDir, "assets", "indexes"));
        File.WriteAllText(Path.Combine(mcDir, "assets", "indexes", "idx.json"), """{"objects":{}}""");
        File.WriteAllText(Path.Combine(mcDir, "versions", "1.21.4", "1.21.4.jar"), "stub");
        File.WriteAllText(Path.Combine(mcDir, "versions", "1.12.2", "1.12.2.jar"), "stub");

        File.WriteAllText(Path.Combine(mcDir, "versions", "1.21.4", "1.21.4.json"), """
        {
          "id": "1.21.4",
          "mainClass": "net.minecraft.client.main.Main",
          "assets": "idx",
          "javaVersion": { "majorVersion": 21 },
          "arguments": { "jvm": ["-cp", "${classpath}"], "game": ["--username", "${auth_player_name}"] },
          "libraries": []
        }
        """);

        File.WriteAllText(Path.Combine(mcDir, "versions", "1.12.2", "1.12.2.json"), """
        {
          "id": "1.12.2",
          "mainClass": "net.minecraft.client.main.Main",
          "assets": "idx",
          "minecraftArguments": "--username ${auth_player_name}",
          "libraries": []
        }
        """);

        var builder = new LaunchArgumentBuilder();
        var modernPlan = builder.Build(new LaunchRequest
        {
            MinecraftDirectory = mcDir,
            VersionName = "1.21.4",
            PlayerName = "Steve",
            DirectConnectServer = "127.0.0.1:25565",
            Java = new JavaInfo { JavaExePath = @"C:\Java21\bin\java.exe", MajorVersion = 21, Is64Bit = true }
        }, new OsContext("windows", "x64", "10.0.26100"));

        int qpIdx = modernPlan.Arguments.IndexOf("--quickPlayMultiplayer");
        Assert.True(qpIdx >= 0 && modernPlan.Arguments[qpIdx + 1] == "127.0.0.1:25565");
        Assert.DoesNotContain("--server", modernPlan.Arguments);

        var legacyPlan = builder.Build(new LaunchRequest
        {
            MinecraftDirectory = mcDir,
            VersionName = "1.12.2",
            PlayerName = "Steve",
            DirectConnectServer = "play.example.com:25577",
            Java = new JavaInfo { JavaExePath = @"C:\Java8\bin\java.exe", MajorVersion = 8, Is64Bit = true }
        }, new OsContext("windows", "x64", "10.0.26100"));

        int srvIdx = legacyPlan.Arguments.IndexOf("--server");
        int portIdx = legacyPlan.Arguments.IndexOf("--port");
        Assert.True(srvIdx >= 0 && legacyPlan.Arguments[srvIdx + 1] == "play.example.com");
        Assert.True(portIdx >= 0 && legacyPlan.Arguments[portIdx + 1] == "25577");
        Assert.DoesNotContain("--quickPlayMultiplayer", legacyPlan.Arguments);
    }

    [Fact]
    public void ConfigService_PersistsVersionProfilesAndDirectConnectServer()
    {
        var cfgSvc = new ConfigService(_tempDir);
        var cfg = new LauncherConfig
        {
            MinecraftDirectory = _tempDir,
            RememberVersionSettings = true,
            DirectConnectServer = "192.168.1.10:25565",
            VersionProfiles = new Dictionary<string, VersionProfileConfig>(StringComparer.OrdinalIgnoreCase)
            {
                ["1.21.4-modpack"] = new VersionProfileConfig
                {
                    MemoryMb = 8192,
                    CustomJvmArguments = "-XX:+AlwaysPreTouch",
                    VersionIsolation = true,
                    DirectConnectServer = "10.0.0.5:25565"
                }
            }
        };

        cfgSvc.Save(cfg);
        var loaded = cfgSvc.Load();

        Assert.True(loaded.RememberVersionSettings);
        Assert.Equal("192.168.1.10:25565", loaded.DirectConnectServer);
        Assert.True(loaded.VersionProfiles.TryGetValue("1.21.4-MODPACK", out var prof));
        Assert.Equal(8192, prof!.MemoryMb);
        Assert.Equal("-XX:+AlwaysPreTouch", prof.CustomJvmArguments);
        Assert.True(prof.VersionIsolation);
        Assert.Equal("10.0.0.5:25565", prof.DirectConnectServer);
    }

    #endregion

    #region Experimental Yggdrasil Authlib-Injector Tests

    [Fact]
    public async Task YggdrasilAuthService_SupportsAliDiscovery_Authenticate_Refresh_AndAuthlibInjectorSha256()
    {
        byte[] fakeJar = Encoding.UTF8.GetBytes(new string('A', 2048));
        string jarSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fakeJar)).ToLowerInvariant();
        const string jarDownloadUrl = "https://authlib.example/authlib-injector.jar";

        using var http = new HttpClient(new StubHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            if (url == "https://skin.example/")
            {
                var r = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<html></html>", Encoding.UTF8, "text/html")
                };
                r.Headers.Add("X-Authlib-Injector-API-Location", "/api/yggdrasil");
                return r;
            }

            if (url == "https://skin.example/api/yggdrasil")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"meta":{"serverName":"TestSkin"}}""", Encoding.UTF8, "application/json")
                };
            }

            if (url == "https://skin.example/api/yggdrasil/authserver/authenticate")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                    {
                      "accessToken": "tok-abc-123",
                      "clientToken": "cli-xyz",
                      "selectedProfile": { "id": "11112222333344445555666677778888", "name": "Sora" },
                      "availableProfiles": [
                        { "id": "11112222333344445555666677778888", "name": "Sora" },
                        { "id": "aaaabbbbccccddddeeeeffff00001111", "name": "AltSora" }
                      ]
                    }
                    """, Encoding.UTF8, "application/json")
                };
            }

            if (url == "https://skin.example/api/yggdrasil/authserver/validate")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (url == "https://skin.example/api/yggdrasil/authserver/refresh")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                    {
                      "accessToken": "tok-refreshed-456",
                      "clientToken": "cli-xyz"
                    }
                    """, Encoding.UTF8, "application/json")
                };
            }

            if (url.Contains("artifact/latest.json"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$$"""
                    {
                      "version": "1.2.5",
                      "download_url": "{{{jarDownloadUrl}}}",
                      "checksums": { "sha256": "{{{jarSha256}}}" }
                    }
                    """, Encoding.UTF8, "application/json")
                };
            }

            if (url == jarDownloadUrl)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(fakeJar)
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var auth = new YggdrasilAuthService(http);

        // 1. ALI discovery + authentication
        var session = await auth.AuthenticateAsync("skin.example", "user@example.com", "secret");
        Assert.Equal("https://skin.example/api/yggdrasil", session.ApiUrl);
        Assert.Equal("TestSkin", session.ServerName);
        Assert.Equal("Sora", session.SelectedProfileName);
        Assert.Equal("11112222333344445555666677778888", session.SelectedProfileId);
        Assert.Equal("tok-abc-123", session.AccessToken);
        Assert.Equal(2, session.AvailableProfiles.Count);
        Assert.False(string.IsNullOrWhiteSpace(session.PrefetchedMetaBase64));

        // 2. Validate returns 403 -> silent refresh renews token
        Assert.True(await auth.ValidateOrRefreshAsync(session));
        Assert.Equal("tok-refreshed-456", session.AccessToken);

        // 3. Download & verify authlib-injector.jar SHA-256
        string jarPath = await auth.EnsureAuthlibInjectorAsync(targetDirectoryOverride: _tempDir);
        Assert.True(File.Exists(jarPath));

        // 4. LaunchArgumentBuilder injects -javaagent, prefetched meta, accessToken & mojang userType
        string mcDir = Path.Combine(_tempDir, "mc_ygg");
        Directory.CreateDirectory(Path.Combine(mcDir, "versions", "1.21.4"));
        Directory.CreateDirectory(Path.Combine(mcDir, "assets", "indexes"));
        File.WriteAllText(Path.Combine(mcDir, "assets", "indexes", "idx.json"), """{"objects":{}}""");
        File.WriteAllText(Path.Combine(mcDir, "versions", "1.21.4", "1.21.4.jar"), "stub");
        File.WriteAllText(Path.Combine(mcDir, "versions", "1.21.4", "1.21.4.json"), """
        {
          "id": "1.21.4",
          "mainClass": "net.minecraft.client.main.Main",
          "assets": "idx",
          "javaVersion": { "majorVersion": 21 },
          "arguments": {
            "jvm": ["-cp", "${classpath}"],
            "game": ["--username", "${auth_player_name}", "--uuid", "${auth_uuid}", "--accessToken", "${auth_access_token}", "--userType", "${user_type}"]
          },
          "libraries": []
        }
        """);

        var plan = new LaunchArgumentBuilder().Build(new LaunchRequest
        {
            MinecraftDirectory = mcDir,
            VersionName = "1.21.4",
            PlayerName = session.SelectedProfileName,
            UseYggdrasilAuth = true,
            YggdrasilApiUrl = session.ApiUrl,
            YggdrasilAuthlibInjectorPath = jarPath,
            YggdrasilPrefetchedMetaBase64 = session.PrefetchedMetaBase64,
            AuthAccessToken = session.AccessToken,
            AuthUuidOverride = session.SelectedProfileId,
            AuthUserTypeOverride = "mojang",
            Java = new JavaInfo { JavaExePath = @"C:\Java21\bin\java.exe", MajorVersion = 21, Is64Bit = true }
        }, new OsContext("windows", "x64", "10.0.26100"));

        Assert.Empty(plan.MissingFiles);
        int mainIdx = plan.Arguments.IndexOf("net.minecraft.client.main.Main");
        int agentIdx = plan.Arguments.FindIndex(a => a.StartsWith("-javaagent:") && a.EndsWith($"={session.ApiUrl}"));
        Assert.True(agentIdx >= 0 && agentIdx < mainIdx);
        Assert.Contains("-Dauthlibinjector.side=client", plan.Arguments);
        Assert.Contains($"-Dauthlibinjector.yggdrasil.prefetched={session.PrefetchedMetaBase64}", plan.Arguments);
        Assert.Contains("tok-refreshed-456", plan.Arguments);
        Assert.Contains("11112222333344445555666677778888", plan.Arguments);
        Assert.Contains("mojang", plan.Arguments);
    }

    [Fact]
    public void YggdrasilHistory_KeepsAtMost10CaseInsensitiveEntries_AndPersistsInConfig()
    {
        var servers = new List<string>();
        for (int i = 1; i <= 12; i++)
        {
            servers = PlayerHistoryHelper.Record(servers, $"https://s{i}.example/api/yggdrasil", PlayerHistoryHelper.YggdrasilHistoryMaxCount, ignoreCase: true);
        }

        Assert.Equal(10, servers.Count);
        Assert.Equal("https://s12.example/api/yggdrasil", servers[0]);
        Assert.Equal("https://s3.example/api/yggdrasil", servers[^1]);

        // Re-entering existing server with different casing moves it to top without duplicating
        servers = PlayerHistoryHelper.Record(servers, "HTTPS://S5.EXAMPLE/API/YGGDRASIL", PlayerHistoryHelper.YggdrasilHistoryMaxCount, ignoreCase: true);
        Assert.Equal(10, servers.Count);
        Assert.Equal("HTTPS://S5.EXAMPLE/API/YGGDRASIL", servers[0]);

        var cfgSvc = new ConfigService(_tempDir);
        cfgSvc.Save(new LauncherConfig
        {
            MinecraftDirectory = _tempDir,
            RecentYggdrasilServers = servers,
            RecentYggdrasilUsernames = ["a@example.com", "b@example.com"]
        });

        var loaded = cfgSvc.Load();
        Assert.Equal(10, loaded.RecentYggdrasilServers.Count);
        Assert.Equal(2, loaded.RecentYggdrasilUsernames.Count);
    }

    [Theory]
    [InlineData(2026, 12, 23, false)]
    [InlineData(2026, 12, 24, true)]
    [InlineData(2026, 12, 25, true)]
    [InlineData(2026, 12, 30, true)]
    [InlineData(2026, 12, 31, true)]
    [InlineData(2027, 1, 1, false)]
    [InlineData(2026, 11, 25, false)]
    public void SeasonalThemeHelper_ChristmasLivery_OnlyActiveDec24ToDec31(int year, int month, int day, bool expected)
    {
        Assert.Equal(expected, SeasonalThemeHelper.IsChristmasSeason(new DateTime(year, month, day)));
    }

    [Fact]
    public void EasterEggClickTracker_TriggersOn5RapidClicks_AndResetsAfter1500msTimeout()
    {
        var tracker = new EasterEggClickTracker(requiredClicks: 5, maxInterval: TimeSpan.FromMilliseconds(1500));
        var t0 = new DateTimeOffset(2026, 12, 31, 8, 0, 0, TimeSpan.Zero);

        // 3 rapid clicks
        Assert.False(tracker.RegisterClick(t0));
        Assert.False(tracker.RegisterClick(t0.AddMilliseconds(400)));
        Assert.False(tracker.RegisterClick(t0.AddMilliseconds(900)));
        Assert.Equal(3, tracker.CurrentCount);

        // Gap of 1600ms (> 1500ms) resets count back to 1
        Assert.False(tracker.RegisterClick(t0.AddMilliseconds(2500)));
        Assert.Equal(1, tracker.CurrentCount);

        // 4 more clicks within 1500ms each -> 5th triggers and resets counter
        Assert.False(tracker.RegisterClick(t0.AddMilliseconds(3500)));
        Assert.False(tracker.RegisterClick(t0.AddMilliseconds(4500)));
        Assert.False(tracker.RegisterClick(t0.AddMilliseconds(5500)));
        Assert.True(tracker.RegisterClick(t0.AddMilliseconds(7000))); // exact 1500ms boundary still counts
        Assert.Equal(0, tracker.CurrentCount);
    }

    [Fact]
    public void SandboxEggSaveHelper_CompressesDecompresses_AndPersistsInsideLauncherConfig()
    {
        string sampleJson = $$$"""{"Version":3,"Width":360,"Height":96,"BlocksRle":"{{{new string('A', 4000)}}}"}""";
        string compressed = SandboxEggSaveHelper.CompressJson(sampleJson);

        Assert.False(string.IsNullOrWhiteSpace(compressed));
        Assert.True(compressed.Length < sampleJson.Length / 4);
        Assert.Equal(sampleJson, SandboxEggSaveHelper.DecompressJson(compressed));
        Assert.Null(SandboxEggSaveHelper.DecompressJson("not-valid-base64!!!"));

        string cfgDir = Path.Combine(_tempDir, "single_cfg_test");
        var cfgSvc = new ConfigService(cfgDir);
        cfgSvc.Save(new LauncherConfig
        {
            MinecraftDirectory = _tempDir,
            SandboxEggSave = compressed
        });

        // Verify ONLY launcher_config.json exists in cfgDir (zero stray sandbox_egg.json)
        var files = Directory.GetFiles(cfgDir);
        Assert.Single(files);
        Assert.Equal("launcher_config.json", Path.GetFileName(files[0]));

        var loaded = cfgSvc.Load();
        Assert.Equal(sampleJson, SandboxEggSaveHelper.DecompressJson(loaded.SandboxEggSave));
    }

    [Fact]
    public void PixelSandbox2D_LadderRegistryRecipeAndClimbing_InitializeWithoutCrash()
    {
        var ladderBlock = PixelSandbox2D.Core.BlockRegistry.Get(PixelSandbox2D.Core.BlockType.Ladder);
        Assert.Equal("梯子", ladderBlock.DisplayName);
        Assert.False(ladderBlock.IsSolid);
        Assert.Equal(PixelSandbox2D.Core.ItemType.Ladder, ladderBlock.DropItem);

        var ladderItem = PixelSandbox2D.Core.ItemRegistry.Get(PixelSandbox2D.Core.ItemType.Ladder);
        Assert.Equal(PixelSandbox2D.Core.BlockType.Ladder, ladderItem.PlacesBlock);

        var ladderRecipe = PixelSandbox2D.Core.RecipeRegistry.Recipes.FirstOrDefault(r => r.Id == "ladder");
        Assert.NotNull(ladderRecipe);
        Assert.Equal(PixelSandbox2D.Core.ItemType.Ladder, ladderRecipe!.OutputItem);
        Assert.Equal(3, ladderRecipe.OutputCount);

        var engine = new PixelSandbox2D.Core.SandboxGameEngine();
        Assert.NotNull(engine);
    }

    #endregion
}
