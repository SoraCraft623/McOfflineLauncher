using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace McOfflineLauncher.Models;

public sealed class WorldItem
{
    public string FolderName { get; set; } = string.Empty;
    public string FolderPath { get; set; } = string.Empty;
    public string LevelName { get; set; } = string.Empty;
    public string GameModeText { get; set; } = "未知模式";
    public string GameVersion { get; set; } = string.Empty;
    public DateTimeOffset LastPlayed { get; set; }
    public long SizeBytes { get; set; }
    public long? Seed { get; set; }
    public int BackupCount { get; set; }
    public byte[]? IconBytes { get; set; }

    private ImageSource? _cachedIcon;
    private bool _iconDecoded;

    public string DisplayName => string.IsNullOrWhiteSpace(LevelName) ? FolderName : LevelName;

    public string Monogram
    {
        get
        {
            string s = DisplayName.Trim();
            return s.Length > 0 ? s[0].ToString().ToUpperInvariant() : "W";
        }
    }

    public bool HasIcon => IconImage is not null;

    public ImageSource? IconImage
    {
        get
        {
            if (_iconDecoded)
            {
                return _cachedIcon;
            }

            _iconDecoded = true;
            if (IconBytes is null || IconBytes.Length == 0)
            {
                return null;
            }

            try
            {
                using var ms = new MemoryStream(IconBytes);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 64;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                _cachedIcon = bmp;
            }
            catch
            {
                _cachedIcon = null;
            }

            return _cachedIcon;
        }
    }

    public string VersionBadge => string.IsNullOrWhiteSpace(GameVersion) ? string.Empty : $"MC {GameVersion}";
    public string SizeText => FormatBytes(SizeBytes);
    public string LastPlayedText => LastPlayed == default ? "未知时间" : LastPlayed.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    public string SeedText => Seed.HasValue ? Seed.Value.ToString() : string.Empty;
    public bool HasSeed => Seed.HasValue;
    public string BackupBadge => BackupCount > 0 ? $"{BackupCount} 份备份" : string.Empty;

    public string MetaLine
    {
        get
        {
            var parts = new List<string> { $"目录：{FolderName}", $"大小：{SizeText}", $"上次游玩：{LastPlayedText}" };
            if (Seed.HasValue)
            {
                parts.Add($"种子：{Seed.Value}");
            }
            return string.Join(" · ", parts);
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }
}

public sealed record WorldBackupInfo(
    string FilePath,
    string FileName,
    DateTimeOffset CreatedAt,
    long SizeBytes);
