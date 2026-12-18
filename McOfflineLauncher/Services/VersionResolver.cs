using System.Text.Json;
using System.Text.RegularExpressions;
using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public sealed class VersionResolutionException(string message, Exception? inner = null)
    : Exception(message, inner);

public sealed partial class VersionResolver
{
    [GeneratedRegex(@"(?<!\d)(\d+\.\d+(?:\.\d+)?(?:-pre\d+|-rc\d+)?|\d{2}w\d{2}[a-z])(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex McVersionTokenRegex();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public ResolvedVersion Resolve(string minecraftDirectory, string versionName)
    {
        var chain = new List<(string Name, VersionManifestJson Manifest)>();
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        LoadChain(minecraftDirectory, versionName, chain, visiting);

        // chain is currently [child, parent, grandparent...].
        // Merge from root parent down to child so child overrides scalar fields
        // and appends arguments after parent.
        var resolved = new ResolvedVersion
        {
            VersionName = versionName,
            InheritanceChain = chain.Select(x => x.Name).ToList()
        };

        int? effectiveJavaMajor = null;

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            var (name, manifest) = chain[i];

            if (!string.IsNullOrWhiteSpace(manifest.Id))
            {
                resolved.Id = manifest.Id;
            }

            if (!string.IsNullOrWhiteSpace(manifest.Type))
            {
                resolved.Type = manifest.Type;
            }

            if (!string.IsNullOrWhiteSpace(manifest.Jar))
            {
                resolved.JarField = manifest.Jar;
            }

            if (!string.IsNullOrWhiteSpace(manifest.MainClass))
            {
                resolved.MainClass = manifest.MainClass;
            }

            if (!string.IsNullOrWhiteSpace(manifest.Assets))
            {
                resolved.Assets = manifest.Assets;
            }

            if (manifest.AssetIndex is not null)
            {
                resolved.AssetIndex = manifest.AssetIndex;
            }

            if (manifest.JavaVersion?.MajorVersion is > 0)
            {
                effectiveJavaMajor = manifest.JavaVersion.MajorVersion.Value;
            }

            // minecraftArguments: child takes precedence
            if (!string.IsNullOrWhiteSpace(manifest.MinecraftArguments))
            {
                resolved.MinecraftArguments = manifest.MinecraftArguments;
            }

            // arguments: child appends after parent
            if (manifest.Arguments is not null)
            {
                if (manifest.Arguments.Jvm is { Count: > 0 })
                {
                    resolved.HasModernArguments = true;
                    resolved.JvmArguments.AddRange(manifest.Arguments.Jvm);
                }

                if (manifest.Arguments.Game is { Count: > 0 })
                {
                    resolved.HasModernArguments = true;
                    resolved.GameArguments.AddRange(manifest.Arguments.Game);
                }
            }

            // Libraries are accumulated parent -> child so deduplicator gives child priority
            if (manifest.Libraries is { Count: > 0 })
            {
                resolved.Libraries.AddRange(manifest.Libraries);
            }
        }

        if (string.IsNullOrWhiteSpace(resolved.Id))
        {
            resolved.Id = versionName;
        }

        if (effectiveJavaMajor.HasValue)
        {
            resolved.RequiredJavaMajor = effectiveJavaMajor.Value;
            resolved.IsJavaMajorDefaulted = false;
        }
        else
        {
            resolved.RequiredJavaMajor = 8;
            resolved.IsJavaMajorDefaulted = true;
        }

        resolved.DetectedGameVersion = DetectGameVersion(chain, resolved);
        resolved.DetectedModLoader = DetectModLoader(chain, resolved);

        return resolved;
    }

    public static string? DetectGameVersion(
        IReadOnlyList<(string Name, VersionManifestJson Manifest)> chain,
        ResolvedVersion resolved)
    {
        // 1. PCL2 / HMCL patches[] ("id": "game", "version": "1.21.4")
        foreach (var (_, manifest) in chain)
        {
            var gamePatch = manifest.Patches?.FirstOrDefault(p =>
                string.Equals(p.Id, "game", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(p.Version));
            if (gamePatch is not null)
            {
                return gamePatch.Version!.Trim();
            }

            if (!string.IsNullOrWhiteSpace(manifest.ClientVersion))
            {
                return manifest.ClientVersion.Trim();
            }
        }

        // 2. Root parent version in inheritsFrom chain (e.g. "1.21.4-fabric" -> "1.21.4")
        if (resolved.InheritanceChain.Count > 1)
        {
            string rootName = resolved.InheritanceChain[^1];
            string? extracted = TryExtractMcVersionToken(rootName);
            if (!string.IsNullOrWhiteSpace(extracted))
            {
                return extracted;
            }
        }

        // 3. Explicit jar field (often equals vanilla MC version)
        if (!string.IsNullOrWhiteSpace(resolved.JarField))
        {
            string? fromJar = TryExtractMcVersionToken(resolved.JarField);
            if (!string.IsNullOrWhiteSpace(fromJar))
            {
                return fromJar;
            }
        }

        // 4. Fallback: extract version token from version Id or folder name
        return TryExtractMcVersionToken(resolved.Id)
            ?? TryExtractMcVersionToken(resolved.VersionName);
    }

    public static string? DetectModLoader(
        IReadOnlyList<(string Name, VersionManifestJson Manifest)> chain,
        ResolvedVersion resolved)
    {
        // 1. Check patches[] from PCL2 / HMCL
        foreach (var (_, manifest) in chain)
        {
            if (manifest.Patches is null)
            {
                continue;
            }

            foreach (var patch in manifest.Patches)
            {
                string id = (patch.Id ?? string.Empty).Trim().ToLowerInvariant();
                if (id is "quilt" or "quilt-loader") return "quilt";
                if (id is "fabric" or "fabric-loader") return "fabric";
                if (id is "neoforge") return "neoforge";
                if (id is "forge") return "forge";
            }
        }

        // 2. Check mainClass & libraries
        string mainClass = resolved.MainClass ?? string.Empty;
        if (mainClass.Contains("quiltmc", StringComparison.OrdinalIgnoreCase))
        {
            return "quilt";
        }

        if (mainClass.Contains("fabricmc", StringComparison.OrdinalIgnoreCase) ||
            mainClass.Contains("KnotClient", StringComparison.OrdinalIgnoreCase))
        {
            return "fabric";
        }

        bool hasQuilt = false, hasFabric = false, hasNeoForge = false, hasForge = false;
        foreach (var lib in resolved.Libraries)
        {
            string name = lib.Name ?? string.Empty;
            if (name.Contains("org.quiltmc", StringComparison.OrdinalIgnoreCase)) hasQuilt = true;
            else if (name.Contains("net.fabricmc:fabric-loader", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("net.fabricmc:intermediary", StringComparison.OrdinalIgnoreCase)) hasFabric = true;
            else if (name.Contains("net.neoforged", StringComparison.OrdinalIgnoreCase)) hasNeoForge = true;
            else if (name.Contains("net.minecraftforge", StringComparison.OrdinalIgnoreCase)) hasForge = true;
        }

        if (hasQuilt) return "quilt";
        if (hasFabric) return "fabric";
        if (hasNeoForge) return "neoforge";
        if (hasForge) return "forge";

        if (mainClass.Contains("neoforged", StringComparison.OrdinalIgnoreCase)) return "neoforge";
        if (mainClass.Contains("minecraftforge", StringComparison.OrdinalIgnoreCase) ||
            mainClass.Contains("bootstraplauncher", StringComparison.OrdinalIgnoreCase) ||
            mainClass.Contains("modlauncher", StringComparison.OrdinalIgnoreCase))
        {
            return "forge";
        }

        return null;
    }

    internal static string? TryExtractMcVersionToken(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var match = McVersionTokenRegex().Match(text);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static void LoadChain(
        string minecraftDirectory,
        string versionName,
        List<(string Name, VersionManifestJson Manifest)> chain,
        HashSet<string> visiting)
    {
        if (!visiting.Add(versionName))
        {
            var cyclePath = string.Join(" -> ", chain.Select(x => x.Name).Append(versionName));
            throw new VersionResolutionException($"检测到版本继承循环：{cyclePath}");
        }

        string jsonPath = Path.Combine(minecraftDirectory, "versions", versionName, $"{versionName}.json");
        if (!File.Exists(jsonPath))
        {
            if (chain.Count > 0)
            {
                throw new VersionResolutionException(
                    $"版本“{chain[^1].Name}”继承的父版本“{versionName}”缺失，未找到文件：{jsonPath}");
            }

            throw new VersionResolutionException($"未找到版本配置文件：{jsonPath}");
        }

        VersionManifestJson? manifest;
        try
        {
            string jsonText = File.ReadAllText(jsonPath);
            manifest = JsonSerializer.Deserialize<VersionManifestJson>(jsonText, JsonOptions);
        }
        catch (Exception ex)
        {
            throw new VersionResolutionException($"解析版本 JSON 失败（{jsonPath}）：{ex.Message}", ex);
        }

        if (manifest is null)
        {
            throw new VersionResolutionException($"版本 JSON 为空或格式无效：{jsonPath}");
        }

        chain.Add((versionName, manifest));

        if (!string.IsNullOrWhiteSpace(manifest.InheritsFrom))
        {
            LoadChain(minecraftDirectory, manifest.InheritsFrom.Trim(), chain, visiting);
        }
    }
}
