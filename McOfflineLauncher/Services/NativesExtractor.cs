using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public sealed record NativesExtractResult(
    bool SkippedFromCache,
    int DllCount,
    List<string> Warnings);

public static class NativesExtractor
{
    public const string StampFileName = ".natives.stamp";

    private static readonly string[] DisallowedX64ArchSegments = ["x86", "arm64", "aarch64", "linux", "macos", "osx"];
    private static readonly string[] DisallowedArm64ArchSegments = ["x86", "x64", "amd64", "x86_64", "linux", "macos", "osx"];

    private sealed class NativesStamp
    {
        [JsonPropertyName("fingerprint")]
        public string Fingerprint { get; set; } = string.Empty;

        [JsonPropertyName("files")]
        public List<NativesStampFile> Files { get; set; } = [];
    }

    private sealed class NativesStampFile
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("size")]
        public long Size { get; set; }
    }

    public static List<string> ExtractAll(
        IEnumerable<NativeLibraryItem> nativeJars,
        string nativesDirectory,
        string targetArch = "x64") =>
        ExtractAllWithResult(nativeJars, nativesDirectory, targetArch).Warnings;

    public static NativesExtractResult ExtractAllWithResult(
        IEnumerable<NativeLibraryItem> nativeJars,
        string nativesDirectory,
        string targetArch = "x64")
    {
        bool isArm64 = string.Equals(targetArch, "arm64", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(targetArch, "aarch64", StringComparison.OrdinalIgnoreCase);
        string normalizedArch = isArm64 ? "arm64" : "x64";

        var jarList = nativeJars.ToList();
        var warnings = new List<string>();
        Directory.CreateDirectory(nativesDirectory);

        string fullNativesDir = Path.GetFullPath(nativesDirectory);
        string fullNativesDirWithSep = fullNativesDir.EndsWith(Path.DirectorySeparatorChar)
            ? fullNativesDir
            : fullNativesDir + Path.DirectorySeparatorChar;
        string stampPath = Path.Combine(fullNativesDir, StampFileName);

        // Fast path: verify .natives.stamp fingerprint + every extracted DLL still exists with exact size
        string? fingerprint = TryComputeFingerprint(jarList, normalizedArch);
        if (!string.IsNullOrEmpty(fingerprint) &&
            TryValidateCacheHit(stampPath, fullNativesDir, fingerprint, out int cachedDllCount))
        {
            return new NativesExtractResult(SkippedFromCache: true, DllCount: cachedDllCount, Warnings: warnings);
        }

        // Invalidate stale stamp before extracting so interrupted runs never produce false cache hits
        TryDeleteFile(stampPath);

        // Best-effort cleanup of stale .dll files; ignore locked files instead of crashing
        CleanupOldNatives(fullNativesDir, warnings);

        var extractedDlls = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        bool hadFailure = false;

        foreach (var item in jarList)
        {
            if (!File.Exists(item.JarPath))
            {
                warnings.Add($"未找到原生库文件，已跳过解压：{item.JarPath}");
                hadFailure = true;
                continue;
            }

            try
            {
                using var archive = ZipFile.OpenRead(item.JarPath);
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name) ||
                        entry.FullName.EndsWith('/') ||
                        entry.FullName.EndsWith('\\'))
                    {
                        continue;
                    }

                    string normalizedEntry = entry.FullName.Replace('\\', '/');

                    if (!IsSafeZipEntryPath(normalizedEntry, fullNativesDir, fullNativesDirWithSep))
                    {
                        warnings.Add($"已拦截疑似路径穿越的压缩包条目：{entry.FullName}（来源：{Path.GetFileName(item.JarPath)}）");
                        continue;
                    }

                    if (IsExcluded(normalizedEntry, item.ExcludePrefixes))
                    {
                        continue;
                    }

                    if (ContainsDisallowedArchSegment(normalizedEntry, isArm64))
                    {
                        continue;
                    }

                    if (!entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string targetFileName = Path.GetFileName(entry.Name);
                    string targetPath = Path.GetFullPath(Path.Combine(fullNativesDir, targetFileName));
                    if (!targetPath.StartsWith(fullNativesDirWithSep, StringComparison.OrdinalIgnoreCase))
                    {
                        warnings.Add($"已拦截非法目标路径：{targetPath}");
                        continue;
                    }

                    try
                    {
                        using var src = entry.Open();
                        using var dst = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.Read);
                        src.CopyTo(dst);
                        extractedDlls[targetFileName] = dst.Length;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        warnings.Add($"原生库文件可能被占用，无法覆盖（已跳过）：{targetPath} ({ex.Message})");
                        hadFailure = true;
                    }
                }
            }
            catch (Exception ex)
            {
                warnings.Add($"解压原生库失败：{item.JarPath} ({ex.Message})");
                hadFailure = true;
            }
        }

        // Write .natives.stamp only when extraction completed cleanly without any I/O failure
        if (!hadFailure && !string.IsNullOrEmpty(fingerprint))
        {
            TryWriteStamp(stampPath, fingerprint, extractedDlls);
        }

        return new NativesExtractResult(SkippedFromCache: false, DllCount: extractedDlls.Count, Warnings: warnings);
    }

    private static string? TryComputeFingerprint(IReadOnlyList<NativeLibraryItem> nativeJars, string targetArch)
    {
        var sb = new StringBuilder(512);
        sb.Append("v2|").AppendLine(targetArch);

        var ordered = nativeJars
            .OrderBy(j => Path.GetFullPath(j.JarPath), StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var item in ordered)
        {
            if (string.IsNullOrWhiteSpace(item.JarPath) || !File.Exists(item.JarPath))
            {
                return null;
            }

            try
            {
                var info = new FileInfo(item.JarPath);
                string fullPath = Path.GetFullPath(item.JarPath).ToLowerInvariant();
                string excludes = item.ExcludePrefixes is { Count: > 0 }
                    ? string.Join(",", item.ExcludePrefixes.OrderBy(e => e, StringComparer.OrdinalIgnoreCase))
                    : string.Empty;
                sb.Append(fullPath)
                  .Append('|')
                  .Append(info.Length)
                  .Append('|')
                  .Append(info.LastWriteTimeUtc.Ticks)
                  .Append('|')
                  .AppendLine(excludes);
            }
            catch
            {
                return null;
            }
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static bool TryValidateCacheHit(
        string stampPath,
        string fullNativesDir,
        string expectedFingerprint,
        out int dllCount)
    {
        dllCount = 0;
        if (!File.Exists(stampPath))
        {
            return false;
        }

        try
        {
            string json = File.ReadAllText(stampPath, Encoding.UTF8);
            var stamp = JsonSerializer.Deserialize<NativesStamp>(json);
            if (stamp is null ||
                !string.Equals(stamp.Fingerprint, expectedFingerprint, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            foreach (var file in stamp.Files)
            {
                if (string.IsNullOrWhiteSpace(file.Name))
                {
                    return false;
                }

                string path = Path.Combine(fullNativesDir, Path.GetFileName(file.Name));
                if (!File.Exists(path))
                {
                    return false;
                }

                var info = new FileInfo(path);
                if (info.Length != file.Size)
                {
                    return false;
                }
            }

            dllCount = stamp.Files.Count;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void TryWriteStamp(string stampPath, string fingerprint, Dictionary<string, long> extractedDlls)
    {
        try
        {
            var stamp = new NativesStamp
            {
                Fingerprint = fingerprint,
                Files = extractedDlls
                    .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(kv => new NativesStampFile { Name = kv.Key, Size = kv.Value })
                    .ToList()
            };

            string json = JsonSerializer.Serialize(stamp, new JsonSerializerOptions { WriteIndented = true });
            string tempPath = stampPath + ".tmp";
            File.WriteAllText(tempPath, json, Encoding.UTF8);
            File.Move(tempPath, stampPath, overwrite: true);
        }
        catch
        {
            // Non-fatal: cache write failure does not affect game launch
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static void CleanupOldNatives(string fullNativesDir, List<string> warnings)
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(fullNativesDir, "*.dll", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    warnings.Add($"旧原生库文件被占用，未能清理（已保留）：{file} ({ex.Message})");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"枚举旧原生库目录失败：{ex.Message}");
        }
    }

    internal static bool IsSafeZipEntryPath(string normalizedEntry, string fullRootDir, string fullRootDirWithSep)
    {
        if (string.IsNullOrWhiteSpace(normalizedEntry))
        {
            return false;
        }

        if (normalizedEntry.StartsWith('/') || normalizedEntry.StartsWith('\\'))
        {
            return false;
        }

        string[] segments = normalizedEntry.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (string seg in segments)
        {
            if (seg == ".." || seg.Contains(':'))
            {
                return false;
            }
        }

        string combined = Path.GetFullPath(Path.Combine(fullRootDir, normalizedEntry.Replace('/', Path.DirectorySeparatorChar)));
        return combined.StartsWith(fullRootDirWithSep, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsExcluded(string normalizedEntry, IReadOnlyList<string> excludePrefixes)
    {
        if (normalizedEntry.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string prefix in excludePrefixes)
        {
            if (string.IsNullOrWhiteSpace(prefix))
            {
                continue;
            }

            string normPrefix = prefix.Replace('\\', '/');
            if (normalizedEntry.StartsWith(normPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsDisallowedArchSegment(string normalizedEntry, bool isArm64)
    {
        string[] disallowed = isArm64 ? DisallowedArm64ArchSegments : DisallowedX64ArchSegments;
        string[] segments = normalizedEntry.Split('/', StringSplitOptions.RemoveEmptyEntries);
        // Check directory segments (exclude the file name itself, so OpenAL32.dll etc. aren't falsely skipped)
        for (int i = 0; i < segments.Length - 1; i++)
        {
            string seg = segments[i].ToLowerInvariant();
            if (disallowed.Contains(seg))
            {
                return true;
            }
        }

        return false;
    }
}
