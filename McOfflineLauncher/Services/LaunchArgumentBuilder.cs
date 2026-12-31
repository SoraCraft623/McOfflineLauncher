using System.Text.Json;
using System.Text.RegularExpressions;
using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public sealed partial class LaunchArgumentBuilder
{
    private readonly VersionResolver _versionResolver = new();

    [GeneratedRegex(@"\$\{([A-Za-z0-9_.\-]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    public LaunchPlan Build(
        LaunchRequest request,
        OsContext? osContext = null,
        bool materializeLegacyAssets = true)
    {
        if (string.IsNullOrWhiteSpace(request.MinecraftDirectory))
        {
            throw new InvalidOperationException("请先选择有效的 .minecraft 目录。");
        }

        if (string.IsNullOrWhiteSpace(request.VersionName))
        {
            throw new InvalidOperationException("请先选择要启动的游戏版本。");
        }

        if (string.IsNullOrWhiteSpace(request.PlayerName))
        {
            throw new InvalidOperationException("请输入离线昵称。");
        }

        string exePath = request.Java.GetExecutablePath(request.UseJavaw);
        if (string.IsNullOrWhiteSpace(exePath))
        {
            throw new InvalidOperationException("请先选择有效的 Java 可执行文件。");
        }

        if (osContext is null)
        {
            var host = OsContext.CurrentWindowsX64();
            // Match native library architecture to the selected Java runtime's architecture
            // (so Windows ARM64 can natively run ARM64 Java for modern MC AND emulated x64 Java for legacy MC).
            string effectiveArch = request.Java.IsArm64 ? "arm64" : "x64";
            osContext = host with { Arch = effectiveArch };
        }
        string mcDir = Path.GetFullPath(request.MinecraftDirectory);
        string librariesDir = Path.Combine(mcDir, "libraries");
        string gameDir = request.VersionIsolation
            ? Path.Combine(mcDir, "versions", request.VersionName)
            : mcDir;
        string nativesDir = Path.Combine(mcDir, "versions", request.VersionName, "natives");
        string nativeRuntimeDir = WindowsPathHelper.GetAnsiSafeNativeRuntimeDirectory(nativesDir);

        ResolvedVersion resolved = _versionResolver.Resolve(mcDir, request.VersionName);

        if (string.IsNullOrWhiteSpace(resolved.MainClass))
        {
            throw new VersionResolutionException($"版本“{request.VersionName}”缺少 mainClass 配置。");
        }

        bool useYggdrasil = request.UseYggdrasilAuth &&
                            !string.IsNullOrWhiteSpace(request.YggdrasilApiUrl) &&
                            !string.IsNullOrWhiteSpace(request.YggdrasilAuthlibInjectorPath) &&
                            !string.IsNullOrWhiteSpace(request.AuthAccessToken) &&
                            !string.IsNullOrWhiteSpace(request.AuthUuidOverride);

        string effectiveUuid = useYggdrasil
            ? request.AuthUuidOverride.Trim().Replace("-", string.Empty)
            : OfflineUuidGenerator.Generate(request.PlayerName.Trim());
        string effectiveAccessToken = useYggdrasil ? request.AuthAccessToken.Trim() : "0";
        string effectiveUserType = useYggdrasil
            ? (string.IsNullOrWhiteSpace(request.AuthUserTypeOverride) ? "mojang" : request.AuthUserTypeOverride.Trim())
            : "legacy";

        var plan = new LaunchPlan
        {
            ExecutablePath = exePath,
            WorkingDirectory = gameDir,
            GameDirectory = gameDir,
            NativesDirectory = nativesDir,
            NativeRuntimeDirectory = nativeRuntimeDir,
            MainClass = resolved.MainClass,
            OfflineUuid = effectiveUuid,
            RequiredJavaMajor = resolved.RequiredJavaMajor,
            TargetArch = osContext.Arch
        };

        if (useYggdrasil && !File.Exists(request.YggdrasilAuthlibInjectorPath))
        {
            plan.MissingFiles.Add(request.YggdrasilAuthlibInjectorPath);
        }

        // 1. Resolve libraries (with parent -> child dedup & x64 natives handling)
        var libsResult = LibraryResolver.Resolve(resolved.Libraries, librariesDir, osContext);
        plan.ClasspathEntries.AddRange(libsResult.ClasspathJars);
        plan.NativeJars.AddRange(libsResult.NativeJars);
        plan.MissingFiles.AddRange(libsResult.MissingFiles);

        // 2. Resolve main jar: current version jar -> jar field -> parent chain jar
        var (mainJarPath, mainJarFound) = ResolveMainJar(mcDir, resolved);
        plan.MainJarPath = mainJarPath;
        if (mainJarFound)
        {
            if (!plan.ClasspathEntries.Contains(mainJarPath, StringComparer.OrdinalIgnoreCase))
            {
                plan.ClasspathEntries.Add(mainJarPath);
            }
        }
        else
        {
            plan.MissingFiles.Add(mainJarPath);
        }

        // 3. Validate & prepare assets index (including legacy virtual / map_to_resources)
        var assetsResult = AssetsPreparer.Prepare(resolved, mcDir, gameDir, materializeLegacyAssets);
        plan.AssetIndexPath = assetsResult.AssetIndexPath;
        plan.Warnings.AddRange(assetsResult.Warnings);
        if (assetsResult.AssetIndexMissing)
        {
            plan.MissingFiles.Add(assetsResult.AssetIndexPath);
        }

        // 4. Check Java compatibility warning
        if (request.Java.MajorVersion > 0 &&
            !JavaSelector.IsVersionDirectlyCompatible(request.Java.MajorVersion, resolved.RequiredJavaMajor))
        {
            plan.Warnings.Add(
                $"当前版本需要 Java {resolved.RequiredJavaMajor}，但所选为 Java {request.Java.MajorVersion}（{request.Java.VersionString}），可能无法正常启动。");
        }

        // 5. Build placeholders dictionary (all 20 required placeholders)
        // Ensure every path passed to java.exe is ANSI-safe (8.3 short path -> NTFS junction -> ASCII jar mirror)
        // so non-ANSI paths (e.g. Chinese folder/jar names on E: drive under Cp1252 Windows) never corrupt into "???".
        string classpathStr = string.Join(
            Path.PathSeparator,
            plan.ClasspathEntries.Select(p => WindowsPathHelper.ToJavaSafeFilePath(p, plan.Warnings)));
        var placeholders = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_player_name"] = request.PlayerName.Trim(),
            ["auth_uuid"] = plan.OfflineUuid,
            ["auth_access_token"] = effectiveAccessToken,
            ["auth_session"] = effectiveAccessToken,
            ["auth_xuid"] = "0",
            ["clientid"] = "0",
            ["user_type"] = effectiveUserType,
            ["user_properties"] = "{}",
            ["version_name"] = request.VersionName,
            ["version_type"] = string.IsNullOrWhiteSpace(resolved.Type) ? "release" : resolved.Type,
            ["game_directory"] = WindowsPathHelper.ToJavaSafeDirectoryPath(gameDir),
            ["assets_root"] = WindowsPathHelper.ToJavaSafeDirectoryPath(assetsResult.AssetsRoot),
            ["game_assets"] = WindowsPathHelper.ToJavaSafeDirectoryPath(assetsResult.GameAssetsDirectory),
            ["assets_index_name"] = assetsResult.AssetIndexId,
            ["natives_directory"] = WindowsPathHelper.ToJavaSafeDirectoryPath(nativeRuntimeDir),
            ["library_directory"] = WindowsPathHelper.ToJavaSafeDirectoryPath(librariesDir),
            ["classpath"] = classpathStr,
            ["classpath_separator"] = Path.PathSeparator.ToString(),
            ["launcher_name"] = request.LauncherName,
            ["launcher_version"] = request.LauncherVersion
        };

        // 6. Build JVM arguments
        var jvmArgs = new List<string>();

        int memoryMb = Math.Max(512, request.MemoryMb);
        jvmArgs.Add($"-Xmx{memoryMb}M");

        var memOpt = MemoryOptimizationProvider.Build(
            request.MemoryOptimization,
            memoryMb,
            request.Java.MajorVersion);
        if (memOpt.Arguments.Count > 0)
        {
            jvmArgs.AddRange(memOpt.Arguments);
        }
        if (!string.IsNullOrWhiteSpace(memOpt.Warning))
        {
            plan.Warnings.Add(memOpt.Warning);
        }

        jvmArgs.Add("-Dfile.encoding=UTF-8");
        if (request.Java.MajorVersion >= 18)
        {
            jvmArgs.Add("-Dstdout.encoding=UTF-8");
            jvmArgs.Add("-Dstderr.encoding=UTF-8");
        }

        if (!string.IsNullOrWhiteSpace(request.CustomJvmArguments))
        {
            jvmArgs.AddRange(SplitCommandLineArgs(request.CustomJvmArguments));
        }

        if (useYggdrasil)
        {
            string safeInjectorPath = WindowsPathHelper.ToJavaSafeFilePath(request.YggdrasilAuthlibInjectorPath, plan.Warnings);
            jvmArgs.Add($"-javaagent:{safeInjectorPath}={request.YggdrasilApiUrl.Trim()}");
            jvmArgs.Add("-Dauthlibinjector.side=client");
            if (!string.IsNullOrWhiteSpace(request.YggdrasilPrefetchedMetaBase64))
            {
                jvmArgs.Add($"-Dauthlibinjector.yggdrasil.prefetched={request.YggdrasilPrefetchedMetaBase64.Trim()}");
            }
        }

        if (request.EnableFarLands)
        {
            if (!jvmArgs.Any(a => a.StartsWith("-DMC_DEBUG_ENABLED", StringComparison.Ordinal)))
            {
                jvmArgs.Add("-DMC_DEBUG_ENABLED=true");
            }

            if (!jvmArgs.Any(a => a.StartsWith("-DMC_DEBUG_ENABLE_FARLANDS", StringComparison.Ordinal)))
            {
                jvmArgs.Add("-DMC_DEBUG_ENABLE_FARLANDS=true");
            }
        }

        if (resolved.HasModernArguments && resolved.JvmArguments.Count > 0)
        {
            var parsedJvm = ParseModernArguments(resolved.JvmArguments, osContext);
            bool hasLibraryPath = parsedJvm.Any(a =>
                a.StartsWith("-Djava.library.path=", StringComparison.OrdinalIgnoreCase));
            bool hasClasspath = parsedJvm.Any(a =>
                string.Equals(a, "-cp", StringComparison.Ordinal) ||
                string.Equals(a, "-classpath", StringComparison.Ordinal));

            if (!hasLibraryPath)
            {
                jvmArgs.Add("-Djava.library.path=${natives_directory}");
            }

            jvmArgs.AddRange(parsedJvm);

            if (!hasClasspath)
            {
                jvmArgs.Add("-cp");
                jvmArgs.Add("${classpath}");
            }
        }
        else
        {
            jvmArgs.Add("-Djava.library.path=${natives_directory}");
            jvmArgs.Add("-cp");
            jvmArgs.Add("${classpath}");
        }

        foreach (string arg in jvmArgs)
        {
            plan.Arguments.Add(SubstitutePlaceholders(arg, placeholders));
        }

        // 7. Main class
        plan.Arguments.Add(resolved.MainClass);

        // 8. Build Game arguments
        List<string> rawGameArgs;
        if (resolved.HasModernArguments && resolved.GameArguments.Count > 0)
        {
            rawGameArgs = ParseModernArguments(resolved.GameArguments, osContext);
        }
        else if (!string.IsNullOrWhiteSpace(resolved.MinecraftArguments))
        {
            rawGameArgs = SplitLegacyArguments(resolved.MinecraftArguments);
        }
        else
        {
            rawGameArgs = [];
        }

        foreach (string arg in rawGameArgs)
        {
            plan.Arguments.Add(SubstitutePlaceholders(arg, placeholders));
        }

        if (request.UseCustomResolution && request.WindowWidth > 0 && request.WindowHeight > 0)
        {
            if (!rawGameArgs.Contains("--width", StringComparer.OrdinalIgnoreCase))
            {
                plan.Arguments.Add("--width");
                plan.Arguments.Add(request.WindowWidth.ToString());
            }

            if (!rawGameArgs.Contains("--height", StringComparer.OrdinalIgnoreCase))
            {
                plan.Arguments.Add("--height");
                plan.Arguments.Add(request.WindowHeight.ToString());
            }
        }

        if (request.DemoMode && !rawGameArgs.Contains("--demo", StringComparer.OrdinalIgnoreCase))
        {
            plan.Arguments.Add("--demo");
        }

        if (!string.IsNullOrWhiteSpace(request.DirectConnectServer))
        {
            AppendDirectConnectArguments(plan.Arguments, rawGameArgs, resolved, request.DirectConnectServer);
        }

        return plan;
    }

    internal static (string Host, int? Port) ParseServerAddress(string raw)
    {
        string trimmed = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return (string.Empty, null);
        }

        // Handle bracketed IPv6 e.g. [::1]:25565 or [::1]
        if (trimmed.StartsWith('['))
        {
            int close = trimmed.IndexOf(']');
            if (close > 1)
            {
                string ipv6Host = trimmed[1..close];
                if (close + 1 < trimmed.Length && trimmed[close + 1] == ':' &&
                    int.TryParse(trimmed[(close + 2)..], out int ipv6Port) &&
                    ipv6Port is > 0 and <= 65535)
                {
                    return (ipv6Host, ipv6Port);
                }
                return (ipv6Host, null);
            }
        }

        int lastColon = trimmed.LastIndexOf(':');
        if (lastColon > 0 && trimmed.IndexOf(':') == lastColon &&
            int.TryParse(trimmed[(lastColon + 1)..], out int port) &&
            port is > 0 and <= 65535)
        {
            return (trimmed[..lastColon].Trim(), port);
        }

        return (trimmed, null);
    }

    internal static bool SupportsQuickPlayMultiplayer(ResolvedVersion resolved)
    {
        // Check version JSON game arguments for explicit Mojang quickPlayMultiplayer declaration
        foreach (var elem in resolved.GameArguments)
        {
            if (elem.ValueKind == JsonValueKind.Object &&
                elem.ToString().Contains("quickPlayMultiplayer", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        // Fallback: parse MC version (1.20+ and 26.x+ use --quickPlayMultiplayer; 1.7-1.19.4 use --server / --port)
        string candidate = !string.IsNullOrWhiteSpace(resolved.DetectedGameVersion)
            ? resolved.DetectedGameVersion
            : resolved.VersionName;
        var m = System.Text.RegularExpressions.Regex.Match(candidate, @"\b(\d+)\.(\d+)(?:\.(\d+))?\b");
        if (m.Success &&
            int.TryParse(m.Groups[1].Value, out int major) &&
            int.TryParse(m.Groups[2].Value, out int minor))
        {
            if (major >= 2)
            {
                return true; // e.g. 26.1 / 26.3
            }

            if (major == 1)
            {
                return minor >= 20;
            }
        }

        // Java 21+ releases are always MC 1.20.5+
        return resolved.RequiredJavaMajor >= 21;
    }

    private static void AppendDirectConnectArguments(
        List<string> finalArguments,
        List<string> rawGameArgs,
        ResolvedVersion resolved,
        string rawServer)
    {
        var (host, port) = ParseServerAddress(rawServer);
        if (string.IsNullOrWhiteSpace(host))
        {
            return;
        }

        bool alreadyHasServer = rawGameArgs.Any(a =>
            a.Equals("--quickPlayMultiplayer", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--server", StringComparison.OrdinalIgnoreCase));
        if (alreadyHasServer)
        {
            return;
        }

        if (SupportsQuickPlayMultiplayer(resolved))
        {
            string formatted = host.Contains(':') && !host.StartsWith('[')
                ? (port.HasValue ? $"[{host}]:{port.Value}" : $"[{host}]")
                : (port.HasValue ? $"{host}:{port.Value}" : host);
            finalArguments.Add("--quickPlayMultiplayer");
            finalArguments.Add(formatted);
        }
        else
        {
            finalArguments.Add("--server");
            finalArguments.Add(host);
            if (port.HasValue)
            {
                finalArguments.Add("--port");
                finalArguments.Add(port.Value.ToString());
            }
        }
    }

    /// <summary>
    /// Splits a user-supplied JVM arguments string into discrete tokens while preserving quoted spans.
    /// </summary>
    internal static List<string> SplitCommandLineArgs(string input)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(input))
        {
            return tokens;
        }

        var current = new System.Text.StringBuilder();
        bool inQuotes = false;
        char quoteChar = '\0';

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (inQuotes)
            {
                if (c == quoteChar)
                {
                    inQuotes = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c is '"' or '\'')
            {
                inQuotes = true;
                quoteChar = c;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    internal static (string Path, bool Found) ResolveMainJar(string minecraftDirectory, ResolvedVersion resolved)
    {
        var candidates = new List<string>();

        // 1. Current version's own jar
        candidates.Add(Path.Combine(minecraftDirectory, "versions", resolved.VersionName, $"{resolved.VersionName}.jar"));

        // 2. Explicit "jar" field
        if (!string.IsNullOrWhiteSpace(resolved.JarField))
        {
            string jarFieldPath = Path.Combine(minecraftDirectory, "versions", resolved.JarField, $"{resolved.JarField}.jar");
            if (!candidates.Contains(jarFieldPath, StringComparer.OrdinalIgnoreCase))
            {
                candidates.Add(jarFieldPath);
            }
        }

        // 3. Parent versions in inheritance chain
        foreach (string ancestor in resolved.InheritanceChain.Skip(1))
        {
            string parentJarPath = Path.Combine(minecraftDirectory, "versions", ancestor, $"{ancestor}.jar");
            if (!candidates.Contains(parentJarPath, StringComparer.OrdinalIgnoreCase))
            {
                candidates.Add(parentJarPath);
            }
        }

        foreach (string candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return (Path.GetFullPath(candidate), true);
            }
        }

        // Report the most canonical expected main jar path if missing
        string expected = !string.IsNullOrWhiteSpace(resolved.JarField)
            ? Path.Combine(minecraftDirectory, "versions", resolved.JarField, $"{resolved.JarField}.jar")
            : resolved.InheritanceChain.Count > 1
                ? Path.Combine(minecraftDirectory, "versions", resolved.InheritanceChain[^1], $"{resolved.InheritanceChain[^1]}.jar")
                : candidates[0];

        return (Path.GetFullPath(expected), false);
    }

    internal static List<string> ParseModernArguments(IReadOnlyList<JsonElement> elements, OsContext osContext)
    {
        var output = new List<string>();
        var ruleOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        foreach (var elem in elements)
        {
            if (elem.ValueKind == JsonValueKind.String)
            {
                string? val = elem.GetString();
                if (val is not null)
                {
                    output.Add(val);
                }
            }
            else if (elem.ValueKind == JsonValueKind.Object)
            {
                List<RuleJson>? rules = null;
                if (elem.TryGetProperty("rules", out var rulesProp) && rulesProp.ValueKind == JsonValueKind.Array)
                {
                    rules = rulesProp.Deserialize<List<RuleJson>>(ruleOptions);
                }

                if (!RuleEvaluator.IsAllowed(rules, osContext))
                {
                    continue;
                }

                if (!elem.TryGetProperty("value", out var valueProp))
                {
                    continue;
                }

                if (valueProp.ValueKind == JsonValueKind.String)
                {
                    string? val = valueProp.GetString();
                    if (val is not null)
                    {
                        output.Add(val);
                    }
                }
                else if (valueProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in valueProp.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            string? val = item.GetString();
                            if (val is not null)
                            {
                                output.Add(val);
                            }
                        }
                    }
                }
            }
        }

        return output;
    }

    internal static List<string> SplitLegacyArguments(string minecraftArguments)
    {
        return minecraftArguments
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .ToList();
    }

    internal static string SubstitutePlaceholders(string template, IReadOnlyDictionary<string, string> placeholders)
    {
        return PlaceholderRegex().Replace(template, match =>
        {
            string key = match.Groups[1].Value;
            return placeholders.TryGetValue(key, out string? replacement)
                ? replacement
                : match.Value;
        });
    }
}
