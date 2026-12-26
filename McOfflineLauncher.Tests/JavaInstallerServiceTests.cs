using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using McOfflineLauncher.Services;
using Xunit;

namespace McOfflineLauncher.Tests;

public sealed class JavaInstallerServiceTests : IDisposable
{
    private readonly string _tempDir;

    public JavaInstallerServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"mc_java_install_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    private static (byte[] ZipBytes, string Sha256Hex) BuildFakeJreZip(string rootFolderName)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry($"{rootFolderName}/bin/java.exe");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("fake-java-exe");
        }

        byte[] bytes = ms.ToArray();
        string sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return (bytes, sha256);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }

    [Fact]
    public async Task InstallPortableJreAsync_DownloadsVerifiesSha256AndUnwrapsSingleTopFolder()
    {
        var (zipBytes, sha256) = BuildFakeJreZip("jdk-21.0.13+1-jre");
        const string downloadUrl = "https://adoptium.example/jre-21-x64.zip";

        using var http = new HttpClient(new StubHttpHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            if (url.Contains("/assets/latest/21/hotspot") && url.Contains("architecture=x64"))
            {
                string json = $$$"""
                [{
                  "binary": {
                    "package": {
                      "name": "OpenJDK21U-jre_x64_windows.zip",
                      "link": "{{{downloadUrl}}}",
                      "size": {{{zipBytes.Length}}},
                      "checksum": "{{{sha256}}}"
                    }
                  }
                }]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            }

            if (url == downloadUrl)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(zipBytes)
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var installer = new JavaInstallerService(http);
        var result = await installer.InstallPortableJreAsync(21, _tempDir, preferArm64: false);

        Assert.Equal(21, result.MajorVersion);
        Assert.Equal("x64", result.Architecture);
        Assert.False(result.IsEmulatedX64Fallback);
        Assert.Equal(Path.Combine(_tempDir, "runtime", "temurin-jre-21-x64"), result.InstallDirectory);
        Assert.True(File.Exists(result.JavaExePath));
        Assert.Equal(Path.Combine(result.InstallDirectory, "bin", "java.exe"), result.JavaExePath);
    }

    [Fact]
    public async Task InstallPortableJreAsync_Arm64FallsBackToX64WhenAarch64NotPublished()
    {
        var (zipBytes, sha256) = BuildFakeJreZip("jdk8u442-b06-jre");
        const string downloadUrl = "https://adoptium.example/jre-8-x64.zip";

        using var http = new HttpClient(new StubHttpHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            if (url.Contains("architecture=aarch64"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[]", Encoding.UTF8, "application/json")
                };
            }

            if (url.Contains("/assets/latest/8/hotspot") && url.Contains("architecture=x64"))
            {
                string json = $$$"""
                [{
                  "binary": {
                    "package": {
                      "name": "OpenJDK8U-jre_x64_windows.zip",
                      "link": "{{{downloadUrl}}}",
                      "size": {{{zipBytes.Length}}},
                      "checksum": "{{{sha256}}}"
                    }
                  }
                }]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            }

            if (url == downloadUrl)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(zipBytes)
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var installer = new JavaInstallerService(http);
        var result = await installer.InstallPortableJreAsync(8, _tempDir, preferArm64: true);

        Assert.Equal(8, result.MajorVersion);
        Assert.Equal("x64", result.Architecture);
        Assert.True(result.IsEmulatedX64Fallback);
        Assert.True(File.Exists(result.JavaExePath));
    }

    [Fact]
    public async Task InstallPortableJreAsync_RejectsBadSha256AndCleansUpTempFiles()
    {
        var (zipBytes, _) = BuildFakeJreZip("jdk-17-jre");
        const string downloadUrl = "https://adoptium.example/jre-17-x64.zip";

        using var http = new HttpClient(new StubHttpHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            if (url.Contains("/assets/latest/17/hotspot"))
            {
                string json = $$$"""
                [{
                  "binary": {
                    "package": {
                      "name": "OpenJDK17U-jre_x64_windows.zip",
                      "link": "{{{downloadUrl}}}",
                      "size": {{{zipBytes.Length}}},
                      "checksum": "0000000000000000000000000000000000000000000000000000000000000000"
                    }
                  }
                }]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(zipBytes)
            };
        }));

        using var installer = new JavaInstallerService(http);
        await Assert.ThrowsAsync<IOException>(() => installer.InstallPortableJreAsync(17, _tempDir, preferArm64: false));

        string runtimeDir = Path.Combine(_tempDir, "runtime");
        Assert.Empty(Directory.GetFiles(runtimeDir, "*.part"));
        Assert.False(Directory.Exists(Path.Combine(runtimeDir, "temurin-jre-17-x64")));
    }
}
