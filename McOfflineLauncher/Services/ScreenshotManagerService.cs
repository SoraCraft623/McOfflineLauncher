using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public sealed class ScreenshotManagerService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp"
    };

    public static string GetScreenshotsDirectory(string gameDirectory) =>
        Path.Combine(gameDirectory, "screenshots");

    public List<ScreenshotItem> ScanScreenshots(string gameDirectory, bool loadThumbnails = true)
    {
        var items = new List<ScreenshotItem>();
        if (string.IsNullOrWhiteSpace(gameDirectory))
        {
            return items;
        }

        string dir = GetScreenshotsDirectory(gameDirectory);
        if (!Directory.Exists(dir))
        {
            return items;
        }

        try
        {
            var files = Directory.EnumerateFiles(dir)
                .Where(f => SupportedExtensions.Contains(Path.GetExtension(f)))
                .Select(f => new FileInfo(f))
                .OrderByDescending(fi => fi.LastWriteTimeUtc)
                .ToList();

            foreach (var fi in files)
            {
                items.Add(new ScreenshotItem
                {
                    FullPath = fi.FullName,
                    FileName = fi.Name,
                    TakenAt = fi.LastWriteTimeUtc,
                    FileSizeBytes = fi.Length,
                    Thumbnail = loadThumbnails ? ScreenshotItem.LoadThumbnail(fi.FullName) : null
                });
            }
        }
        catch
        {
            // Ignore unreadable screenshots directory
        }

        return items;
    }

    public void DeleteScreenshot(ScreenshotItem item, string gameDirectory)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.FullPath) || !File.Exists(item.FullPath))
        {
            return;
        }

        string root = Path.GetFullPath(GetScreenshotsDirectory(gameDirectory));
        string rootWithSep = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(item.FullPath);

        if (!target.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("拒绝删除 screenshots 目录之外的文件。");
        }

        File.Delete(target);
    }
}
