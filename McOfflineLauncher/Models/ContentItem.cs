using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace McOfflineLauncher.Models;

public enum ContentCategory
{
    Mods,
    ResourcePacks,
    ShaderPacks
}

public sealed class ModUpdateInfo
{
    public string ProjectId { get; set; } = string.Empty;
    public string LatestVersionId { get; set; } = string.Empty;
    public string LatestVersionNumber { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string? Sha1 { get; set; }
    public long FileSize { get; set; }
    public string ReleaseType { get; set; } = "release";

    public string IgnoreKey => $"{ProjectId}:{LatestVersionId}";

    public string SizeText => FileSize switch
    {
        >= 1024L * 1024L => $"{FileSize / (1024.0 * 1024.0):F2} MB",
        >= 1024L => $"{FileSize / 1024.0:F1} KB",
        > 0 => $"{FileSize} B",
        _ => "未知大小"
    };

    public string VersionBadge =>
        string.IsNullOrWhiteSpace(LatestVersionNumber)
            ? string.Empty
            : $"v{LatestVersionNumber.TrimStart('v', 'V')}";
}

public sealed class ContentItem : INotifyPropertyChanged
{
    private ImageSource? _cachedIcon;
    private bool _iconDecoded;
    private ModUpdateInfo? _availableUpdate;
    private bool _isUpdateIgnored;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ContentCategory Category { get; set; }
    public string FullPath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string LoaderTag { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public byte[]? IconBytes { get; set; }
    public bool IsEnabled { get; set; } = true;
    public bool CanToggle { get; set; } = true;
    public bool IsDirectory { get; set; }
    public long SizeBytes { get; set; }

    public ModUpdateInfo? AvailableUpdate
    {
        get => _availableUpdate;
        set
        {
            _availableUpdate = value;
            NotifyUpdatePropertiesChanged();
        }
    }

    public bool IsUpdateIgnored
    {
        get => _isUpdateIgnored;
        set
        {
            _isUpdateIgnored = value;
            NotifyUpdatePropertiesChanged();
        }
    }

    public bool HasPendingUpdate => AvailableUpdate is not null && !IsUpdateIgnored;
    public bool HasIgnoredUpdate => AvailableUpdate is not null && IsUpdateIgnored;

    public string UpdateVersionHint =>
        AvailableUpdate is null ? string.Empty : $"→ {AvailableUpdate.VersionBadge}";

    public string UpdateTooltip => AvailableUpdate is null
        ? string.Empty
        : $"发现支持当前版本的最新 Mod：{AvailableUpdate.DisplayName}\n文件：{AvailableUpdate.FileName}（{AvailableUpdate.SizeText}）\n点击一键下载更新并自动校验 SHA-1";

    private void NotifyUpdatePropertiesChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AvailableUpdate)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsUpdateIgnored)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasPendingUpdate)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasIgnoredUpdate)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UpdateVersionHint)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UpdateTooltip)));
    }

    public bool HasIcon => IconBytes is { Length: > 0 } && IconImage is not null;

    public string Monogram =>
        string.IsNullOrWhiteSpace(DisplayName) ? "M" : DisplayName.Trim()[0].ToString().ToUpperInvariant();

    public ImageSource? IconImage
    {
        get
        {
            if (_iconDecoded)
            {
                return _cachedIcon;
            }

            _iconDecoded = true;
            if (IconBytes is not { Length: > 0 })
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

    public string SizeText
    {
        get
        {
            if (IsDirectory)
            {
                return "文件夹";
            }

            if (SizeBytes >= 1024L * 1024L)
            {
                return $"{SizeBytes / (1024.0 * 1024.0):F2} MB";
            }

            if (SizeBytes >= 1024L)
            {
                return $"{SizeBytes / 1024.0:F1} KB";
            }

            return $"{SizeBytes} B";
        }
    }

    public string SummaryLine =>
        !string.IsNullOrWhiteSpace(Description)
            ? Description
            : FileName;

    public string Subtitle
    {
        get
        {
            var parts = new List<string> { FileName, SizeText };
            if (!string.IsNullOrWhiteSpace(Description))
            {
                parts.Add(Description);
            }
            return string.Join(" · ", parts);
        }
    }

    public string DetailTooltip
    {
        get
        {
            var lines = new List<string> { DisplayName };
            if (!string.IsNullOrWhiteSpace(Description))
            {
                lines.Add(Description);
            }
            lines.Add($"文件：{FileName}（{SizeText}）");
            if (!string.IsNullOrWhiteSpace(FullPath))
            {
                lines.Add($"路径：{FullPath}");
            }
            return string.Join(Environment.NewLine, lines);
        }
    }

    public string VersionBadge => string.IsNullOrWhiteSpace(Version) ? string.Empty : $"v{Version.TrimStart('v', 'V')}";

    public string ToggleTooltip => CanToggle
        ? (IsEnabled ? "点击禁用（重命名为 .disabled）" : "点击启用（移除 .disabled 后缀）")
        : "文件夹格式不支持 .disabled 禁用，请手动移出或删除";
}
