using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace McOfflineLauncher.Services;

public sealed record JavaInstallResult(
    int MajorVersion,
    string Architecture,
    bool IsEmulatedX64Fallback,
    string InstallDirectory,
    string JavaExePath);

public sealed record JavaInstallProgress(
    string Stage,
    double? Fraction);

/// <summary>
/// Downloads and extracts official portable Eclipse Adoptium Temurin JREs (8, 11, 17, 21, 25)
/// for Windows x64 and Windows ARM64 (with automatic x64 fallback when Adoptium does not ship
/// a Windows aarch64 JRE for older/certain LTS versions). Verifies official SHA-256 checksums.
/// </summary>
public sealed class JavaInstallerService : IDisposable
{
    public const string AdoptiumApiBase = "https://api.adoptium.net/v3";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public JavaInstallerService(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("McOfflineLauncher/1.2.1 (https://github.com/SoraCraft623/McOfflineLauncher)");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            _ownsHttp = true;
        }
    }

    public static string BuildAdoptiumAssetUrl(int ltsMajor, string adoptiumArch)
    {
        int normalized = JavaSelector.GetRecommendedLtsMajor(ltsMajor);
        string arch = string.Equals(adoptiumArch, "aarch64", StringComparison.OrdinalIgnoreCase)
            ? "aarch64"
            : "x64";
        return $"{AdoptiumApiBase}/assets/latest/{normalized}/hotspot?architecture={arch}&image_type=jre&os=windows";
    }

    public static string GetRuntimeRootDirectory(string? minecraftDirectory)
    {
        if (!string.IsNullOrWhiteSpace(minecraftDirectory) && Directory.Exists(minecraftDirectory))
        {
            return Path.Combine(minecraftDirectory, "runtime");
        }

        return Path.Combine(AppContext.BaseDirectory, "runtime");
    }

    public async Task<JavaInstallResult> InstallPortableJreAsync(
        int requiredMajor,
        string? minecraftDirectory,
        IProgress<JavaInstallProgress>? progress = null,
        bool? preferArm64 = null,
        CancellationToken cancellationToken = default)
    {
        int targetMajor = JavaSelector.GetRecommendedLtsMajor(requiredMajor);
        bool wantArm64 = preferArm64 ?? (RuntimeInformation.OSArchitecture == Architecture.Arm64);

        progress?.Report(new JavaInstallProgress($"正在查询 Eclipse Adoptium 官方 Java {targetMajor} 下载地址...", null));

        AdoptiumPackageDto? pkg = null;
        string resolvedArch = "x64";
        bool emulatedFallback = false;

        if (wantArm64)
        {
            pkg = await TryQueryLatestPackageAsync(targetMajor, "aarch64", cancellationToken);
            if (pkg is not null)
            {
                resolvedArch = "arm64";
            }
            else
            {
                pkg = await TryQueryLatestPackageAsync(targetMajor, "x64", cancellationToken);
                resolvedArch = "x64";
                emulatedFallback = true;
            }
        }
        else
        {
            pkg = await TryQueryLatestPackageAsync(targetMajor, "x64", cancellationToken);
            resolvedArch = "x64";
        }

        if (pkg is null || string.IsNullOrWhiteSpace(pkg.Link))
        {
            throw new InvalidOperationException($"未能从 Eclipse Adoptium 获取 Java {targetMajor} 的 Windows JRE 安装包信息，请检查网络后重试。");
        }

        string runtimeRoot = GetRuntimeRootDirectory(minecraftDirectory);
        Directory.CreateDirectory(runtimeRoot);

        string installDir = Path.Combine(runtimeRoot, $"temurin-jre-{targetMajor}-{resolvedArch}");
        string stagingDir = installDir + ".staging";
        string partZipPath = installDir + ".zip.part";

        try
        {
            // 1. Download archive with streaming SHA-256 verification
            string sizeLabel = pkg.Size > 0 ? $"（{pkg.Size / (1024.0 * 1024.0):F1} MB）" : string.Empty;
            string archLabel = resolvedArch == "arm64" ? "ARM64 原生" : (emulatedFallback ? "x64 兼容版" : "x64");
            progress?.Report(new JavaInstallProgress($"正在下载 Java {targetMajor} {archLabel} {sizeLabel}...", 0));

            using (var resp = await _http.GetAsync(pkg.Link, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                resp.EnsureSuccessStatusCode();
                long totalBytes = resp.Content.Headers.ContentLength ?? pkg.Size;

                await using var netStream = await resp.Content.ReadAsStreamAsync(cancellationToken);
                using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

                await using (var fs = new FileStream(partZipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    long received = 0;
                    int read;

                    while ((read = await netStream.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        await fs.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                        sha256.AppendData(buffer, 0, read);
                        received += read;

                        if (totalBytes > 0)
                        {
                            double ratio = Math.Clamp((double)received / totalBytes, 0.0, 1.0);
                            progress?.Report(new JavaInstallProgress(
                                $"正在下载 Java {targetMajor} {archLabel}（{ratio * 100.0:F0}%）...",
                                ratio * 0.85));
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(pkg.Checksum))
                {
                    string actualSha256 = Convert.ToHexString(sha256.GetHashAndReset()).ToLowerInvariant();
                    if (!string.Equals(actualSha256, pkg.Checksum.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        throw new IOException($"Java {targetMajor} 安装包 SHA-256 校验失败，已中止安装。");
                    }
                }
            }

            // 2. Extract safely into staging dir, then swap into target installDir
            progress?.Report(new JavaInstallProgress($"SHA-256 校验通过，正在解压 Java {targetMajor}...", 0.90));

            await Task.Run(() =>
            {
                if (Directory.Exists(stagingDir))
                {
                    Directory.Delete(stagingDir, recursive: true);
                }

                Directory.CreateDirectory(stagingDir);
                ZipFile.ExtractToDirectory(partZipPath, stagingDir, overwriteFiles: true);

                // Unwrap single top-level folder (e.g. jdk-21.0.13+1-jre/) so installDir\bin\java.exe is clean
                string sourceRoot = stagingDir;
                var topDirs = Directory.GetDirectories(stagingDir);
                var topFiles = Directory.GetFiles(stagingDir);
                if (topDirs.Length == 1 && topFiles.Length == 0)
                {
                    sourceRoot = topDirs[0];
                }

                if (Directory.Exists(installDir))
                {
                    Directory.Delete(installDir, recursive: true);
                }

                Directory.Move(sourceRoot, installDir);

                if (Directory.Exists(stagingDir))
                {
                    Directory.Delete(stagingDir, recursive: true);
                }
            }, cancellationToken);

            string javaExe = FindJavaExe(installDir)
                ?? throw new IOException($"解压完成但未在 {installDir} 中找到 bin\\java.exe。");

            progress?.Report(new JavaInstallProgress($"Java {targetMajor} 安装完成！", 1.0));
            return new JavaInstallResult(targetMajor, resolvedArch, emulatedFallback, installDir, javaExe);
        }
        finally
        {
            TryDeleteFile(partZipPath);
            TryDeleteDirectory(stagingDir);
        }
    }

    private async Task<AdoptiumPackageDto?> TryQueryLatestPackageAsync(
        int ltsMajor,
        string adoptiumArch,
        CancellationToken cancellationToken)
    {
        string url = BuildAdoptiumAssetUrl(ltsMajor, adoptiumArch);
        try
        {
            using var resp = await _http.GetAsync(url, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            string json = await resp.Content.ReadAsStringAsync(cancellationToken);
            var assets = JsonSerializer.Deserialize<List<AdoptiumAssetDto>>(json, JsonOptions);
            var pkg = assets?.FirstOrDefault()?.Binary?.Package;
            return pkg is not null && !string.IsNullOrWhiteSpace(pkg.Link) ? pkg : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private static string? FindJavaExe(string rootDir)
    {
        string direct = Path.Combine(rootDir, "bin", "java.exe");
        if (File.Exists(direct))
        {
            return direct;
        }

        try
        {
            return Directory.EnumerateFiles(rootDir, "java.exe", SearchOption.AllDirectories).FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    private sealed class AdoptiumAssetDto
    {
        [JsonPropertyName("binary")]
        public AdoptiumBinaryDto? Binary { get; set; }
    }

    private sealed class AdoptiumBinaryDto
    {
        [JsonPropertyName("package")]
        public AdoptiumPackageDto? Package { get; set; }
    }

    private sealed class AdoptiumPackageDto
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("link")]
        public string Link { get; set; } = string.Empty;

        [JsonPropertyName("size")]
        public long Size { get; set; }

        [JsonPropertyName("checksum")]
        public string? Checksum { get; set; }
    }
}
