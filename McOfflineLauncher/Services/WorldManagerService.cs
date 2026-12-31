using System.IO.Compression;
using System.Text.RegularExpressions;
using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public sealed partial class WorldManagerService
{
    [GeneratedRegex(@"§.", RegexOptions.CultureInvariant)]
    private static partial Regex ColorCodeRegex();

    public static string GetSavesDirectory(string gameDirectory) =>
        Path.Combine(gameDirectory, "saves");

    public static string GetBackupsDirectory(string gameDirectory) =>
        Path.Combine(gameDirectory, "saves_backups");

    public List<WorldItem> ScanWorlds(string gameDirectory)
    {
        var results = new List<WorldItem>();
        if (string.IsNullOrWhiteSpace(gameDirectory))
        {
            return results;
        }

        string savesDir = GetSavesDirectory(gameDirectory);
        if (!Directory.Exists(savesDir))
        {
            return results;
        }

        var backups = ListBackups(gameDirectory);

        foreach (string dir in Directory.EnumerateDirectories(savesDir))
        {
            string folderName = Path.GetFileName(dir);
            if (string.IsNullOrWhiteSpace(folderName) || folderName.StartsWith('.'))
            {
                continue;
            }

            string levelDat = Path.Combine(dir, "level.dat");
            if (!File.Exists(levelDat))
            {
                continue;
            }

            results.Add(ReadWorldItem(dir, folderName, levelDat, backups));
        }

        return results
            .OrderByDescending(w => w.LastPlayed)
            .ThenBy(w => w.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static WorldItem ReadWorldItem(
        string folderPath,
        string folderName,
        string levelDatPath,
        List<WorldBackupInfo> allBackups)
    {
        string levelName = folderName;
        string gameMode = "未知模式";
        string gameVersion = string.Empty;
        DateTimeOffset lastPlayed = new DirectoryInfo(folderPath).LastWriteTimeUtc;
        long? seed = null;

        try
        {
            var root = NbtReader.ReadFile(levelDatPath);
            var data = root?.GetCompound("Data");
            if (data is not null)
            {
                string? rawName = data.GetString("LevelName");
                if (!string.IsNullOrWhiteSpace(rawName))
                {
                    levelName = ColorCodeRegex().Replace(rawName, string.Empty).Trim();
                }

                bool hardcore = (data.GetByte("hardcore") ?? 0) != 0;
                int? gameType = data.GetInt("GameType");
                gameMode = hardcore
                    ? "极限模式"
                    : gameType switch
                    {
                        0 => "生存模式",
                        1 => "创造模式",
                        2 => "冒险模式",
                        3 => "旁观模式",
                        _ => "未知模式"
                    };

                var verCompound = data.GetCompound("Version");
                string? verName = verCompound?.GetString("Name");
                if (!string.IsNullOrWhiteSpace(verName))
                {
                    gameVersion = verName.Trim();
                }

                long? lastPlayedMs = data.GetLong("LastPlayed");
                if (lastPlayedMs is > 0)
                {
                    try
                    {
                        lastPlayed = DateTimeOffset.FromUnixTimeMilliseconds(lastPlayedMs.Value);
                    }
                    catch
                    {
                        // Keep directory timestamp fallback
                    }
                }

                seed = data.GetCompound("WorldGenSettings")?.GetLong("seed")
                       ?? data.GetLong("RandomSeed");
            }
        }
        catch
        {
            // Keep safe fallbacks if level.dat is corrupted or unrecognized
        }

        byte[]? iconBytes = null;
        string iconPath = Path.Combine(folderPath, "icon.png");
        if (File.Exists(iconPath))
        {
            try
            {
                var fi = new FileInfo(iconPath);
                if (fi.Length > 0 && fi.Length <= 2 * 1024 * 1024)
                {
                    iconBytes = File.ReadAllBytes(iconPath);
                }
            }
            catch
            {
                // Ignore unreadable icon
            }
        }

        long totalSize = ComputeDirectorySize(folderPath);
        string prefix = folderName + "_";
        int backupCount = allBackups.Count(b =>
            b.FileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

        return new WorldItem
        {
            FolderName = folderName,
            FolderPath = folderPath,
            LevelName = levelName,
            GameModeText = gameMode,
            GameVersion = gameVersion,
            LastPlayed = lastPlayed,
            SizeBytes = totalSize,
            Seed = seed,
            BackupCount = backupCount,
            IconBytes = iconBytes
        };
    }

    public string BackupWorld(WorldItem world, string gameDirectory)
    {
        if (world is null || !Directory.Exists(world.FolderPath))
        {
            throw new DirectoryNotFoundException("找不到要备份的存档目录。");
        }

        string backupsDir = GetBackupsDirectory(gameDirectory);
        Directory.CreateDirectory(backupsDir);

        string safeName = SanitizeFolderName(world.FolderName);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string targetZip = Path.Combine(backupsDir, $"{safeName}_{stamp}.zip");
        string tempZip = targetZip + ".tmp";

        try
        {
            if (File.Exists(tempZip))
            {
                File.Delete(tempZip);
            }

            ZipFile.CreateFromDirectory(
                world.FolderPath,
                tempZip,
                CompressionLevel.Optimal,
                includeBaseDirectory: true);

            File.Move(tempZip, targetZip, overwrite: true);
            return targetZip;
        }
        finally
        {
            try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
        }
    }

    public List<WorldBackupInfo> ListBackups(string gameDirectory, string? folderNameFilter = null)
    {
        var list = new List<WorldBackupInfo>();
        string backupsDir = GetBackupsDirectory(gameDirectory);
        if (!Directory.Exists(backupsDir))
        {
            return list;
        }

        string? prefix = string.IsNullOrWhiteSpace(folderNameFilter)
            ? null
            : SanitizeFolderName(folderNameFilter) + "_";

        try
        {
            foreach (string file in Directory.EnumerateFiles(backupsDir, "*.zip"))
            {
                string name = Path.GetFileName(file);
                if (prefix is not null && !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var fi = new FileInfo(file);
                list.Add(new WorldBackupInfo(file, name, fi.LastWriteTimeUtc, fi.Length));
            }
        }
        catch
        {
            // Ignore unreadable backup directory
        }

        return list.OrderByDescending(b => b.CreatedAt).ToList();
    }

    public string ImportWorldZip(string zipPath, string gameDirectory) =>
        ExtractWorldArchive(zipPath, gameDirectory, targetFolderOverride: null, overwriteExisting: false);

    public string RestoreWorldBackup(
        string backupZipPath,
        string gameDirectory,
        string? targetFolderName = null,
        bool overwriteExisting = true) =>
        ExtractWorldArchive(backupZipPath, gameDirectory, targetFolderName, overwriteExisting);

    private static string ExtractWorldArchive(
        string zipPath,
        string gameDirectory,
        string? targetFolderOverride,
        bool overwriteExisting)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
        {
            throw new FileNotFoundException("找不到指定的存档压缩包。", zipPath);
        }

        string savesDir = GetSavesDirectory(gameDirectory);
        Directory.CreateDirectory(savesDir);

        string stagingRoot = Path.Combine(savesDir, $".staging_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(stagingRoot);
            string fullStagingRoot = Path.GetFullPath(stagingRoot);
            string fullStagingWithSep = fullStagingRoot.EndsWith(Path.DirectorySeparatorChar)
                ? fullStagingRoot
                : fullStagingRoot + Path.DirectorySeparatorChar;

            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    string normalized = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (string.IsNullOrWhiteSpace(normalized))
                    {
                        continue;
                    }

                    string[] parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Any(p => p == ".." || p.Contains(':')))
                    {
                        throw new InvalidDataException($"压缩包包含非法路径：{entry.FullName}");
                    }

                    string destPath = Path.GetFullPath(Path.Combine(fullStagingRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
                    if (!destPath.StartsWith(fullStagingWithSep, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException($"已拦截路径穿越条目：{entry.FullName}");
                    }

                    if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                    {
                        Directory.CreateDirectory(destPath);
                    }
                    else
                    {
                        string? parent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(parent))
                        {
                            Directory.CreateDirectory(parent);
                        }
                        entry.ExtractToFile(destPath, overwrite: true);
                    }
                }
            }

            // Locate the directory containing level.dat inside stagingRoot
            string? worldSourceDir = FindWorldRoot(fullStagingRoot);
            if (string.IsNullOrEmpty(worldSourceDir))
            {
                throw new InvalidDataException("压缩包内未找到有效的 Minecraft 存档文件（level.dat）。");
            }

            string inferredName = string.Equals(worldSourceDir, fullStagingRoot, StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(zipPath)
                : Path.GetFileName(worldSourceDir);

            string desiredFolder = SanitizeFolderName(
                !string.IsNullOrWhiteSpace(targetFolderOverride) ? targetFolderOverride : inferredName);

            string targetPath = Path.Combine(savesDir, desiredFolder);
            if (Directory.Exists(targetPath))
            {
                if (overwriteExisting)
                {
                    Directory.Delete(targetPath, recursive: true);
                }
                else
                {
                    targetPath = GetUniqueDirectoryPath(savesDir, desiredFolder);
                }
            }

            Directory.Move(worldSourceDir, targetPath);
            return targetPath;
        }
        finally
        {
            try { if (Directory.Exists(stagingRoot)) Directory.Delete(stagingRoot, recursive: true); } catch { }
        }
    }

    public void DeleteWorld(WorldItem world, string gameDirectory)
    {
        if (world is null || string.IsNullOrWhiteSpace(world.FolderPath) || !Directory.Exists(world.FolderPath))
        {
            return;
        }

        string savesRoot = Path.GetFullPath(GetSavesDirectory(gameDirectory));
        string savesRootWithSep = savesRoot.EndsWith(Path.DirectorySeparatorChar)
            ? savesRoot
            : savesRoot + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(world.FolderPath);

        if (!target.StartsWith(savesRootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("拒绝删除 saves 目录之外的路径。");
        }

        Directory.Delete(target, recursive: true);
    }

    private static string? FindWorldRoot(string rootDir)
    {
        if (File.Exists(Path.Combine(rootDir, "level.dat")))
        {
            return rootDir;
        }

        foreach (string sub in Directory.EnumerateDirectories(rootDir))
        {
            if (File.Exists(Path.Combine(sub, "level.dat")))
            {
                return sub;
            }
        }

        string? deep = Directory.EnumerateFiles(rootDir, "level.dat", SearchOption.AllDirectories).FirstOrDefault();
        return string.IsNullOrEmpty(deep) ? null : Path.GetDirectoryName(deep);
    }

    private static string GetUniqueDirectoryPath(string parentDir, string baseName)
    {
        string candidate = Path.Combine(parentDir, baseName);
        int suffix = 2;
        while (Directory.Exists(candidate))
        {
            candidate = Path.Combine(parentDir, $"{baseName}_{suffix++}");
        }
        return candidate;
    }

    private static string SanitizeFolderName(string raw)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new string((raw ?? string.Empty)
            .Trim()
            .Select(ch => invalid.Contains(ch) ? '_' : ch)
            .ToArray())
            .Trim('.');
        return string.IsNullOrWhiteSpace(cleaned) ? "World" : cleaned;
    }

    private static long ComputeDirectorySize(string dir)
    {
        long total = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // Skip inaccessible files
                }
            }
        }
        catch
        {
            // Ignore directory enumeration errors
        }

        return total;
    }
}
