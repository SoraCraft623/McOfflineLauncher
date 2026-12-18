using System.IO.Compression;
using McOfflineLauncher.Models;
using McOfflineLauncher.Services;
using Xunit;

namespace McOfflineLauncher.Tests;

public sealed class NativesExtractorTests : IDisposable
{
    private readonly string _tempDir;

    public NativesExtractorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"mc_natives_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void ExtractAll_BlocksPathTraversal_RespectsExclude_AndHandlesLockedFileGracefully()
    {
        string jarPath = Path.Combine(_tempDir, "test-natives-windows.jar");
        string nativesDir = Path.Combine(_tempDir, "natives");
        Directory.CreateDirectory(nativesDir);

        using (var archive = ZipFile.Open(jarPath, ZipArchiveMode.Create))
        {
            WriteZipEntry(archive, "good.dll", "good-bytes");
            WriteZipEntry(archive, "locked.dll", "new-locked-bytes");
            WriteZipEntry(archive, "excluded/skip.dll", "skip-bytes");
            WriteZipEntry(archive, "META-INF/meta.dll", "meta-bytes");
            WriteZipEntry(archive, "windows/x86/bad32.dll", "x86-bytes");
            WriteZipEntry(archive, "../../evil.dll", "evil-bytes");
        }

        // Pre-create and lock locked.dll to verify locked file doesn't crash extraction
        string lockedPath = Path.Combine(nativesDir, "locked.dll");
        File.WriteAllText(lockedPath, "existing-locked");
        using var lockStream = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var warnings = NativesExtractor.ExtractAll(
            [new NativeLibraryItem { JarPath = jarPath, ExcludePrefixes = ["excluded/"] }],
            nativesDir);

        Assert.True(File.Exists(Path.Combine(nativesDir, "good.dll")));
        Assert.False(File.Exists(Path.Combine(nativesDir, "skip.dll")));
        Assert.False(File.Exists(Path.Combine(nativesDir, "meta.dll")));
        Assert.False(File.Exists(Path.Combine(nativesDir, "bad32.dll")));
        Assert.False(File.Exists(Path.Combine(nativesDir, "evil.dll")));
        Assert.False(File.Exists(Path.GetFullPath(Path.Combine(nativesDir, "../../evil.dll"))));

        // Both traversal warning and locked-file warning recorded without throwing
        Assert.Contains(warnings, w => w.Contains("路径穿越"));
        Assert.Contains(warnings, w => w.Contains("被占用"));
        // Locked failure must NOT leave a false cache stamp behind
        Assert.False(File.Exists(Path.Combine(nativesDir, NativesExtractor.StampFileName)));
    }

    [Fact]
    public void ExtractAllWithResult_WritesStampAndSkipsUnchanged_ReextractsOnMissingOrModifiedFile()
    {
        string jarPath = Path.Combine(_tempDir, "lwjgl-natives-windows.jar");
        string nativesDir = Path.Combine(_tempDir, "natives_cached");

        using (var archive = ZipFile.Open(jarPath, ZipArchiveMode.Create))
        {
            WriteZipEntry(archive, "lwjgl.dll", "lwjgl-binary-payload-v1");
            WriteZipEntry(archive, "glfw.dll", "glfw-binary-payload-v1");
        }

        var items = new[] { new NativeLibraryItem { JarPath = jarPath } };

        // 1. First extraction writes DLLs and .natives.stamp
        var first = NativesExtractor.ExtractAllWithResult(items, nativesDir);
        Assert.False(first.SkippedFromCache);
        Assert.Equal(2, first.DllCount);
        Assert.Empty(first.Warnings);
        Assert.True(File.Exists(Path.Combine(nativesDir, NativesExtractor.StampFileName)));

        // Stamp a distinct past timestamp on lwjgl.dll to prove cache hit doesn't overwrite it
        string lwjglPath = Path.Combine(nativesDir, "lwjgl.dll");
        var sentinelTime = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(lwjglPath, sentinelTime);

        // 2. Second extraction hits cache and skips disk write completely
        var second = NativesExtractor.ExtractAllWithResult(items, nativesDir);
        Assert.True(second.SkippedFromCache);
        Assert.Equal(2, second.DllCount);
        Assert.Equal(sentinelTime, File.GetLastWriteTimeUtc(lwjglPath));

        // 3. Deleting one DLL invalidates cache and forces full re-extraction
        File.Delete(Path.Combine(nativesDir, "glfw.dll"));
        var third = NativesExtractor.ExtractAllWithResult(items, nativesDir);
        Assert.False(third.SkippedFromCache);
        Assert.True(File.Exists(Path.Combine(nativesDir, "glfw.dll")));

        // 4. Corrupting (truncating) one DLL also triggers automatic re-extraction
        File.WriteAllText(lwjglPath, string.Empty);
        var fourth = NativesExtractor.ExtractAllWithResult(items, nativesDir);
        Assert.False(fourth.SkippedFromCache);
        Assert.Equal("lwjgl-binary-payload-v1", File.ReadAllText(lwjglPath));

        // 5. Updating source jar invalidates fingerprint and extracts new DLL bytes
        File.Delete(jarPath);
        using (var archive = ZipFile.Open(jarPath, ZipArchiveMode.Create))
        {
            WriteZipEntry(archive, "lwjgl.dll", "lwjgl-binary-payload-v2-updated");
            WriteZipEntry(archive, "glfw.dll", "glfw-binary-payload-v2");
        }
        var fifth = NativesExtractor.ExtractAllWithResult(items, nativesDir);
        Assert.False(fifth.SkippedFromCache);
        Assert.Equal("lwjgl-binary-payload-v2-updated", File.ReadAllText(lwjglPath));
    }

    private static void WriteZipEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(content);
    }
}
