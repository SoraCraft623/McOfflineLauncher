using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using McOfflineLauncher.Models;
using McOfflineLauncher.Services;
using Microsoft.Win32;

namespace McOfflineLauncher.Views;

public partial class MainWindow : Window
{
    private const int MaxLogLines = 2000;

    private readonly ConfigService _configService = new();
    private readonly VersionScanner _versionScanner = new();
    private readonly JavaScanner _javaScanner = new();
    private readonly LaunchArgumentBuilder _launchBuilder = new();
    private readonly GameProcessRunner _processRunner = new();
    private readonly ContentManagerService _contentManager = new();
    private readonly ModDexClient _modDexClient = new();
    private readonly ChineseModDictionary _zhDict = new();
    private readonly JavaInstallerService _javaInstaller = new();

    private readonly ObservableCollection<VersionSummary> _versions = [];
    private readonly ObservableCollection<JavaInfo> _javas = [];
    private readonly ObservableCollection<string> _recentPlayers = [];
    private readonly ObservableCollection<ContentItem> _filteredContentItems = [];
    private readonly ObservableCollection<ContentItem> _ignoredUpdateItems = [];
    private readonly ObservableCollection<ModDexProject> _modDexProjects = [];
    private readonly ObservableCollection<ModDexFile> _modDexFiles = [];
    private readonly ConcurrentQueue<string> _pendingLogs = new();
    private readonly Queue<string> _logRingBuffer = new();
    private readonly List<string> _consoleHistory = [];
    private int _consoleHistoryIndex = -1;
    private readonly DispatcherTimer _logFlushTimer;

    private List<ContentItem> _currentCategoryItems = [];
    private ContentCategory _activeCategory = ContentCategory.Mods;
    private int _contentStatusFilter; // 0 = All, 1 = Enabled, 2 = Disabled
    private OnlineContentType _activeOnlineType = OnlineContentType.Mod;
    private ModDexProject? _selectedModDexProject;
    private int _modDexCurrentPage = 1;
    private int _modDexLastPage = 1;
    private bool _modDexHasLoadedOnce;
    private bool _isUpdatingOnlineUi;
    private bool _isDownloadingMod;
    private string? _lastSyncedVersionName;
    private CancellationTokenSource? _modDexSearchCts;
    private CancellationTokenSource? _modDexFilesCts;
    private CancellationTokenSource? _modUpdateCheckCts;
    private CancellationTokenSource? _javaInstallCts;
    private bool _isUpdatingLocalMod;
    private bool _isInstallingJava;
    private int? _recommendedInstallJavaMajor;
    private LauncherConfig _config = new();
    private string _lastGameDirectory = string.Empty;
    private bool _isInitializing = true;
    private bool _isProgrammaticJavaChange;
    private bool _isUpdatingPlayerList;
    private bool _isLaunching;
    private bool _lastLaunchWasDemo;
    private readonly DateTimeOffset _launcherStartedAtUtc = DateTimeOffset.UtcNow;

    public MainWindow()
    {
        InitializeComponent();

        VersionComboBox.ItemsSource = _versions;
        JavaComboBox.ItemsSource = _javas;
        PlayerNameComboBox.ItemsSource = _recentPlayers;
        MemoryOptComboBox.ItemsSource = MemoryOptimizationProvider.GetUiOptions();
        ContentItemsControl.ItemsSource = _filteredContentItems;
        IgnoredUpdatesItemsControl.ItemsSource = _ignoredUpdateItems;
        ModDexProjectsListBox.ItemsSource = _modDexProjects;
        ModDexFilesItemsControl.ItemsSource = _modDexFiles;
        SetActiveNav(0);
        UpdateCategoryButtonStyles();
        UpdateContentStatusFilterStyles();
        UpdateOnlineCategoryUi();

        _processRunner.LogReceived += EnqueueLog;
        _processRunner.ProcessExited += OnGameProcessExited;

        _logFlushTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _logFlushTimer.Tick += LogFlushTimer_Tick;
        _logFlushTimer.Start();

        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;

        int totalRamMb = SystemMemoryHelper.GetTotalPhysicalMemoryMb();
        int sliderMaxMb = SystemMemoryHelper.GetMemorySliderMaxMb();
        MemorySlider.Maximum = sliderMaxMb;
        TotalRamHintText.Text = $"物理内存：{totalRamMb} MB（上限 {sliderMaxMb} MB，步进 512 MB）";

        _config = _configService.Load();

        McDirTextBox.Text = _config.MinecraftDirectory;
        SyncPlayerHistoryUi(_config.PlayerName);
        int clampedMem = Math.Clamp((_config.MemoryMb / 512) * 512, 512, sliderMaxMb);
        MemorySlider.Value = clampedMem;
        MemoryValueText.Text = $"{clampedMem} MB";
        var optOptions = MemoryOptimizationProvider.GetUiOptions();
        MemoryOptComboBox.SelectedItem = optOptions.FirstOrDefault(o => o.Mode == _config.MemoryOptimization) ?? optOptions[0];
        AutoSelectJavaCheckBox.IsChecked = _config.AutoSelectJava;
        CustomJvmArgsTextBox.Text = _config.CustomJvmArguments;
        CustomResolutionCheckBox.IsChecked = _config.UseCustomResolution;
        WindowWidthTextBox.Text = _config.WindowWidth.ToString();
        WindowHeightTextBox.Text = _config.WindowHeight.ToString();
        MinimizeOnLaunchCheckBox.IsChecked = _config.MinimizeOnLaunch;
        PreferHighPerfGpuCheckBox.IsChecked = _config.PreferHighPerformanceGpu;
        PreLaunchMemOptCheckBox.IsChecked = _config.OptimizeMemoryBeforeLaunch;
        IsolationCheckBox.IsChecked = _config.VersionIsolation;
        UseJavawRadio.IsChecked = _config.UseJavaw;
        UseJavaRadio.IsChecked = !_config.UseJavaw;
        EnableFarLandsCheckBox.IsChecked = _config.EnableFarLands;

        UpdateUuidPreview();
        UpdateMemoryOptimizationHint();
        UpdateAdvancedSummary();
        UpdateExperimentalSummary();
        RefreshVersions(_config.SelectedVersion);

        _isInitializing = false;

        await ScanJavasAsync(_config.SelectedJavaPath);
        UpdateJavaCompatibilityWarning();
        UpdateMemoryOptimizationHint();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _logFlushTimer.Stop();
        _modDexSearchCts?.Cancel();
        _modDexFilesCts?.Cancel();
        _javaInstallCts?.Cancel();
        _modDexClient.Dispose();
        _javaInstaller.Dispose();
        CommitPlayerNameToHistory(PlayerNameComboBox.Text, saveImmediately: false);
        SaveCurrentConfig();
    }

    private void RefreshVersions(string? preferredVersionName = null)
    {
        string mcDir = McDirTextBox.Text.Trim();
        string? previous = preferredVersionName ?? (VersionComboBox.SelectedItem as VersionSummary)?.Name;

        _versions.Clear();
        if (Directory.Exists(mcDir))
        {
            foreach (var v in _versionScanner.Scan(mcDir))
            {
                _versions.Add(v);
            }
        }

        if (_versions.Count > 0)
        {
            var match = !string.IsNullOrWhiteSpace(previous)
                ? _versions.FirstOrDefault(v => string.Equals(v.Name, previous, StringComparison.OrdinalIgnoreCase))
                : null;
            VersionComboBox.SelectedItem = match ?? _versions[0];
            BottomStatusText.Text = $"已扫描到 {_versions.Count} 个本地版本。";
        }
        else
        {
            VersionComboBox.SelectedItem = null;
            BottomStatusText.Text = Directory.Exists(mcDir)
                ? "当前目录下未扫描到有效的 versions/<版本>/<版本>.json。"
                : "指定的 .minecraft 目录不存在。";
        }

        ApplyAutoJavaSelectionIfEnabled();
        UpdateJavaCompatibilityWarning();
        UpdateMemoryOptimizationHint();
    }

    private async Task ScanJavasAsync(string? preferredJavaPath = null)
    {
        ScanJavaButton.IsEnabled = false;
        BottomStatusText.Text = "正在扫描本机 Java 环境...";

        try
        {
            string mcDir = McDirTextBox.Text.Trim();
            string? previous = preferredJavaPath ?? (JavaComboBox.SelectedItem as JavaInfo)?.JavaExePath;

            var scanned = await _javaScanner.ScanAsync(mcDir, _config.CustomJavaPaths);

            _isProgrammaticJavaChange = true;
            try
            {
                _javas.Clear();
                foreach (var j in scanned)
                {
                    _javas.Add(j);
                }

                if (_javas.Count > 0)
                {
                    JavaInfo? selected = null;
                    if (AutoSelectJavaCheckBox.IsChecked == true &&
                        VersionComboBox.SelectedItem is VersionSummary selectedVersion)
                    {
                        selected = JavaSelector.SelectBest(_javas, selectedVersion.RequiredJavaMajor);
                    }

                    selected ??= !string.IsNullOrWhiteSpace(previous)
                        ? _javas.FirstOrDefault(j => string.Equals(j.JavaExePath, previous, StringComparison.OrdinalIgnoreCase))
                        : null;

                    if (selected is null && VersionComboBox.SelectedItem is VersionSummary ver)
                    {
                        selected = JavaSelector.SelectBest(_javas, ver.RequiredJavaMajor);
                    }

                    JavaComboBox.SelectedItem = selected ?? _javas[0];
                    BottomStatusText.Text = $"已扫描到 {_javas.Count} 个 Java 环境。";
                }
                else
                {
                    JavaComboBox.SelectedItem = null;
                    BottomStatusText.Text = "未自动发现 Java，请点击“手动浏览”指定 java.exe。";
                }
            }
            finally
            {
                _isProgrammaticJavaChange = false;
            }
        }
        catch (Exception ex)
        {
            BottomStatusText.Text = $"扫描 Java 失败：{ex.Message}";
            EnqueueLog($"[启动器] 扫描 Java 失败：{ex.Message}");
        }
        finally
        {
            ScanJavaButton.IsEnabled = true;
            UpdateJavaCompatibilityWarning();
            UpdateMemoryOptimizationHint();
        }
    }

    private void ApplyAutoJavaSelectionIfEnabled()
    {
        if (AutoSelectJavaCheckBox?.IsChecked != true || _javas.Count == 0)
        {
            return;
        }

        int requiredMajor = (VersionComboBox.SelectedItem as VersionSummary)?.RequiredJavaMajor ?? 8;
        var best = JavaSelector.SelectBest(_javas, requiredMajor);
        if (best is null || ReferenceEquals(JavaComboBox.SelectedItem, best))
        {
            return;
        }

        _isProgrammaticJavaChange = true;
        try
        {
            JavaComboBox.SelectedItem = best;
        }
        finally
        {
            _isProgrammaticJavaChange = false;
        }
    }

    private void UpdateJavaCompatibilityWarning()
    {
        if (JavaWarningBanner is null)
        {
            return;
        }

        var warnings = new List<string>();
        var version = VersionComboBox.SelectedItem as VersionSummary;
        var java = JavaComboBox.SelectedItem as JavaInfo;
        _recommendedInstallJavaMajor = null;

        if (version is not null && !string.IsNullOrWhiteSpace(version.ParseWarning))
        {
            warnings.Add($"版本配置警告：{version.ParseWarning}");
        }

        if (version is not null)
        {
            var assess = JavaSelector.EvaluateCompatibility(_javas, version.RequiredJavaMajor);
            string defaultHint = version.IsJavaMajorDefaulted ? "（JSON 未声明，默认按 Java 8 处理）" : string.Empty;

            if (java is null)
            {
                _recommendedInstallJavaMajor = assess.RecommendedLtsMajor;
                warnings.Add(
                    $"未检测到可用 Java：版本“{version.Name}”需要 Java {version.RequiredJavaMajor}{defaultHint}，可点击右侧一键补齐绿色版 Java {assess.RecommendedLtsMajor}。");
            }
            else
            {
                bool selectedDirectlyCompatible = java.MajorVersion <= 0 ||
                    JavaSelector.IsVersionDirectlyCompatible(java.MajorVersion, version.RequiredJavaMajor);

                if (!selectedDirectlyCompatible)
                {
                    if (assess.Status == JavaCompatibilityStatus.Compatible && assess.BestAvailableJava is not null)
                    {
                        warnings.Add(
                            $"当前所选 Java {java.MajorVersion} 与版本“{version.Name}”（需 Java {version.RequiredJavaMajor}{defaultHint}）不兼容；本机已检测到兼容的 Java {assess.BestAvailableJava.MajorVersion}，可勾选“随版本自动选 Java”切换。");
                    }
                    else if (assess.Status == JavaCompatibilityStatus.GapTooLarge)
                    {
                        _recommendedInstallJavaMajor = assess.RecommendedLtsMajor;
                        warnings.Add(
                            $"Java 版本差距较大：版本“{version.Name}”需要 Java {version.RequiredJavaMajor}{defaultHint}，当前所选为 Java {java.MajorVersion}（{java.VersionString}），可能不兼容，可点击右侧一键补齐绿色版 Java {assess.RecommendedLtsMajor}。");
                    }
                    else
                    {
                        _recommendedInstallJavaMajor = assess.RecommendedLtsMajor;
                        warnings.Add(
                            $"缺少合适 Java：版本“{version.Name}”需要 Java {version.RequiredJavaMajor}{defaultHint}，当前仅有 Java {java.MajorVersion}（{java.VersionString}），可点击右侧一键补齐绿色版 Java {assess.RecommendedLtsMajor}。");
                    }
                }

                if (!java.IsSupportedOnCurrentOs && java.Architecture != "未知")
                {
                    warnings.Add(java.IsArm64
                        ? "架构提示：当前所选为 ARM64 版 Java，无法在 x64 Windows 上运行，请改选 64 位（x64）Java。"
                        : $"架构提示：本启动器原生库仅支持 64 位 Windows，当前所选 Java 为 {java.Architecture}，可能无法加载 natives。");
                }
            }
        }

        if (InstallJavaButton is not null)
        {
            if (_recommendedInstallJavaMajor is int targetLts)
            {
                InstallJavaButton.Content = _isInstallingJava ? $"正在补齐 Java {targetLts}..." : $"一键补齐 Java {targetLts}";
                InstallJavaButton.IsEnabled = !_isInstallingJava && !_isLaunching && !_processRunner.IsRunning;
                InstallJavaButton.Visibility = Visibility.Visible;
            }
            else
            {
                InstallJavaButton.Visibility = Visibility.Collapsed;
            }
        }

        if (warnings.Count > 0)
        {
            JavaWarningText.Text = string.Join(Environment.NewLine, warnings);
            JavaWarningBanner.Visibility = Visibility.Visible;
        }
        else
        {
            JavaWarningBanner.Visibility = Visibility.Collapsed;
        }

        UpdateLaunchHeroSummary();
    }

    private async void InstallJavaButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recommendedInstallJavaMajor is not int targetMajor)
        {
            return;
        }

        await InstallPortableJavaAsync(targetMajor);
    }

    private async Task<JavaInfo?> InstallPortableJavaAsync(int targetMajor)
    {
        if (_isInstallingJava)
        {
            return null;
        }

        int normalizedMajor = JavaSelector.GetRecommendedLtsMajor(targetMajor);
        string mcDir = McDirTextBox.Text.Trim();

        _isInstallingJava = true;
        _javaInstallCts?.Cancel();
        _javaInstallCts = new CancellationTokenSource();

        if (InstallJavaButton is not null)
        {
            InstallJavaButton.IsEnabled = false;
            InstallJavaButton.Content = $"正在补齐 Java {normalizedMajor}...";
        }
        ScanJavaButton.IsEnabled = false;
        LaunchButton.IsEnabled = false;
        LaunchDemoButton.IsEnabled = false;
        if (JavaInstallProgressBar is not null)
        {
            JavaInstallProgressBar.Visibility = Visibility.Visible;
            JavaInstallProgressBar.IsIndeterminate = true;
            JavaInstallProgressBar.Value = 0;
        }

        try
        {
            EnqueueLog($"[启动器] 开始从 Eclipse Adoptium 自动补齐绿色版 Java {normalizedMajor}...");
            var progress = new Progress<JavaInstallProgress>(p =>
            {
                BottomStatusText.Text = p.Stage;
                if (JavaInstallProgressBar is not null)
                {
                    if (p.Fraction.HasValue)
                    {
                        JavaInstallProgressBar.IsIndeterminate = false;
                        JavaInstallProgressBar.Value = Math.Clamp(p.Fraction.Value * 100.0, 0, 100);
                    }
                    else
                    {
                        JavaInstallProgressBar.IsIndeterminate = true;
                    }
                }
            });

            var result = await _javaInstaller.InstallPortableJreAsync(
                normalizedMajor,
                mcDir,
                progress,
                cancellationToken: _javaInstallCts.Token);

            string archNote = result.IsEmulatedX64Fallback
                ? "（Adoptium 暂未提供该版本的 Windows ARM64 JRE，已自动改用 x64 兼容版，Windows ARM64 可无缝运行）"
                : string.Empty;
            EnqueueLog($"[启动器] 绿色版 Java {result.MajorVersion} [{result.Architecture}] 安装成功：{result.JavaExePath}{archNote}");

            await ScanJavasAsync(result.JavaExePath);
            var installed = _javas.FirstOrDefault(j =>
                string.Equals(j.JavaExePath, result.JavaExePath, StringComparison.OrdinalIgnoreCase));

            if (installed is null)
            {
                installed = await _javaScanner.ProbeJavaAsync(result.JavaExePath);
                if (installed is not null)
                {
                    _isProgrammaticJavaChange = true;
                    try
                    {
                        _javas.Insert(0, installed);
                        JavaComboBox.SelectedItem = installed;
                    }
                    finally
                    {
                        _isProgrammaticJavaChange = false;
                    }
                }
            }
            else
            {
                _isProgrammaticJavaChange = true;
                try
                {
                    JavaComboBox.SelectedItem = installed;
                }
                finally
                {
                    _isProgrammaticJavaChange = false;
                }
            }

            BottomStatusText.Text = $"已成功补齐绿色版 Java {result.MajorVersion}（{result.Architecture}）。";
            SaveCurrentConfig();
            return installed;
        }
        catch (OperationCanceledException)
        {
            BottomStatusText.Text = $"已取消补齐 Java {normalizedMajor}。";
            EnqueueLog($"[启动器] 已取消补齐 Java {normalizedMajor}。");
            return null;
        }
        catch (Exception ex)
        {
            BottomStatusText.Text = $"补齐 Java {normalizedMajor} 失败：{ex.Message}";
            EnqueueLog($"[错误] 补齐 Java {normalizedMajor} 失败：{ex.Message}");
            MessageBox.Show(
                this,
                $"补齐绿色版 Java {normalizedMajor} 失败：\n\n{ex.Message}",
                "补齐 Java 失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return null;
        }
        finally
        {
            _isInstallingJava = false;
            if (JavaInstallProgressBar is not null)
            {
                JavaInstallProgressBar.Visibility = Visibility.Collapsed;
            }
            ScanJavaButton.IsEnabled = true;
            if (!_isLaunching && !_processRunner.IsRunning)
            {
                LaunchButton.IsEnabled = true;
                LaunchDemoButton.IsEnabled = true;
            }
            UpdateJavaCompatibilityWarning();
            UpdateMemoryOptimizationHint();
        }
    }

    private void UpdateLaunchHeroSummary()
    {
        if (LaunchHeroVersionText is null)
        {
            return;
        }

        var version = VersionComboBox?.SelectedItem as VersionSummary;
        var java = JavaComboBox?.SelectedItem as JavaInfo;
        string player = (PlayerNameComboBox?.Text ?? string.Empty).Trim();
        int memMb = MemorySlider is not null ? (int)MemorySlider.Value : 2048;
        bool isolated = IsolationCheckBox?.IsChecked == true;

        LaunchHeroAvatarText.Text = string.IsNullOrWhiteSpace(player)
            ? "M"
            : player[0].ToString().ToUpperInvariant();
        LaunchHeroPlayerText.Text = string.IsNullOrWhiteSpace(player) ? "玩家：未填写" : $"玩家：{player}";

        if (version is not null)
        {
            LaunchHeroVersionText.Text = version.Name;
            LaunchHeroLoaderText.Text = version.LoaderDisplayName;
            LaunchHeroLoaderPill.Visibility = Visibility.Visible;
        }
        else
        {
            LaunchHeroVersionText.Text = "未选择游戏版本";
            LaunchHeroLoaderPill.Visibility = Visibility.Collapsed;
        }

        if (java is not null)
        {
            bool compatible = version is null || java.MajorVersion <= 0 ||
                JavaSelector.IsVersionDirectlyCompatible(java.MajorVersion, version.RequiredJavaMajor);
            bool archOk = java.IsSupportedOnCurrentOs || java.Architecture == "未知";
            bool mismatch = !compatible || !archOk;
            string archSuffix = java.IsArm64 ? " ARM64" : string.Empty;
            LaunchHeroJavaText.Text = !archOk
                ? $"Java {java.MajorVersion}（架构不兼容）"
                : mismatch
                    ? $"Java {java.MajorVersion}{archSuffix}（需 {version!.RequiredJavaMajor}）"
                    : $"Java {java.MajorVersion}{archSuffix}";
            LaunchHeroJavaPill.Background = mismatch
                ? new SolidColorBrush(Color.FromRgb(43, 33, 17))
                : new SolidColorBrush(Color.FromRgb(23, 42, 32));
            LaunchHeroJavaText.Foreground = mismatch
                ? new SolidColorBrush(Color.FromRgb(251, 191, 36))
                : new SolidColorBrush(Color.FromRgb(134, 239, 172));
        }
        else
        {
            LaunchHeroJavaText.Text = "未选择 Java";
            LaunchHeroJavaPill.Background = new SolidColorBrush(Color.FromRgb(43, 33, 17));
            LaunchHeroJavaText.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
        }

        var gcMode = GetSelectedMemoryOptimizationMode();
        string gcTag = gcMode switch
        {
            MemoryOptimizationMode.ZgcLowLatency => "ZGC",
            MemoryOptimizationMode.G1Gc => "G1GC",
            MemoryOptimizationMode.Off => "默认 GC",
            _ => (java?.MajorVersion ?? 0) >= 21 ? "自动 ZGC" : "自动 G1GC"
        };
        LaunchHeroMemText.Text = $"{memMb} MB · {gcTag}";
        LaunchHeroScopeText.Text = isolated ? "独立版本隔离" : "共享目录";
    }

    private async void LaunchQuickModsButton_Click(object sender, RoutedEventArgs e)
    {
        _activeCategory = ContentCategory.Mods;
        UpdateCategoryButtonStyles();
        SetActiveNav(1);
        await RefreshContentAsync();
    }

    private void LaunchQuickOpenDirButton_Click(object sender, RoutedEventArgs e)
    {
        string gameDir = GetEffectiveGameDirectoryForLogs();
        if (string.IsNullOrWhiteSpace(gameDir))
        {
            MessageBox.Show(this, "请先选择有效的 .minecraft 目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(gameDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{gameDir}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法打开目录：{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UpdateUuidPreview(string? overrideName = null)
    {
        if (UuidPreviewText is null)
        {
            return;
        }

        string name = (overrideName ?? PlayerNameComboBox?.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(name))
        {
            UuidPreviewText.Text = "离线 UUID：请输入昵称";
            return;
        }

        try
        {
            UuidPreviewText.Text = $"离线 UUID：{OfflineUuidGenerator.Generate(name)}";
        }
        catch
        {
            UuidPreviewText.Text = string.Empty;
        }

        UpdateLaunchHeroSummary();
    }

    private void SyncPlayerHistoryUi(string currentText)
    {
        _isUpdatingPlayerList = true;
        try
        {
            _recentPlayers.Clear();
            foreach (string name in _config.RecentPlayerNames)
            {
                _recentPlayers.Add(name);
            }

            PlayerNameComboBox.Text = currentText;
        }
        finally
        {
            _isUpdatingPlayerList = false;
        }
    }

    private void CommitPlayerNameToHistory(string? rawName, bool saveImmediately = true)
    {
        string trimmed = (rawName ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return;
        }

        var updated = PlayerHistoryHelper.Record(_config.RecentPlayerNames, trimmed);
        bool listChanged = !updated.SequenceEqual(_config.RecentPlayerNames, StringComparer.Ordinal);

        _config.PlayerName = trimmed;
        _config.RecentPlayerNames = updated;

        if (listChanged)
        {
            SyncPlayerHistoryUi(trimmed);
        }

        if (saveImmediately)
        {
            SaveCurrentConfig();
        }
    }

    private void SaveCurrentConfig()
    {
        if (_isInitializing)
        {
            return;
        }

        _config.MinecraftDirectory = McDirTextBox.Text.Trim();
        _config.SelectedVersion = (VersionComboBox.SelectedItem as VersionSummary)?.Name ?? _config.SelectedVersion;
        _config.SelectedJavaPath = (JavaComboBox.SelectedItem as JavaInfo)?.JavaExePath ?? _config.SelectedJavaPath;
        _config.AutoSelectJava = AutoSelectJavaCheckBox.IsChecked == true;
        _config.PlayerName = (PlayerNameComboBox.Text ?? string.Empty).Trim();
        _config.MemoryMb = (int)MemorySlider.Value;
        _config.MemoryOptimization = GetSelectedMemoryOptimizationMode();
        _config.CustomJvmArguments = (CustomJvmArgsTextBox?.Text ?? string.Empty).Trim();
        _config.UseCustomResolution = CustomResolutionCheckBox?.IsChecked == true;
        _config.WindowWidth = ParsePositiveInt(WindowWidthTextBox?.Text, 1280);
        _config.WindowHeight = ParsePositiveInt(WindowHeightTextBox?.Text, 720);
        _config.MinimizeOnLaunch = MinimizeOnLaunchCheckBox?.IsChecked == true;
        _config.PreferHighPerformanceGpu = PreferHighPerfGpuCheckBox?.IsChecked == true;
        _config.OptimizeMemoryBeforeLaunch = PreLaunchMemOptCheckBox?.IsChecked == true;
        _config.VersionIsolation = IsolationCheckBox.IsChecked == true;
        _config.UseJavaw = UseJavawRadio.IsChecked == true;
        _config.EnableFarLands = EnableFarLandsCheckBox?.IsChecked == true;

        _configService.Save(_config);
    }

    private void UpdateExperimentalSummary()
    {
        if (ExperimentalSummaryText is null)
        {
            return;
        }

        ExperimentalSummaryText.Text = EnableFarLandsCheckBox?.IsChecked == true
            ? "（已开启：边界之地）"
            : string.Empty;
    }

    private void ExperimentalSetting_Changed(object sender, RoutedEventArgs e)
    {
        UpdateExperimentalSummary();
        SaveCurrentConfig();
    }

    private static int ParsePositiveInt(string? raw, int fallback) =>
        int.TryParse(raw?.Trim(), out int val) && val > 0 ? val : fallback;

    private void UpdateAdvancedSummary()
    {
        if (AdvancedSummaryText is null || WindowWidthTextBox is null || WindowHeightTextBox is null)
        {
            return;
        }

        bool useRes = CustomResolutionCheckBox?.IsChecked == true;
        WindowWidthTextBox.IsEnabled = useRes;
        WindowHeightTextBox.IsEnabled = useRes;

        var tags = new List<string>();
        if (!string.IsNullOrWhiteSpace(CustomJvmArgsTextBox?.Text))
        {
            tags.Add("自定义 JVM");
        }
        if (useRes)
        {
            tags.Add($"{ParsePositiveInt(WindowWidthTextBox.Text, 1280)}×{ParsePositiveInt(WindowHeightTextBox.Text, 720)}");
        }
        if (MinimizeOnLaunchCheckBox?.IsChecked == true)
        {
            tags.Add("启动最小化");
        }
        if (PreferHighPerfGpuCheckBox?.IsChecked == true)
        {
            tags.Add("高性能显卡");
        }
        if (PreLaunchMemOptCheckBox?.IsChecked == true)
        {
            tags.Add("启动前内存优化");
        }

        AdvancedSummaryText.Text = tags.Count > 0 ? $"（{string.Join(" · ", tags)}）" : string.Empty;
    }

    private void AdvancedSetting_Changed(object sender, RoutedEventArgs e)
    {
        UpdateAdvancedSummary();
        SaveCurrentConfig();
    }

    private MemoryOptimizationMode GetSelectedMemoryOptimizationMode() =>
        (MemoryOptComboBox?.SelectedItem as MemoryOptimizationOption)?.Mode ?? MemoryOptimizationMode.Auto;

    private void UpdateMemoryOptimizationHint()
    {
        if (MemoryOptHintText is null || MemorySlider is null)
        {
            return;
        }

        var mode = GetSelectedMemoryOptimizationMode();
        int memMb = (int)MemorySlider.Value;
        int javaMajor = (JavaComboBox?.SelectedItem as JavaInfo)?.MajorVersion ?? 0;

        var res = MemoryOptimizationProvider.Build(mode, memMb, javaMajor);
        string text = $"当前生效：{res.EffectiveSummary}";
        if (!string.IsNullOrWhiteSpace(res.Warning))
        {
            text += $"（提示：{res.Warning}）";
        }
        else if (res.Arguments.Count > 0)
        {
            text += $"  [{string.Join(' ', res.Arguments)}]";
        }

        MemoryOptHintText.Text = text;
        UpdateLaunchHeroSummary();
    }

    private async void BrowseMcDirButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择 .minecraft 目录",
            Multiselect = false
        };

        if (Directory.Exists(McDirTextBox.Text.Trim()))
        {
            dialog.InitialDirectory = McDirTextBox.Text.Trim();
        }

        if (dialog.ShowDialog(this) == true)
        {
            McDirTextBox.Text = dialog.FolderName;
            RefreshVersions();
            await ScanJavasAsync();
            SaveCurrentConfig();
        }
    }

    private void McDirTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        RefreshVersions();
        SaveCurrentConfig();
    }

    private void McDirTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            RefreshVersions();
            SaveCurrentConfig();
        }
    }

    private void RefreshVersionsButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshVersions();
        SaveCurrentConfig();
    }

    private async void ScanJavaButton_Click(object sender, RoutedEventArgs e)
    {
        await ScanJavasAsync();
        SaveCurrentConfig();
    }

    private async void BrowseJavaButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择 java.exe 或 javaw.exe",
            Filter = "Java 可执行文件 (java.exe;javaw.exe)|java.exe;javaw.exe|可执行文件 (*.exe)|*.exe",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            var info = await _javaScanner.ProbeJavaAsync(dialog.FileName);
            if (info is null)
            {
                MessageBox.Show(this, "无法读取所选 Java 文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!_config.CustomJavaPaths.Contains(info.JavaExePath, StringComparer.OrdinalIgnoreCase))
            {
                _config.CustomJavaPaths.Add(info.JavaExePath);
            }

            var existing = _javas.FirstOrDefault(j =>
                string.Equals(j.JavaExePath, info.JavaExePath, StringComparison.OrdinalIgnoreCase));
            _isProgrammaticJavaChange = true;
            try
            {
                AutoSelectJavaCheckBox.IsChecked = false;
                if (existing is null)
                {
                    _javas.Insert(0, info);
                    JavaComboBox.SelectedItem = info;
                }
                else
                {
                    JavaComboBox.SelectedItem = existing;
                }
            }
            finally
            {
                _isProgrammaticJavaChange = false;
            }

            UpdateJavaCompatibilityWarning();
            UpdateMemoryOptimizationHint();
            SaveCurrentConfig();
        }
    }

    private void VersionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        ApplyAutoJavaSelectionIfEnabled();
        UpdateJavaCompatibilityWarning();
        UpdateMemoryOptimizationHint();
        SaveCurrentConfig();
    }

    private void JavaComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        if (!_isProgrammaticJavaChange && AutoSelectJavaCheckBox.IsChecked == true)
        {
            AutoSelectJavaCheckBox.IsChecked = false;
        }

        UpdateJavaCompatibilityWarning();
        UpdateMemoryOptimizationHint();
        SaveCurrentConfig();
    }

    private void AutoSelectJavaCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        if (AutoSelectJavaCheckBox.IsChecked == true)
        {
            ApplyAutoJavaSelectionIfEnabled();
            UpdateJavaCompatibilityWarning();
            UpdateMemoryOptimizationHint();
            if (JavaComboBox.SelectedItem is JavaInfo chosen)
            {
                BottomStatusText.Text = $"已自动匹配 Java {chosen.MajorVersion}（{chosen.VersionString}）。";
            }
        }

        SaveCurrentConfig();
    }

    private void MemoryOptComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateMemoryOptimizationHint();
        SaveCurrentConfig();
    }

    private void PlayerNameComboBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingPlayerList)
        {
            return;
        }

        UpdateUuidPreview();
        SaveCurrentConfig();
    }

    private void PlayerNameComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || _isUpdatingPlayerList)
        {
            return;
        }

        if (PlayerNameComboBox.SelectedItem is string chosen && !string.IsNullOrWhiteSpace(chosen))
        {
            UpdateUuidPreview(chosen);
            CommitPlayerNameToHistory(chosen);
        }
    }

    private void PlayerNameComboBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _isUpdatingPlayerList)
        {
            return;
        }

        CommitPlayerNameToHistory(PlayerNameComboBox.Text);
    }

    private void PlayerNameComboBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitPlayerNameToHistory(PlayerNameComboBox.Text);
        }
    }

    private void MemorySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (MemoryValueText is not null)
        {
            MemoryValueText.Text = $"{(int)e.NewValue} MB";
        }

        UpdateMemoryOptimizationHint();
        SaveCurrentConfig();
    }

    private void SettingControl_Changed(object sender, RoutedEventArgs e)
    {
        UpdateLaunchHeroSummary();
        SaveCurrentConfig();
    }

    private async void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        await LaunchGameAsync(demoMode: false);
    }

    private async void LaunchDemoButton_Click(object sender, RoutedEventArgs e)
    {
        await LaunchGameAsync(demoMode: true);
    }

    private async Task LaunchGameAsync(bool demoMode)
    {
        if (_isLaunching || _isInstallingJava || _processRunner.IsRunning)
        {
            return;
        }

        string mcDir = McDirTextBox.Text.Trim();
        var version = VersionComboBox.SelectedItem as VersionSummary;
        var java = JavaComboBox.SelectedItem as JavaInfo;
        string playerName = (PlayerNameComboBox.Text ?? string.Empty).Trim();

        if (!Directory.Exists(mcDir))
        {
            MessageBox.Show(this, "请选择存在的 .minecraft 目录。", "无法启动", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (version is null)
        {
            MessageBox.Show(this, "请先选择要启动的游戏版本。", "无法启动", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(playerName))
        {
            MessageBox.Show(this, "请输入离线昵称。", "无法启动", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        bool selectedJavaCompatible = java is not null &&
            (java.IsSupportedOnCurrentOs || java.Architecture == "未知") &&
            (java.MajorVersion <= 0 || JavaSelector.IsVersionDirectlyCompatible(java.MajorVersion, version.RequiredJavaMajor));

        if (!selectedJavaCompatible)
        {
            var assess = JavaSelector.EvaluateCompatibility(_javas, version.RequiredJavaMajor);
            int targetLts = assess.RecommendedLtsMajor;

            if (java is null || assess.Status == JavaCompatibilityStatus.MissingOrTooLow)
            {
                string currentDesc = java is null
                    ? "当前未检测到可用的 Java 运行环境。"
                    : $"当前所选为 Java {java.MajorVersion}（{java.VersionString}），低于版本“{version.Name}”所需的 Java {version.RequiredJavaMajor}。";
                var answer = MessageBox.Show(
                    this,
                    $"{currentDesc}\n\n是否自动从 Eclipse Adoptium 补齐绿色版 Java {targetLts}（支持 8/11/17/21/25）并继续启动？" +
                    (java is not null ? "\n（「是」= 一键补齐并切换，「否」= 仍用当前 Java 启动，「取消」= 中止启动）" : string.Empty),
                    "补齐合适 Java 版本",
                    java is null ? MessageBoxButton.YesNo : MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (answer == MessageBoxResult.Yes)
                {
                    var installed = await InstallPortableJavaAsync(targetLts);
                    if (installed is null)
                    {
                        return;
                    }
                    java = installed;
                }
                else if (answer != MessageBoxResult.No || java is null)
                {
                    return;
                }
            }
            else if (assess.Status == JavaCompatibilityStatus.GapTooLarge)
            {
                var answer = MessageBox.Show(
                    this,
                    $"版本“{version.Name}”需要 Java {version.RequiredJavaMajor}，当前所选为 Java {java.MajorVersion}（{java.VersionString}），版本差距较大，可能导致启动失败或 Mod 不兼容。\n\n是否自动补齐绿色版 Java {targetLts}？\n（「是」= 一键补齐并切换，「否」= 仍用当前 Java 启动，「取消」= 中止启动）",
                    "Java 版本差距较大提示",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);

                if (answer == MessageBoxResult.Yes)
                {
                    var installed = await InstallPortableJavaAsync(targetLts);
                    if (installed is null)
                    {
                        return;
                    }
                    java = installed;
                }
                else if (answer == MessageBoxResult.Cancel)
                {
                    return;
                }
            }
            else if (java.MajorVersion > 0 && !JavaSelector.IsVersionDirectlyCompatible(java.MajorVersion, version.RequiredJavaMajor))
            {
                var confirm = MessageBox.Show(
                    this,
                    $"版本“{version.Name}”需要 Java {version.RequiredJavaMajor}，当前所选为 Java {java.MajorVersion}（{java.VersionString}），可能无法正常启动。\n\n确定仍要继续吗？",
                    "Java 版本不匹配提示",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (confirm != MessageBoxResult.Yes)
                {
                    return;
                }
            }
        }

        if (java is null)
        {
            return;
        }

        CommitPlayerNameToHistory(playerName, saveImmediately: false);
        SaveCurrentConfig();

        _isLaunching = true;
        _lastLaunchWasDemo = demoMode;
        UpdateRunningUiState(
            isRunning: true,
            badgeText: demoMode ? "正在准备试玩模式..." : "正在准备启动...",
            statusText: demoMode
                ? "正在以试玩模式（--demo）解析版本配置、校验文件并解压原生库..."
                : "正在解析版本配置、校验文件并解压原生库...");

        var request = new LaunchRequest
        {
            MinecraftDirectory = mcDir,
            VersionName = version.Name,
            Java = java,
            UseJavaw = UseJavawRadio.IsChecked == true,
            PlayerName = playerName,
            MemoryMb = (int)MemorySlider.Value,
            MemoryOptimization = GetSelectedMemoryOptimizationMode(),
            CustomJvmArguments = (CustomJvmArgsTextBox.Text ?? string.Empty).Trim(),
            UseCustomResolution = CustomResolutionCheckBox.IsChecked == true,
            WindowWidth = ParsePositiveInt(WindowWidthTextBox.Text, 1280),
            WindowHeight = ParsePositiveInt(WindowHeightTextBox.Text, 720),
            VersionIsolation = IsolationCheckBox.IsChecked == true,
            DemoMode = demoMode,
            EnableFarLands = EnableFarLandsCheckBox?.IsChecked == true
        };

        try
        {
            var memOptPreview = MemoryOptimizationProvider.Build(request.MemoryOptimization, request.MemoryMb, request.Java.MajorVersion);
            string modeTag = demoMode ? "（试玩模式 --demo）" : string.Empty;
            EnqueueLog($"========== 准备启动：{request.VersionName}{modeTag} ==========");
            EnqueueLog($"[启动器] 玩家：{request.PlayerName} | 内存：{request.MemoryMb} MB | 内存优化：{memOptPreview.EffectiveSummary} | 版本隔离：{(request.VersionIsolation ? "开启" : "关闭")}");
            if (demoMode)
            {
                EnqueueLog("[启动器] 实验性启动模式：已附加官方试玩参数 --demo");
            }
            if (request.EnableFarLands)
            {
                EnqueueLog("[启动器] 实验性选项：已开启边界之地（-DMC_DEBUG_ENABLED=true -DMC_DEBUG_ENABLE_FARLANDS=true）");
            }
            EnqueueLog($"[启动器] Java：{request.Java.GetExecutablePath(request.UseJavaw)} (Java {request.Java.MajorVersion}, {request.Java.Architecture} -> natives:{request.Java.NativeArch})");

            LaunchPlan plan = await Task.Run(() => _launchBuilder.Build(request));

            foreach (string warn in plan.Warnings)
            {
                EnqueueLog($"[警告] {warn}");
            }

            if (plan.MissingFiles.Count > 0)
            {
                EnqueueLog($"[错误] 缺少 {plan.MissingFiles.Count} 个必需文件，已中止启动：");
                foreach (string missing in plan.MissingFiles)
                {
                    EnqueueLog($"  - {missing}");
                }

                LogExpander.IsExpanded = true;
                UpdateRunningUiState(isRunning: false, badgeText: "缺少文件", statusText: $"启动中止：缺少 {plan.MissingFiles.Count} 个必需文件。");

                string preview = string.Join(Environment.NewLine, plan.MissingFiles.Take(15));
                if (plan.MissingFiles.Count > 15)
                {
                    preview += $"{Environment.NewLine}... 其余 {plan.MissingFiles.Count - 15} 个文件请查看日志框。";
                }

                MessageBox.Show(
                    this,
                    $"本地缺少以下必需文件（本启动器为纯离线模式，不自动下载）：\n\n{preview}",
                    "缺少必需文件，已中止启动",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            EnqueueLog($"[启动器] 主类：{plan.MainClass}");
            EnqueueLog($"[启动器] 游戏目录：{plan.GameDirectory}");

            var (primaryExtract, mirrorExtract) = await Task.Run(() =>
            {
                var primary = NativesExtractor.ExtractAllWithResult(plan.NativeJars, plan.NativesDirectory, plan.TargetArch);
                NativesExtractResult? mirror = null;
                if (!string.Equals(plan.NativeRuntimeDirectory, plan.NativesDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    mirror = NativesExtractor.ExtractAllWithResult(plan.NativeJars, plan.NativeRuntimeDirectory, plan.TargetArch);
                }
                return (primary, mirror);
            });

            if (primaryExtract.SkippedFromCache)
            {
                EnqueueLog($"[启动器] 原生库指纹一致且完整（{primaryExtract.DllCount} 个 DLL），已秒跳过重复解压：{plan.NativesDirectory}");
            }
            else
            {
                EnqueueLog($"[启动器] 已解压原生库（{plan.NativeJars.Count} 个包 → {primaryExtract.DllCount} 个 DLL）并写入指纹缓存：{plan.NativesDirectory}");
            }

            foreach (string warn in primaryExtract.Warnings)
            {
                EnqueueLog($"[原生库警告] {warn}");
            }

            if (mirrorExtract is not null)
            {
                EnqueueLog(mirrorExtract.SkippedFromCache
                    ? $"[启动器] 兼容代码页镜像原生库指纹一致（{mirrorExtract.DllCount} 个 DLL），已跳过解压：{plan.NativeRuntimeDirectory}"
                    : $"[启动器] 检测到非 UTF-8 系统代码页，已同步镜像原生库（{mirrorExtract.DllCount} 个 DLL）：{plan.NativeRuntimeDirectory}");
                foreach (string warn in mirrorExtract.Warnings)
                {
                    EnqueueLog($"[原生库警告] {warn}");
                }
            }

            bool preferHighPerfGpu = PreferHighPerfGpuCheckBox.IsChecked == true;
            bool optimizeMemBeforeLaunch = PreLaunchMemOptCheckBox.IsChecked == true;

            if (preferHighPerfGpu)
            {
                var (ok, configuredPaths, gpuErr) = await Task.Run(() =>
                    SystemOptimizationService.ApplyHighPerformanceGpuPreference(plan.ExecutablePath));
                if (ok)
                {
                    EnqueueLog($"[启动器] 已启用高性能显卡偏好（为 {configuredPaths.Count} 个 Java 可执行文件设置独显优先）。");
                }
                else
                {
                    EnqueueLog($"[警告] 设置高性能显卡偏好失败（不影响启动）：{gpuErr}");
                }
            }

            if (optimizeMemBeforeLaunch)
            {
                BottomStatusText.Text = "正在执行启动前内存优化，释放后台闲置内存...";
                var trimReport = await Task.Run(SystemOptimizationService.TrimMemoryBeforeLaunch);
                EnqueueLog(
                    $"[启动器] 启动前内存优化完成：可用内存 {trimReport.BeforeAvailableMb} MB → {trimReport.AfterAvailableMb} MB（净释放约 {trimReport.ReleasedMb} MB，整理 {trimReport.TrimmedProcessCount} 个后台进程）。");
            }

            _lastGameDirectory = plan.GameDirectory;
            _processRunner.Start(plan, request.UseJavaw, preferHighPerformanceGpu: preferHighPerfGpu);

            int? pid = _processRunner.CurrentProcessId;
            EnqueueLog($"[启动器] 进程已启动（PID: {pid}）。");
            UpdateRunningUiState(
                isRunning: true,
                badgeText: demoMode ? $"试玩运行中 (PID {pid})" : $"运行中 (PID {pid})",
                statusText: demoMode
                    ? $"游戏正在以试玩模式运行（{request.VersionName}，PID {pid}）..."
                    : $"游戏正在运行（{request.VersionName}，PID {pid}）...");

            if (MinimizeOnLaunchCheckBox.IsChecked == true)
            {
                WindowState = WindowState.Minimized;
            }
        }
        catch (Exception ex)
        {
            EnqueueLog($"[错误] 启动失败：{ex.Message}");
            LogExpander.IsExpanded = true;
            UpdateRunningUiState(isRunning: false, badgeText: "启动失败", statusText: $"启动失败：{ex.Message}");
            MessageBox.Show(this, ex.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _isLaunching = false;
            if (!_processRunner.IsRunning)
            {
                LaunchButton.IsEnabled = true;
                LaunchDemoButton.IsEnabled = true;
                KillButton.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void KillButton_Click(object sender, RoutedEventArgs e)
    {
        if (_processRunner.TryKill())
        {
            EnqueueLog("[启动器] 已请求强制终止游戏进程。");
        }
    }

    private void OnGameProcessExited(int exitCode)
    {
        EnqueueLog($"[启动器] 游戏进程已退出，退出码：{exitCode}");

        string? recentCrashPath = null;
        if (exitCode != 0 && !string.IsNullOrWhiteSpace(_lastGameDirectory))
        {
            recentCrashPath = FindNewestCrashReport(_lastGameDirectory, TimeSpan.FromMinutes(3));
            if (!string.IsNullOrEmpty(recentCrashPath))
            {
                EnqueueLog($"[启动器] 检测到最新崩溃报告：{recentCrashPath}");
            }
        }

        Dispatcher.BeginInvoke(() =>
        {
            string badge = exitCode == 0 ? "已退出 (0)" : $"异常退出 ({exitCode})";
            string status = exitCode == 0
                ? "游戏已正常退出（退出码 0）。"
                : !string.IsNullOrEmpty(recentCrashPath)
                    ? $"游戏异常退出（退出码 {exitCode}），已生成崩溃报告：{Path.GetFileName(recentCrashPath)}"
                    : $"游戏已退出，退出码：{exitCode}（可展开日志或点“打开最新日志”查看详情）。";

            UpdateRunningUiState(isRunning: false, badgeText: badge, statusText: status, isErrorBadge: exitCode != 0);

            if (exitCode != 0)
            {
                LogExpander.IsExpanded = true;
                if (WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                }
            }
        });
    }

    private string GetEffectiveGameDirectoryForLogs()
    {
        if (!string.IsNullOrWhiteSpace(_lastGameDirectory) && Directory.Exists(_lastGameDirectory))
        {
            return _lastGameDirectory;
        }

        string mcDir = McDirTextBox.Text.Trim();
        string? versionName = (VersionComboBox.SelectedItem as VersionSummary)?.Name;
        bool isolation = IsolationCheckBox.IsChecked == true;
        return ContentManagerService.GetGameDirectory(mcDir, versionName, isolation);
    }

    private static string? FindNewestCrashReport(string gameDirectory, TimeSpan? maxAge = null)
    {
        string crashDir = Path.Combine(gameDirectory, "crash-reports");
        if (!Directory.Exists(crashDir))
        {
            return null;
        }

        try
        {
            var newest = new DirectoryInfo(crashDir)
                .EnumerateFiles("*.txt")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (newest is null)
            {
                return null;
            }

            if (maxAge.HasValue && DateTime.UtcNow - newest.LastWriteTimeUtc > maxAge.Value)
            {
                return null;
            }

            return newest.FullName;
        }
        catch
        {
            return null;
        }
    }

    private void OpenLatestLogButton_Click(object sender, RoutedEventArgs e)
    {
        string gameDir = GetEffectiveGameDirectoryForLogs();
        if (string.IsNullOrWhiteSpace(gameDir))
        {
            MessageBox.Show(this, "请先选择有效的 .minecraft 目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string latestLog = Path.Combine(gameDir, "logs", "latest.log");
        string logsDir = Path.Combine(gameDir, "logs");

        try
        {
            if (File.Exists(latestLog))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = latestLog,
                    UseShellExecute = true
                });
            }
            else if (Directory.Exists(logsDir))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{logsDir}\"",
                    UseShellExecute = true
                });
            }
            else
            {
                MessageBox.Show(this, $"尚未找到日志文件：\n{latestLog}", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法打开日志：{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenCrashReportsButton_Click(object sender, RoutedEventArgs e)
    {
        string gameDir = GetEffectiveGameDirectoryForLogs();
        if (string.IsNullOrWhiteSpace(gameDir))
        {
            MessageBox.Show(this, "请先选择有效的 .minecraft 目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string crashDir = Path.Combine(gameDir, "crash-reports");
        string? newestCrash = FindNewestCrashReport(gameDir);

        try
        {
            if (!string.IsNullOrEmpty(newestCrash))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{newestCrash}\"",
                    UseShellExecute = true
                });
            }
            else if (Directory.Exists(crashDir))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{crashDir}\"",
                    UseShellExecute = true
                });
            }
            else
            {
                MessageBox.Show(this, $"当前游戏目录下暂无崩溃报告文件夹：\n{crashDir}", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法打开崩溃报告目录：{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UpdateRunningUiState(bool isRunning, string badgeText, string statusText, bool isErrorBadge = false)
    {
        LaunchButton.IsEnabled = !isRunning;
        LaunchDemoButton.IsEnabled = !isRunning;
        LaunchButton.Content = isRunning ? "游戏运行中..." : "启动游戏";
        KillButton.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;

        StatusBadgeText.Text = badgeText;
        BottomStatusText.Text = statusText;

        if (isRunning)
        {
            StatusBadge.Background = new SolidColorBrush(Color.FromRgb(20, 48, 32));
            StatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(22, 163, 74));
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(134, 239, 172));
        }
        else if (isErrorBadge)
        {
            StatusBadge.Background = new SolidColorBrush(Color.FromRgb(56, 20, 24));
            StatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(220, 38, 38));
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(252, 165, 165));
        }
        else
        {
            StatusBadge.Background = new SolidColorBrush(Color.FromRgb(31, 36, 46));
            StatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(44, 49, 60));
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(209, 213, 219));
        }
    }

    private void EnqueueLog(string line)
    {
        _pendingLogs.Enqueue(line);
    }

    private void LogFlushTimer_Tick(object? sender, EventArgs e)
    {
        if (_pendingLogs.IsEmpty)
        {
            return;
        }

        int dequeued = 0;
        while (dequeued < 500 && _pendingLogs.TryDequeue(out string? line))
        {
            _logRingBuffer.Enqueue(line);
            while (_logRingBuffer.Count > MaxLogLines)
            {
                _logRingBuffer.Dequeue();
            }
            dequeued++;
        }

        if (dequeued > 0)
        {
            var sb = new StringBuilder(_logRingBuffer.Count * 64);
            foreach (string item in _logRingBuffer)
            {
                sb.AppendLine(item);
            }

            LogTextBox.Text = sb.ToString();
            LogTextBox.ScrollToEnd();
            LogCountText.Text = $"（{_logRingBuffer.Count} 行）";
        }
    }

    private void ClearLogButton_Click(object sender, RoutedEventArgs e)
    {
        while (_pendingLogs.TryDequeue(out _)) { }
        _logRingBuffer.Clear();
        LogTextBox.Clear();
        LogCountText.Text = "（0 行）";
    }

    private void CopyLogButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!string.IsNullOrEmpty(LogTextBox.Text))
            {
                Clipboard.SetText(LogTextBox.Text);
                BottomStatusText.Text = "已复制日志到剪贴板。";
            }
        }
        catch
        {
            // Ignore clipboard lock
        }
    }

    private async void LogConsoleSendButton_Click(object sender, RoutedEventArgs e)
    {
        await ExecuteConsoleInputAsync();
    }

    private async void LogConsoleInputTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await ExecuteConsoleInputAsync();
            return;
        }

        if (e.Key == Key.Up && _consoleHistory.Count > 0)
        {
            e.Handled = true;
            if (_consoleHistoryIndex < 0)
            {
                _consoleHistoryIndex = _consoleHistory.Count - 1;
            }
            else if (_consoleHistoryIndex > 0)
            {
                _consoleHistoryIndex--;
            }

            LogConsoleInputTextBox.Text = _consoleHistory[_consoleHistoryIndex];
            LogConsoleInputTextBox.CaretIndex = LogConsoleInputTextBox.Text.Length;
            return;
        }

        if (e.Key == Key.Down && _consoleHistory.Count > 0)
        {
            e.Handled = true;
            if (_consoleHistoryIndex >= 0 && _consoleHistoryIndex < _consoleHistory.Count - 1)
            {
                _consoleHistoryIndex++;
                LogConsoleInputTextBox.Text = _consoleHistory[_consoleHistoryIndex];
                LogConsoleInputTextBox.CaretIndex = LogConsoleInputTextBox.Text.Length;
            }
            else
            {
                _consoleHistoryIndex = -1;
                LogConsoleInputTextBox.Clear();
            }
        }
    }

    private async Task ExecuteConsoleInputAsync()
    {
        string raw = (LogConsoleInputTextBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return;
        }

        LogConsoleInputTextBox.Clear();
        if (_consoleHistory.Count == 0 || !string.Equals(_consoleHistory[^1], raw, StringComparison.Ordinal))
        {
            _consoleHistory.Add(raw);
            if (_consoleHistory.Count > 50)
            {
                _consoleHistory.RemoveAt(0);
            }
        }
        _consoleHistoryIndex = -1;

        EnqueueLog($"> {raw}");

        string lower = raw.ToLowerInvariant();
        if (lower is "clear" or "cls")
        {
            ClearLogButton_Click(this, new RoutedEventArgs());
            return;
        }

        if (lower == "help")
        {
            EnqueueLog("[控制台] 内置指令：help（帮助） | status（当前状态） | uptime（运行时长） | stop（停止游戏） | restart（重启游戏） | clear / cls（清空日志）");
            EnqueueLog("[控制台] 游戏运行时输入任意其他文本将直接写入游戏进程标准输入（stdin）。");
            return;
        }

        if (lower == "status")
        {
            var ver = VersionComboBox.SelectedItem as VersionSummary;
            var java = JavaComboBox.SelectedItem as JavaInfo;
            string runState = _processRunner.IsRunning ? $"运行中 (PID {_processRunner.CurrentProcessId})" : "未运行";
            EnqueueLog($"[控制台] 状态：{runState} | 版本：{ver?.Name ?? "未选择"} | Java：{(java is not null ? $"Java {java.MajorVersion}" : "未选择")} | 内存：{(int)MemorySlider.Value} MB");
            return;
        }

        if (lower == "uptime")
        {
            string launcherUp = FormatDuration(DateTimeOffset.UtcNow - _launcherStartedAtUtc);
            var gameUp = _processRunner.Uptime;
            if (gameUp.HasValue)
            {
                EnqueueLog($"[控制台] 游戏已运行：{FormatDuration(gameUp.Value)}（PID {_processRunner.CurrentProcessId}） | 启动器已运行：{launcherUp}");
            }
            else
            {
                EnqueueLog($"[控制台] 游戏当前未运行 | 启动器已运行：{launcherUp}");
            }
            return;
        }

        if (lower == "stop")
        {
            if (_processRunner.TryKill())
            {
                EnqueueLog("[控制台] 已请求停止游戏进程。");
            }
            else
            {
                EnqueueLog("[控制台] 当前没有正在运行的游戏进程。");
            }
            return;
        }

        if (lower == "restart")
        {
            if (_isLaunching)
            {
                EnqueueLog("[控制台] 游戏正在启动中，请稍后再试。");
                return;
            }

            if (_processRunner.IsRunning)
            {
                EnqueueLog("[控制台] 正在停止当前游戏进程以准备重启...");
                _processRunner.TryKill();

                for (int i = 0; i < 50 && _processRunner.IsRunning; i++)
                {
                    await Task.Delay(100);
                }

                if (_processRunner.IsRunning)
                {
                    EnqueueLog("[控制台] 等待旧进程退出超时，已取消自动重启。");
                    return;
                }

                EnqueueLog("[控制台] 旧进程已退出，正在重新启动...");
                await LaunchGameAsync(demoMode: _lastLaunchWasDemo);
            }
            else
            {
                EnqueueLog("[控制台] 当前未在运行，直接启动当前选中版本...");
                await LaunchGameAsync(demoMode: false);
            }
            return;
        }

        if (!_processRunner.IsRunning)
        {
            EnqueueLog("[控制台] 游戏当前未在运行，无法发送到进程 stdin（输入 help 查看内置指令）。");
            return;
        }

        bool sent = await _processRunner.TrySendInputAsync(raw);
        if (!sent)
        {
            EnqueueLog("[控制台] 写入进程标准输入失败，进程可能已退出。");
        }
    }

    private static string FormatDuration(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            span = TimeSpan.Zero;
        }

        return span.TotalDays >= 1
            ? $"{(int)span.TotalDays}天 {span.Hours:D2}:{span.Minutes:D2}:{span.Seconds:D2}"
            : $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}";
    }

    #region Content Manager (Mods / Resource Packs / Shader Packs)

    private void SetActiveNav(int tabIndex)
    {
        LaunchViewPanel.Visibility = tabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        ContentViewPanel.Visibility = tabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        ModDexViewPanel.Visibility = tabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

        var activeBg = new SolidColorBrush(Color.FromRgb(22, 163, 74));
        var inactiveBg = Brushes.Transparent;
        var activeFg = Brushes.White;
        var inactiveFg = new SolidColorBrush(Color.FromRgb(156, 163, 175));

        void StyleNav(Button btn, bool active)
        {
            btn.Background = active ? activeBg : inactiveBg;
            btn.Foreground = active ? activeFg : inactiveFg;
        }

        StyleNav(NavLaunchButton, tabIndex == 0);
        StyleNav(NavContentButton, tabIndex == 1);
        StyleNav(NavModDexButton, tabIndex == 2);
    }

    private void UpdateCategoryButtonStyles()
    {
        var activeBg = new SolidColorBrush(Color.FromRgb(22, 163, 74));
        var inactiveBg = Brushes.Transparent;
        var activeFg = Brushes.White;
        var inactiveFg = new SolidColorBrush(Color.FromRgb(156, 163, 175));

        void StyleBtn(Button btn, bool active)
        {
            btn.Background = active ? activeBg : inactiveBg;
            btn.Foreground = active ? activeFg : inactiveFg;
        }

        StyleBtn(CatModsButton, _activeCategory == ContentCategory.Mods);
        StyleBtn(CatResourcePacksButton, _activeCategory == ContentCategory.ResourcePacks);
        StyleBtn(CatShaderPacksButton, _activeCategory == ContentCategory.ShaderPacks);
    }

    private void UpdateContentStatusFilterStyles()
    {
        var activeBg = new SolidColorBrush(Color.FromRgb(37, 42, 52));
        var inactiveBg = Brushes.Transparent;
        var activeFg = Brushes.White;
        var inactiveFg = new SolidColorBrush(Color.FromRgb(156, 163, 175));

        void StyleBtn(Button btn, bool active)
        {
            btn.Background = active ? activeBg : inactiveBg;
            btn.Foreground = active ? activeFg : inactiveFg;
        }

        StyleBtn(ContentFilterAllButton, _contentStatusFilter == 0);
        StyleBtn(ContentFilterEnabledButton, _contentStatusFilter == 1);
        StyleBtn(ContentFilterDisabledButton, _contentStatusFilter == 2);
    }

    private void ContentFilterAllButton_Click(object sender, RoutedEventArgs e)
    {
        _contentStatusFilter = 0;
        UpdateContentStatusFilterStyles();
        ApplyContentFilter();
    }

    private void ContentFilterEnabledButton_Click(object sender, RoutedEventArgs e)
    {
        _contentStatusFilter = 1;
        UpdateContentStatusFilterStyles();
        ApplyContentFilter();
    }

    private void ContentFilterDisabledButton_Click(object sender, RoutedEventArgs e)
    {
        _contentStatusFilter = 2;
        UpdateContentStatusFilterStyles();
        ApplyContentFilter();
    }

    private async void NavLaunchButton_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(0);
        await Task.CompletedTask;
    }

    private async void NavContentButton_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(1);
        await RefreshContentAsync();
    }

    private async void NavModDexButton_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(2);
        var activeVersion = VersionComboBox.SelectedItem as VersionSummary;
        bool versionChanged = activeVersion is not null &&
                              !string.Equals(_lastSyncedVersionName, activeVersion.Name, StringComparison.OrdinalIgnoreCase);

        if (!_modDexHasLoadedOnce || versionChanged)
        {
            SyncModDexFiltersToActiveVersion();
            _modDexHasLoadedOnce = true;
            UpdateModDexTargetBanner();
            await SearchModDexAsync(page: 1);
            return;
        }

        UpdateModDexTargetBanner();
    }

    private async void CatModsButton_Click(object sender, RoutedEventArgs e)
    {
        _activeCategory = ContentCategory.Mods;
        UpdateCategoryButtonStyles();
        await RefreshContentAsync();
    }

    private async void CatResourcePacksButton_Click(object sender, RoutedEventArgs e)
    {
        _activeCategory = ContentCategory.ResourcePacks;
        UpdateCategoryButtonStyles();
        await RefreshContentAsync();
    }

    private async void CatShaderPacksButton_Click(object sender, RoutedEventArgs e)
    {
        _activeCategory = ContentCategory.ShaderPacks;
        UpdateCategoryButtonStyles();
        await RefreshContentAsync();
    }

    private async void RefreshContentButton_Click(object sender, RoutedEventArgs e)
    {
        await RefreshContentAsync();
    }

    private void ContentSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyContentFilter();
    }

    private (string McDir, string? VersionName, bool Isolation, string CategoryDir) GetCurrentContentContext()
    {
        string mcDir = McDirTextBox.Text.Trim();
        string? versionName = (VersionComboBox.SelectedItem as VersionSummary)?.Name;
        bool isolation = IsolationCheckBox.IsChecked == true;
        string categoryDir = ContentManagerService.GetCategoryDirectory(mcDir, versionName, isolation, _activeCategory);
        return (mcDir, versionName, isolation, categoryDir);
    }

    private async Task RefreshContentAsync()
    {
        _modUpdateCheckCts?.Cancel();
        _ignoredUpdateItems.Clear();
        IgnoredUpdatesBorder.Visibility = Visibility.Collapsed;

        var (mcDir, versionName, isolation, categoryDir) = GetCurrentContentContext();
        string subDir = ContentManagerService.GetCategorySubfolderName(_activeCategory);

        if (string.IsNullOrWhiteSpace(categoryDir))
        {
            ContentTargetPathText.Text = "未选择 .minecraft 目录";
            ContentTargetBadge.ToolTip = "请先在“启动游戏”页选择有效的 .minecraft 目录";
        }
        else
        {
            ContentTargetPathText.Text = isolation && !string.IsNullOrWhiteSpace(versionName)
                ? $"目录：{versionName} / {subDir}"
                : $"目录：{subDir}";
            ContentTargetBadge.ToolTip = categoryDir;
        }

        if (string.IsNullOrWhiteSpace(mcDir) || !Directory.Exists(mcDir))
        {
            _currentCategoryItems = [];
            CatModsButton.Content = "Mod (0)";
            CatResourcePacksButton.Content = "资源包 (0)";
            CatShaderPacksButton.Content = "光影包 (0)";
            ApplyContentFilter();
            return;
        }

        ContentStatsText.Text = "正在扫描目录...";

        string modsDir = ContentManagerService.GetCategoryDirectory(mcDir, versionName, isolation, ContentCategory.Mods);
        string rpDir = ContentManagerService.GetCategoryDirectory(mcDir, versionName, isolation, ContentCategory.ResourcePacks);
        string spDir = ContentManagerService.GetCategoryDirectory(mcDir, versionName, isolation, ContentCategory.ShaderPacks);
        var activeCat = _activeCategory;

        var scanResult = await Task.Run(() =>
        {
            var mods = _contentManager.Scan(modsDir, ContentCategory.Mods);
            var rps = _contentManager.Scan(rpDir, ContentCategory.ResourcePacks);
            var sps = _contentManager.Scan(spDir, ContentCategory.ShaderPacks);
            var activeList = activeCat switch
            {
                ContentCategory.Mods => mods,
                ContentCategory.ResourcePacks => rps,
                ContentCategory.ShaderPacks => sps,
                _ => mods
            };
            return (mods.Count, rps.Count, sps.Count, activeList);
        });

        CatModsButton.Content = $"Mod ({scanResult.Item1})";
        CatResourcePacksButton.Content = $"资源包 ({scanResult.Item2})";
        CatShaderPacksButton.Content = $"光影包 ({scanResult.Item3})";
        _currentCategoryItems = scanResult.activeList;
        ApplyContentFilter();

        if (activeCat == ContentCategory.Mods && _currentCategoryItems.Count > 0)
        {
            _ = CheckLocalModUpdatesAsync(_currentCategoryItems);
        }
    }

    private async Task CheckLocalModUpdatesAsync(List<ContentItem> modItems)
    {
        var activeVersion = VersionComboBox.SelectedItem as VersionSummary;
        if (activeVersion is null ||
            string.IsNullOrWhiteSpace(activeVersion.GameVersion) ||
            string.IsNullOrWhiteSpace(activeVersion.ModLoader))
        {
            return;
        }

        _modUpdateCheckCts?.Cancel();
        _modUpdateCheckCts = new CancellationTokenSource();
        var ct = _modUpdateCheckCts.Token;

        try
        {
            var updates = await _modDexClient.CheckModUpdatesAsync(
                modItems,
                activeVersion.GameVersion,
                activeVersion.ModLoader,
                ct);

            if (ct.IsCancellationRequested || _activeCategory != ContentCategory.Mods || !ReferenceEquals(_currentCategoryItems, modItems))
            {
                return;
            }

            foreach (var item in modItems)
            {
                if (updates.TryGetValue(item, out var updateInfo))
                {
                    item.AvailableUpdate = updateInfo;
                    item.IsUpdateIgnored = IsUpdateIgnoredInConfig(updateInfo.IgnoreKey);
                }
                else
                {
                    item.AvailableUpdate = null;
                    item.IsUpdateIgnored = false;
                }
            }

            RefreshIgnoredUpdatesPanel();
            UpdateContentStatsText();
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            // Silently ignore offline/network errors during optional background update checks
        }
    }

    private bool IsUpdateIgnoredInConfig(string ignoreKey) =>
        _config.IgnoredModUpdates.Any(k => string.Equals(k, ignoreKey, StringComparison.OrdinalIgnoreCase));

    private void RefreshIgnoredUpdatesPanel()
    {
        _ignoredUpdateItems.Clear();

        if (_activeCategory == ContentCategory.Mods)
        {
            foreach (var item in _currentCategoryItems.Where(i => i.HasIgnoredUpdate))
            {
                _ignoredUpdateItems.Add(item);
            }
        }

        IgnoredUpdatesCountText.Text = _ignoredUpdateItems.Count.ToString();
        IgnoredUpdatesBorder.Visibility = _ignoredUpdateItems.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateContentStatsText()
    {
        string keyword = ContentSearchTextBox?.Text?.Trim() ?? string.Empty;
        int total = _currentCategoryItems.Count;
        int enabledCount = _currentCategoryItems.Count(i => i.IsEnabled);
        int disabledCount = total - enabledCount;
        int pendingUpdates = _activeCategory == ContentCategory.Mods
            ? _currentCategoryItems.Count(i => i.HasPendingUpdate)
            : 0;

        string updateSuffix = pendingUpdates > 0 ? $" · 可更新 {pendingUpdates} 项" : string.Empty;
        ContentStatsText.Text = string.IsNullOrEmpty(keyword) && _contentStatusFilter == 0
            ? $"共 {total} 项 · 已启用 {enabledCount} / 已禁用 {disabledCount}{updateSuffix}"
            : $"当前显示 {_filteredContentItems.Count} / {total} 项{updateSuffix}";
    }

    private async void ContentItemUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not ContentItem item || item.AvailableUpdate is null)
        {
            return;
        }

        if (_isUpdatingLocalMod)
        {
            MessageBox.Show(this, "当前正在更新另一个 Mod，请稍候完成后再试。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var update = item.AvailableUpdate;
        _isUpdatingLocalMod = true;
        btn.IsEnabled = false;
        object originalContent = btn.Content;
        btn.Content = "更新中...";
        ContentUpdateProgressBar.Value = 0;
        ContentUpdateProgressBar.Visibility = Visibility.Visible;
        BottomStatusText.Text = $"正在更新 {item.DisplayName} → {update.VersionBadge}...";

        var progress = new Progress<double>(ratio =>
        {
            ContentUpdateProgressBar.Value = ratio * 100.0;
            BottomStatusText.Text = $"正在更新 {item.DisplayName}（{ratio * 100.0:F0}%）...";
        });

        try
        {
            string savedPath = await _modDexClient.InstallModUpdateAsync(item, update, progress);

            // Clean up ignore entry if user updated from the ignored dropdown
            _config.IgnoredModUpdates.RemoveAll(k => string.Equals(k, update.IgnoreKey, StringComparison.OrdinalIgnoreCase));
            SaveCurrentConfig();

            BottomStatusText.Text = $"已更新 {item.DisplayName} 至 {update.VersionBadge}（已校验 SHA-1）";
            EnqueueLog($"[Mod更新] {item.DisplayName} 已更新：{savedPath}");
            await RefreshContentAsync();
        }
        catch (Exception ex)
        {
            btn.Content = originalContent;
            BottomStatusText.Text = $"更新失败：{ex.Message}";
            MessageBox.Show(this, $"更新 {item.DisplayName} 失败：\n{ex.Message}", "更新失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _isUpdatingLocalMod = false;
            btn.IsEnabled = true;
            ContentUpdateProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void ContentItemIgnoreUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not ContentItem item || item.AvailableUpdate is null)
        {
            return;
        }

        string key = item.AvailableUpdate.IgnoreKey;
        if (!IsUpdateIgnoredInConfig(key))
        {
            _config.IgnoredModUpdates.Add(key);
            SaveCurrentConfig();
        }

        item.IsUpdateIgnored = true;
        RefreshIgnoredUpdatesPanel();
        UpdateContentStatsText();
        BottomStatusText.Text = $"已忽略 {item.DisplayName} 的更新（{item.AvailableUpdate.VersionBadge}），可在底部下拉框恢复。";
    }

    private void ContentItemUnignoreUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not ContentItem item || item.AvailableUpdate is null)
        {
            return;
        }

        string key = item.AvailableUpdate.IgnoreKey;
        _config.IgnoredModUpdates.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        SaveCurrentConfig();

        item.IsUpdateIgnored = false;
        RefreshIgnoredUpdatesPanel();
        UpdateContentStatsText();
        BottomStatusText.Text = $"已恢复 {item.DisplayName} 的更新提示。";
    }

    private void ApplyContentFilter()
    {
        string keyword = ContentSearchTextBox?.Text?.Trim() ?? string.Empty;
        _filteredContentItems.Clear();

        IEnumerable<ContentItem> filtered = _currentCategoryItems;
        if (_contentStatusFilter == 1)
        {
            filtered = filtered.Where(item => item.IsEnabled);
        }
        else if (_contentStatusFilter == 2)
        {
            filtered = filtered.Where(item => !item.IsEnabled);
        }

        if (!string.IsNullOrEmpty(keyword))
        {
            filtered = filtered.Where(item =>
                item.DisplayName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                item.FileName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                item.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                item.LoaderTag.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var item in filtered)
        {
            _filteredContentItems.Add(item);
        }

        int total = _currentCategoryItems.Count;
        int enabledCount = _currentCategoryItems.Count(i => i.IsEnabled);
        int disabledCount = total - enabledCount;
        string extHint = ContentManagerService.GetExpectedExtension(_activeCategory);

        ContentFilterAllButton.Content = $"全部 ({total})";
        ContentFilterEnabledButton.Content = $"已启用 ({enabledCount})";
        ContentFilterDisabledButton.Content = $"已禁用 ({disabledCount})";

        ContentEnableAllButton.IsEnabled = _currentCategoryItems.Any(i => i.CanToggle && !i.IsEnabled);
        ContentDisableAllButton.IsEnabled = _currentCategoryItems.Any(i => i.CanToggle && i.IsEnabled);

        ContentDragHintText.Text = $"支持直接拖入 {extHint} 文件添加";
        UpdateContentStatsText();

        if (_filteredContentItems.Count == 0)
        {
            ContentEmptyPanel.Visibility = Visibility.Visible;
            if (total == 0)
            {
                string catLabel = _activeCategory switch
                {
                    ContentCategory.Mods => "Mod",
                    ContentCategory.ResourcePacks => "资源包",
                    ContentCategory.ShaderPacks => "光影包",
                    _ => "文件"
                };
                ContentEmptyText.Text = $"当前目录下还没有任何{catLabel}";
                ContentEmptySubText.Text = $"可直接拖入 {extHint} 文件、点击“+ 添加”，或前往在线下载一键获取";
                ContentGoOnlineButton.Visibility = Visibility.Visible;
            }
            else
            {
                ContentEmptyText.Text = "没有匹配当前筛选条件的项";
                ContentEmptySubText.Text = "可尝试清空搜索词或切换“全部 / 已启用 / 已禁用”状态筛选";
                ContentGoOnlineButton.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            ContentEmptyPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void ContentItemLocate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not ContentItem item)
        {
            return;
        }

        try
        {
            if (File.Exists(item.FullPath) || Directory.Exists(item.FullPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{item.FullPath}\"",
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法定位文件：{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void ContentEnableAllButton_Click(object sender, RoutedEventArgs e)
    {
        await BatchToggleCurrentCategoryAsync(enable: true);
    }

    private async void ContentDisableAllButton_Click(object sender, RoutedEventArgs e)
    {
        await BatchToggleCurrentCategoryAsync(enable: false);
    }

    private async Task BatchToggleCurrentCategoryAsync(bool enable)
    {
        var targets = _currentCategoryItems
            .Where(i => i.CanToggle && i.IsEnabled != enable)
            .ToList();
        if (targets.Count == 0)
        {
            return;
        }

        string action = enable ? "启用" : "禁用";
        if (targets.Count >= 5)
        {
            var confirm = MessageBox.Show(
                this,
                $"确定一键{action}当前分类下的全部 {targets.Count} 个项目吗？",
                $"批量{action}",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }
        }

        int succeeded = 0;
        var errors = new List<string>();
        foreach (var item in targets)
        {
            try
            {
                _contentManager.SetEnabled(item, enable);
                succeeded++;
            }
            catch (Exception ex)
            {
                errors.Add($"{item.DisplayName}：{ex.Message}");
            }
        }

        BottomStatusText.Text = errors.Count == 0
            ? $"已批量{action} {succeeded} 项。"
            : $"已{action} {succeeded} 项，{errors.Count} 项失败。";

        if (errors.Count > 0)
        {
            MessageBox.Show(
                this,
                $"部分项目{action}失败：\n\n" + string.Join(Environment.NewLine, errors.Take(8)),
                "批量操作提示",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        await RefreshContentAsync();
    }

    private async void ContentGoOnlineButton_Click(object sender, RoutedEventArgs e)
    {
        _activeOnlineType = _activeCategory switch
        {
            ContentCategory.ResourcePacks => OnlineContentType.ResourcePack,
            ContentCategory.ShaderPacks => OnlineContentType.ShaderPack,
            _ => OnlineContentType.Mod
        };
        UpdateOnlineCategoryUi();
        SetActiveNav(2);

        var activeVersion = VersionComboBox.SelectedItem as VersionSummary;
        bool versionChanged = activeVersion is not null &&
                              !string.Equals(_lastSyncedVersionName, activeVersion.Name, StringComparison.OrdinalIgnoreCase);
        if (!_modDexHasLoadedOnce || versionChanged)
        {
            SyncModDexFiltersToActiveVersion();
            _modDexHasLoadedOnce = true;
        }

        UpdateModDexTargetBanner();
        await SearchModDexAsync(page: 1);
    }

    private async void ContentItemToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb || cb.DataContext is not ContentItem item)
        {
            return;
        }

        bool desired = !item.IsEnabled;
        try
        {
            _contentManager.SetEnabled(item, desired);
            BottomStatusText.Text = desired
                ? $"已启用：{item.DisplayName}"
                : $"已禁用：{item.DisplayName}";
            await RefreshContentAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "操作失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            await RefreshContentAsync();
        }
    }

    private async void ContentItemDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not ContentItem item)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"确定永久删除以下文件吗？\n\n{item.DisplayName}\n（{item.FileName}）",
            "确认删除",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _contentManager.Delete(item);
            BottomStatusText.Text = $"已删除：{item.FileName}";
            await RefreshContentAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "删除失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void AddContentFilesButton_Click(object sender, RoutedEventArgs e)
    {
        var (_, _, _, categoryDir) = GetCurrentContentContext();
        if (string.IsNullOrWhiteSpace(categoryDir))
        {
            MessageBox.Show(this, "请先选择有效的 .minecraft 目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string ext = ContentManagerService.GetExpectedExtension(_activeCategory);
        string title = _activeCategory switch
        {
            ContentCategory.Mods => "选择要添加的 Mod (.jar)",
            ContentCategory.ResourcePacks => "选择要添加的资源包 (.zip)",
            ContentCategory.ShaderPacks => "选择要添加的光影包 (.zip)",
            _ => "选择文件"
        };

        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = $"支持的文件 (*{ext};*{ext}.disabled)|*{ext};*{ext}.disabled|所有文件 (*.*)|*.*",
            Multiselect = true,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true && dialog.FileNames.Length > 0)
        {
            await ImportContentFilesAsync(dialog.FileNames, categoryDir);
        }
    }

    private void ContentList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void ContentList_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
        {
            return;
        }

        var (_, _, _, categoryDir) = GetCurrentContentContext();
        if (string.IsNullOrWhiteSpace(categoryDir))
        {
            MessageBox.Show(this, "请先选择有效的 .minecraft 目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        await ImportContentFilesAsync(files, categoryDir);
    }

    private async Task ImportContentFilesAsync(IEnumerable<string> files, string categoryDir)
    {
        try
        {
            var res = await Task.Run(() => _contentManager.ImportFiles(files, categoryDir, _activeCategory));
            BottomStatusText.Text = res.SkippedMessages.Count == 0
                ? $"已添加 {res.ImportedCount} 个文件。"
                : $"已添加 {res.ImportedCount} 个文件，跳过 {res.SkippedMessages.Count} 个。";

            if (res.SkippedMessages.Count > 0)
            {
                MessageBox.Show(
                    this,
                    $"成功添加 {res.ImportedCount} 个文件。\n\n以下文件已跳过：\n" + string.Join(Environment.NewLine, res.SkippedMessages.Take(10)),
                    "导入提示",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            await RefreshContentAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "导入失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenContentFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var (_, _, _, categoryDir) = GetCurrentContentContext();
        if (string.IsNullOrWhiteSpace(categoryDir))
        {
            MessageBox.Show(this, "请先选择有效的 .minecraft 目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(categoryDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{categoryDir}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法打开文件夹：{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    #endregion

    #region Online Browser & Downloader (ModDex API v2 + Modrinth API v2)

    private string GetCurrentOnlineTargetDirectory()
    {
        string mcDir = McDirTextBox.Text.Trim();
        string? versionName = (VersionComboBox.SelectedItem as VersionSummary)?.Name;
        bool isolation = IsolationCheckBox.IsChecked == true;
        string gameDir = ContentManagerService.GetGameDirectory(mcDir, versionName, isolation);
        if (string.IsNullOrWhiteSpace(gameDir))
        {
            return string.Empty;
        }

        return Path.Combine(gameDir, ModDexClient.GetTargetSubfolderName(_activeOnlineType));
    }

    private void UpdateOnlineCategoryUi()
    {
        _isUpdatingOnlineUi = true;
        try
        {
            var activeBg = new SolidColorBrush(Color.FromRgb(22, 163, 74));
            var inactiveBg = Brushes.Transparent;
            var activeFg = Brushes.White;
            var inactiveFg = new SolidColorBrush(Color.FromRgb(156, 163, 175));

            void StyleBtn(Button btn, bool active)
            {
                btn.Background = active ? activeBg : inactiveBg;
                btn.Foreground = active ? activeFg : inactiveFg;
            }

            StyleBtn(OnlineCatModButton, _activeOnlineType == OnlineContentType.Mod);
            StyleBtn(OnlineCatResourcePackButton, _activeOnlineType == OnlineContentType.ResourcePack);
            StyleBtn(OnlineCatShaderPackButton, _activeOnlineType == OnlineContentType.ShaderPack);

            // Update loader ComboBox options according to active content category
            ModDexLoaderComboBox.Items.Clear();
            if (_activeOnlineType == OnlineContentType.ResourcePack)
            {
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "无需加载器", Tag = "all", IsSelected = true });
                ModDexLoaderComboBox.IsEnabled = false;
            }
            else if (_activeOnlineType == OnlineContentType.ShaderPack)
            {
                ModDexLoaderComboBox.IsEnabled = true;
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "全部光影", Tag = "all", IsSelected = true });
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "Iris", Tag = "iris" });
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "OptiFine", Tag = "optifine" });
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "Canvas", Tag = "canvas" });
            }
            else
            {
                ModDexLoaderComboBox.IsEnabled = true;
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "全部加载器", Tag = "all", IsSelected = true });
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "Fabric", Tag = "fabric" });
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "NeoForge", Tag = "neoforge" });
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "Forge", Tag = "forge" });
                ModDexLoaderComboBox.Items.Add(new ComboBoxItem { Content = "Quilt", Tag = "quilt" });
            }

            ModDexLoaderComboBox.SelectedIndex = 0;
            if (_activeOnlineType == OnlineContentType.Mod)
            {
                var activeVersion = VersionComboBox?.SelectedItem as VersionSummary;
                if (!string.IsNullOrWhiteSpace(activeVersion?.ModLoader))
                {
                    SelectModDexLoaderByTag(activeVersion.ModLoader);
                }
            }

            ModDexSearchPlaceholder.Text = _activeOnlineType switch
            {
                OnlineContentType.Mod => "支持中英文搜索，如 钠 / 机械动力 / sodium...（留空看热门）",
                OnlineContentType.ResourcePack => "支持中英文搜索，如 鲜活动画 / 发光矿石 / faithful...（留空看热门）",
                OnlineContentType.ShaderPack => "支持中英文搜索，如 补全光影 / 极光 / bsl...（留空看热门）",
                _ => "支持中英文关键词搜索（留空看热门）"
            };

            ModDexComplianceHintText.Text = _activeOnlineType switch
            {
                OnlineContentType.Mod => "聚合源：Modrinth 极速直连 + ModDex 后台补充 · SHA-1 校验直链",
                OnlineContentType.ResourcePack => "数据源：Modrinth 官方 API v2 · 下载至 resourcepacks 并校验 SHA-1",
                OnlineContentType.ShaderPack => "数据源：Modrinth 官方 API v2 · 下载至 shaderpacks 并校验 SHA-1",
                _ => "数据源：Modrinth API v2 · ModDex API v2"
            };

            UpdateModDexTargetBanner();
        }
        finally
        {
            _isUpdatingOnlineUi = false;
        }
    }

    private async void ModDexFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingOnlineUi || _isInitializing || !_modDexHasLoadedOnce)
        {
            return;
        }

        if (ModDexViewPanel.Visibility == Visibility.Visible)
        {
            await SearchModDexAsync(page: 1);
        }
    }

    private async void OnlineCatModButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeOnlineType == OnlineContentType.Mod) return;
        _activeOnlineType = OnlineContentType.Mod;
        UpdateOnlineCategoryUi();
        await SearchModDexAsync(page: 1);
    }

    private async void OnlineCatResourcePackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeOnlineType == OnlineContentType.ResourcePack) return;
        _activeOnlineType = OnlineContentType.ResourcePack;
        UpdateOnlineCategoryUi();
        await SearchModDexAsync(page: 1);
    }

    private async void OnlineCatShaderPackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeOnlineType == OnlineContentType.ShaderPack) return;
        _activeOnlineType = OnlineContentType.ShaderPack;
        UpdateOnlineCategoryUi();
        await SearchModDexAsync(page: 1);
    }

    private void UpdateModDexTargetBanner()
    {
        string targetDir = GetCurrentOnlineTargetDirectory();
        var activeVersion = VersionComboBox.SelectedItem as VersionSummary;
        string? versionName = activeVersion?.Name;
        bool isolation = IsolationCheckBox.IsChecked == true;
        string subDir = ModDexClient.GetTargetSubfolderName(_activeOnlineType);

        if (string.IsNullOrWhiteSpace(targetDir))
        {
            ModDexTargetPathText.Text = "未选择 .minecraft 目录";
            ModDexTargetBadge.ToolTip = "请先在“启动游戏”页选择有效的 .minecraft 目录";
        }
        else
        {
            ModDexTargetPathText.Text = isolation && !string.IsNullOrWhiteSpace(versionName)
                ? $"保存至：{versionName} / {subDir}"
                : $"保存至：{subDir}";
            ModDexTargetBadge.ToolTip = targetDir;
        }

        UpdateModDexMatchButtonUi();
    }

    private void SelectModDexLoaderByTag(string? loaderTag)
    {
        string target = string.IsNullOrWhiteSpace(loaderTag) ? "all" : loaderTag.Trim();
        for (int i = 0; i < ModDexLoaderComboBox.Items.Count; i++)
        {
            if (ModDexLoaderComboBox.Items[i] is ComboBoxItem item &&
                string.Equals(item.Tag as string, target, StringComparison.OrdinalIgnoreCase))
            {
                ModDexLoaderComboBox.SelectedIndex = i;
                return;
            }
        }

        if (ModDexLoaderComboBox.Items.Count > 0)
        {
            ModDexLoaderComboBox.SelectedIndex = 0;
        }
    }

    private void SyncModDexFiltersToActiveVersion()
    {
        var activeVersion = VersionComboBox.SelectedItem as VersionSummary;
        if (activeVersion is null)
        {
            return;
        }

        _lastSyncedVersionName = activeVersion.Name;
        _isUpdatingOnlineUi = true;
        try
        {
            if (!string.IsNullOrWhiteSpace(activeVersion.GameVersion))
            {
                ModDexMcVersionTextBox.Text = activeVersion.GameVersion;
            }

            if (_activeOnlineType == OnlineContentType.Mod)
            {
                SelectModDexLoaderByTag(activeVersion.ModLoader);
            }
        }
        finally
        {
            _isUpdatingOnlineUi = false;
        }

        UpdateModDexMatchButtonUi();
    }

    private void UpdateModDexMatchButtonUi()
    {
        if (ModDexMatchCurrentButton is null)
        {
            return;
        }

        var activeVersion = VersionComboBox?.SelectedItem as VersionSummary;
        string label = activeVersion?.SmartMatchLabel ?? string.Empty;
        if (string.IsNullOrWhiteSpace(label))
        {
            ModDexMatchCurrentButton.Visibility = Visibility.Collapsed;
            return;
        }

        ModDexMatchCurrentButton.Visibility = Visibility.Visible;

        string currentMc = ModDexMcVersionTextBox?.Text?.Trim() ?? string.Empty;
        string currentLoader = GetSelectedModDexLoader() ?? "all";
        bool mcMatches = string.IsNullOrWhiteSpace(activeVersion!.GameVersion) ||
                         string.Equals(currentMc, activeVersion.GameVersion, StringComparison.OrdinalIgnoreCase);
        bool loaderMatches = _activeOnlineType != OnlineContentType.Mod ||
                             string.IsNullOrWhiteSpace(activeVersion.ModLoader) ||
                             string.Equals(currentLoader, activeVersion.ModLoader, StringComparison.OrdinalIgnoreCase);

        if (mcMatches && loaderMatches)
        {
            ModDexMatchCurrentButton.Content = $"✓ 已适配 {label}";
            ModDexMatchCurrentButton.Background = new SolidColorBrush(Color.FromRgb(20, 48, 32));
            ModDexMatchCurrentButton.BorderBrush = new SolidColorBrush(Color.FromRgb(34, 134, 72));
            ModDexMatchCurrentButton.Foreground = new SolidColorBrush(Color.FromRgb(134, 239, 172));
        }
        else
        {
            ModDexMatchCurrentButton.Content = $"✦ 适配 {label}";
            ModDexMatchCurrentButton.Background = new SolidColorBrush(Color.FromRgb(37, 42, 52));
            ModDexMatchCurrentButton.BorderBrush = new SolidColorBrush(Color.FromRgb(52, 59, 72));
            ModDexMatchCurrentButton.Foreground = new SolidColorBrush(Color.FromRgb(229, 231, 235));
        }
    }

    private async void ModDexMatchCurrentButton_Click(object sender, RoutedEventArgs e)
    {
        SyncModDexFiltersToActiveVersion();
        await SearchModDexAsync(page: 1);
    }

    private string? GetSelectedModDexLoader() =>
        (ModDexLoaderComboBox.SelectedItem as ComboBoxItem)?.Tag as string;

    private string? GetSelectedModDexSort() =>
        (ModDexSortComboBox.SelectedItem as ComboBoxItem)?.Tag as string;

    private async void ModDexSearchButton_Click(object sender, RoutedEventArgs e)
    {
        await SearchModDexAsync(page: 1);
    }

    private async void ModDexSearchTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await SearchModDexAsync(page: 1);
        }
    }

    private async void ModDexPrevPageButton_Click(object sender, RoutedEventArgs e)
    {
        if (_modDexCurrentPage > 1)
        {
            await SearchModDexAsync(_modDexCurrentPage - 1);
        }
    }

    private async void ModDexNextPageButton_Click(object sender, RoutedEventArgs e)
    {
        if (_modDexCurrentPage < _modDexLastPage)
        {
            await SearchModDexAsync(_modDexCurrentPage + 1);
        }
    }

    private void ClearOnlineResultsForLoading(string statusMessage)
    {
        _modDexFilesCts?.Cancel();
        _selectedModDexProject = null;
        _modDexProjects.Clear();
        _modDexFiles.Clear();
        ModDexResultsStatusText.Text = statusMessage;
        ModDexSelectedIconBorder.Visibility = Visibility.Collapsed;
        ModDexSelectedIconImage.Source = null;
        ModDexSelectedTitleText.Text = "正在加载列表...";
        ModDexSelectedSummaryText.Text = "加载完成后将自动展示适配当前版本的下载项";
        ModDexFilesStatusText.Text = string.Empty;
        ModDexOpenWebButton.Visibility = Visibility.Collapsed;
    }

    private void AttachChineseNames(IEnumerable<ModDexProject> projects)
    {
        foreach (var p in projects)
        {
            p.ChineseName ??= _zhDict.LookupChineseName(p.Slug, p.Name);
        }
    }

    private async Task SearchModDexAsync(int page)
    {
        UpdateModDexTargetBanner();

        _modDexSearchCts?.Cancel();
        _modDexSearchCts = new CancellationTokenSource();
        var ct = _modDexSearchCts.Token;

        var activeType = _activeOnlineType;
        string rawQuery = ModDexSearchTextBox.Text.Trim();
        var translation = _zhDict.TranslateQueryToEnglish(rawQuery);
        string effectiveQuery = translation.EffectiveQuery;

        string catName = activeType switch
        {
            OnlineContentType.ResourcePack => "资源包",
            OnlineContentType.ShaderPack => "光影包",
            _ => "Mod"
        };

        string loadingText = string.IsNullOrEmpty(rawQuery)
            ? $"正在加载热门{catName}..."
            : translation.WasTranslated
                ? $"正在搜索 “{rawQuery}”（已映射为 {effectiveQuery}）..."
                : $"正在搜索 “{rawQuery}”...";

        // Instantly clear stale list & right-hand detail panel to prevent cross-category residue
        ClearOnlineResultsForLoading(loadingText);

        ModDexSearchButton.IsEnabled = false;
        ModDexPrevPageButton.IsEnabled = false;
        ModDexNextPageButton.IsEnabled = false;

        try
        {
            string? loader = GetSelectedModDexLoader();
            string mcVer = ModDexMcVersionTextBox.Text.Trim();
            string? sort = GetSelectedModDexSort();
            string? effectiveMcVer = string.IsNullOrEmpty(mcVer) ? null : mcVer;
            string? effectiveSort = string.IsNullOrEmpty(sort) ? null : sort;

            string mapPrefix = translation.WasTranslated
                ? $"“{rawQuery}”→“{effectiveQuery}” · "
                : string.Empty;

            if (activeType == OnlineContentType.Mod)
            {
                // Route B: Concurrent aggregation — Modrinth renders immediately (~200ms),
                // ModDex runs in background to merge extra CurseForge-only mods & ratings.
                var modrinthTask = _modDexClient.SearchModrinthAsync(
                    OnlineContentType.Mod, effectiveQuery, loader, effectiveMcVer, effectiveSort, page, 15, ct);
                var modDexTask = _modDexClient.SearchModDexSupplementAsync(
                    effectiveQuery, loader, effectiveMcVer, effectiveSort, page, 15, ct);

                ModDexPagedResponse<ModDexProject>? primaryResp = null;
                Exception? primaryError = null;
                try
                {
                    primaryResp = await modrinthTask;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    primaryError = ex;
                }

                if (ct.IsCancellationRequested)
                {
                    return;
                }

                if (primaryResp is not null)
                {
                    AttachChineseNames(primaryResp.Data);
                    foreach (var p in primaryResp.Data)
                    {
                        _modDexProjects.Add(p);
                    }

                    _modDexCurrentPage = primaryResp.Meta?.CurrentPage ?? page;
                    _modDexLastPage = Math.Max(1, primaryResp.Meta?.LastPage ?? 1);
                    int total = primaryResp.Meta?.Total ?? primaryResp.Data.Count;

                    ModDexPageInfoText.Text = $"{_modDexCurrentPage} / {_modDexLastPage}";
                    ModDexPrevPageButton.IsEnabled = _modDexCurrentPage > 1;
                    ModDexNextPageButton.IsEnabled = _modDexCurrentPage < _modDexLastPage;
                    ModDexResultsStatusText.Text = primaryResp.Data.Count == 0
                        ? $"{mapPrefix}Modrinth 暂无结果，正在等待聚合源..."
                        : $"{mapPrefix}共 {total:N0} 项 · 后台聚合更多源...";

                    if (_modDexProjects.Count > 0)
                    {
                        ModDexProjectsListBox.SelectedIndex = 0;
                    }
                }

                // Wait for background ModDex supplement and deduplicate-merge cleanly
                try
                {
                    var secondaryResp = await modDexTask;
                    if (ct.IsCancellationRequested)
                    {
                        return;
                    }

                    if (secondaryResp.Data.Count > 0)
                    {
                        AttachChineseNames(secondaryResp.Data);
                        var newlyAdded = ModDexClient.MergeAggregatedResults(_modDexProjects, secondaryResp.Data);
                        foreach (var extra in newlyAdded)
                        {
                            _modDexProjects.Add(extra);
                        }

                        if (primaryResp is null)
                        {
                            _modDexCurrentPage = secondaryResp.Meta?.CurrentPage ?? page;
                            _modDexLastPage = Math.Max(1, secondaryResp.Meta?.LastPage ?? 1);
                            ModDexPageInfoText.Text = $"{_modDexCurrentPage} / {_modDexLastPage}";
                            ModDexPrevPageButton.IsEnabled = _modDexCurrentPage > 1;
                            ModDexNextPageButton.IsEnabled = _modDexCurrentPage < _modDexLastPage;
                        }

                        if (_modDexProjects.Count > 0 && ModDexProjectsListBox.SelectedIndex < 0)
                        {
                            ModDexProjectsListBox.SelectedIndex = 0;
                        }
                    }

                    int displayTotal = Math.Max(primaryResp?.Meta?.Total ?? 0, _modDexProjects.Count);
                    ModDexResultsStatusText.Text = _modDexProjects.Count == 0
                        ? BuildEmptySearchHint(rawQuery, translation)
                        : $"{mapPrefix}共 {displayTotal:N0} 项（已聚合 Modrinth + ModDex）";
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch
                {
                    // If ModDex supplement timed out / failed, keep fast Modrinth results intact
                    if (primaryResp is null)
                    {
                        throw primaryError ?? new HttpRequestException("在线搜索请求失败，请检查网络连接。");
                    }

                    int total = primaryResp.Meta?.Total ?? _modDexProjects.Count;
                    ModDexResultsStatusText.Text = _modDexProjects.Count == 0
                        ? BuildEmptySearchHint(rawQuery, translation)
                        : $"{mapPrefix}共 {total:N0} 项（Modrinth）";
                }
            }
            else
            {
                // ResourcePack & ShaderPack: direct fast Modrinth API v2
                var resp = await _modDexClient.SearchModrinthAsync(
                    activeType, effectiveQuery, loader, effectiveMcVer, effectiveSort, page, 15, ct);

                if (ct.IsCancellationRequested)
                {
                    return;
                }

                AttachChineseNames(resp.Data);
                foreach (var p in resp.Data)
                {
                    _modDexProjects.Add(p);
                }

                _modDexCurrentPage = resp.Meta?.CurrentPage ?? page;
                _modDexLastPage = Math.Max(1, resp.Meta?.LastPage ?? 1);
                int total = resp.Meta?.Total ?? resp.Data.Count;

                ModDexResultsStatusText.Text = resp.Data.Count == 0
                    ? BuildEmptySearchHint(rawQuery, translation)
                    : $"{mapPrefix}共 {total:N0} 项";
                ModDexPageInfoText.Text = $"{_modDexCurrentPage} / {_modDexLastPage}";
                ModDexPrevPageButton.IsEnabled = _modDexCurrentPage > 1;
                ModDexNextPageButton.IsEnabled = _modDexCurrentPage < _modDexLastPage;

                if (_modDexProjects.Count > 0)
                {
                    ModDexProjectsListBox.SelectedIndex = 0;
                }
            }

            if (_modDexProjects.Count == 0)
            {
                _selectedModDexProject = null;
                _modDexFiles.Clear();
                ModDexSelectedIconBorder.Visibility = Visibility.Collapsed;
                ModDexSelectedIconImage.Source = null;
                ModDexSelectedTitleText.Text = "未找到匹配项目";
                ModDexSelectedSummaryText.Text = ChineseModDictionary.ContainsCjk(rawQuery) && !translation.WasTranslated
                    ? "该中文词暂未收录到词典，可尝试输入英文名称或清空 MC 版本重试"
                    : "请尝试更换关键词或放宽 MC 版本 / 加载器筛选";
                ModDexFilesStatusText.Text = string.Empty;
                ModDexOpenWebButton.Visibility = Visibility.Collapsed;
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer search
        }
        catch (Exception ex)
        {
            ModDexResultsStatusText.Text = $"搜索失败：{ex.Message}";
            ModDexSelectedTitleText.Text = "加载失败";
            ModDexSelectedSummaryText.Text = ex.Message;
            BottomStatusText.Text = $"在线请求失败：{ex.Message}";
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                ModDexSearchButton.IsEnabled = true;
            }
        }
    }

    private static string BuildEmptySearchHint(string rawQuery, QueryTranslationResult translation)
    {
        if (ChineseModDictionary.ContainsCjk(rawQuery) && !translation.WasTranslated)
        {
            return $"未找到“{rawQuery}”（可尝试输入英文原名搜索）";
        }
        return "未找到匹配项目";
    }

    private async void ModDexProjectsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ModDexProjectsListBox.SelectedItem is not ModDexProject project)
        {
            return;
        }

        _selectedModDexProject = project;
        await LoadModDexProjectFilesAsync(project);
    }

    private async Task LoadModDexProjectFilesAsync(ModDexProject project)
    {
        _modDexFilesCts?.Cancel();
        _modDexFilesCts = new CancellationTokenSource();
        var ct = _modDexFilesCts.Token;

        ModDexSelectedIconBorder.Visibility = Visibility.Visible;
        ModDexSelectedMonogramText.Text = project.Monogram;
        ModDexSelectedIconImage.Source = null;
        if (project.HasIcon && Uri.TryCreate(project.LogoUrl, UriKind.Absolute, out var iconUri))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = iconUri;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                ModDexSelectedIconImage.Source = bmp;
            }
            catch
            {
                // Keep monogram fallback on image load failure
            }
        }

        ModDexSelectedTitleText.Text = project.HasChineseName
            ? $"{project.Name} · {project.ChineseName}"
            : project.Name;
        ModDexSelectedSummaryText.Text = string.IsNullOrWhiteSpace(project.Summary)
            ? project.LoadersText
            : project.Summary;
        ModDexFilesStatusText.Text = "正在加载版本列表...";
        ModDexOpenWebButton.Visibility = !string.IsNullOrWhiteSpace(project.Links?.Web)
            ? Visibility.Visible
            : Visibility.Collapsed;
        _modDexFiles.Clear();

        try
        {
            string? loader = GetSelectedModDexLoader();
            string mcVer = ModDexMcVersionTextBox.Text.Trim();
            string targetDir = GetCurrentOnlineTargetDirectory();

            var resp = await _modDexClient.GetProjectFilesAsync(
                project: project,
                loader: loader,
                minecraftVersion: string.IsNullOrEmpty(mcVer) ? null : mcVer,
                installedTargetDirectory: targetDir,
                page: 1,
                perPage: 25,
                cancellationToken: ct);

            if (ct.IsCancellationRequested)
            {
                return;
            }

            var activeVersion = VersionComboBox.SelectedItem as VersionSummary;
            string? recGameVer = !string.IsNullOrWhiteSpace(activeVersion?.GameVersion)
                ? activeVersion.GameVersion
                : (string.IsNullOrEmpty(mcVer) ? null : mcVer);
            string? recLoader = !string.IsNullOrWhiteSpace(activeVersion?.ModLoader)
                ? activeVersion.ModLoader
                : loader;

            ModDexClient.ApplySmartRecommendations(resp.Data, recGameVer, recLoader, project.ContentType);

            foreach (var file in resp.Data)
            {
                _modDexFiles.Add(file);
            }

            string platformLabel = string.Equals(resp.Meta?.Platform ?? (project.HasModrinth ? "modrinth" : "curseforge"), "modrinth", StringComparison.OrdinalIgnoreCase)
                ? "Modrinth 直链"
                : "CurseForge 网页";
            bool hasRec = resp.Data.Any(f => f.IsRecommended);
            string recHint = hasRec ? " · 已置顶推荐版本" : string.Empty;
            ModDexFilesStatusText.Text = resp.Data.Count == 0
                ? "当前筛选条件下暂无可用版本，可放宽 MC 版本或加载器重试"
                : $"共 {resp.Meta?.Total ?? resp.Data.Count} 个版本（{platformLabel}{recHint}）";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ModDexFilesStatusText.Text = $"加载版本失败：{ex.Message}";
        }
    }

    private async void ModDexDownloadFileButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not ModDexFile file)
        {
            return;
        }

        if (!file.CanDirectDownload)
        {
            string? webUrl = file.PlatformUrl ?? file.DownloadUrl ?? _selectedModDexProject?.Links?.Web;
            if (!string.IsNullOrWhiteSpace(webUrl))
            {
                OpenUrlInBrowser(webUrl);
                BottomStatusText.Text = $"已在浏览器打开下载页：{file.FileName}";
            }
            return;
        }

        if (_isDownloadingMod)
        {
            MessageBox.Show(this, "当前正在下载另一个文件，请稍候完成后再试。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string targetDir = GetCurrentOnlineTargetDirectory();
        if (string.IsNullOrWhiteSpace(targetDir))
        {
            MessageBox.Show(this, "请先在“启动游戏”页选择有效的 .minecraft 目录。", "无法下载", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _isDownloadingMod = true;
        btn.IsEnabled = false;
        ModDexDownloadProgressBar.Value = 0;
        ModDexDownloadProgressBar.Visibility = Visibility.Visible;

        var depsToDownload = new List<ResolvedModDependency>();
        var alreadyInstalledDepNames = new List<string>();

        try
        {
            // Smart dependency detection & optional one-click batch download for Mods
            if (_activeOnlineType == OnlineContentType.Mod && file.HasRequiredDependencies)
            {
                btn.Content = "检测依赖...";
                BottomStatusText.Text = $"正在检测 {file.FileName} 的前置依赖...";

                var activeVersion = VersionComboBox.SelectedItem as VersionSummary;
                string? prefLoader = GetSelectedModDexLoader();
                if (string.IsNullOrWhiteSpace(prefLoader) || string.Equals(prefLoader, "all", StringComparison.OrdinalIgnoreCase))
                {
                    prefLoader = activeVersion?.ModLoader;
                }
                string? prefMcVer = ModDexMcVersionTextBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(prefMcVer))
                {
                    prefMcVer = activeVersion?.GameVersion;
                }

                var resolvedDeps = await _modDexClient.ResolveRequiredDependenciesAsync(
                    file,
                    prefLoader,
                    prefMcVer,
                    targetDir);

                alreadyInstalledDepNames = resolvedDeps
                    .Where(d => d.IsAlreadyInstalled)
                    .Select(d => d.ProjectName)
                    .ToList();

                var missingDownloadable = resolvedDeps.Where(d => d.CanDownload).ToList();
                var unresolved = resolvedDeps.Where(d => !d.IsAlreadyInstalled && !d.CanDownload).ToList();

                if (missingDownloadable.Count > 0)
                {
                    var sb = new StringBuilder();
                    string modTitle = _selectedModDexProject?.Name ?? file.TitleText;
                    sb.AppendLine($"“{modTitle}” 需要以下 {missingDownloadable.Count} 个前置依赖（本地未检测到）：");
                    sb.AppendLine();
                    foreach (var d in missingDownloadable)
                    {
                        sb.AppendLine($"• {d.ProjectName} — {d.File!.FileName}（{d.File.SizeText}）");
                    }

                    if (alreadyInstalledDepNames.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine($"本地已安装：{string.Join("、", alreadyInstalledDepNames)}");
                    }

                    if (unresolved.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine("以下前置暂未匹配到直链，可能需要手动下载：");
                        foreach (var u in unresolved)
                        {
                            sb.AppendLine($"• {u.ProjectName}（{u.ErrorMessage}）");
                        }
                    }

                    sb.AppendLine();
                    sb.Append("是否连同缺失的前置依赖一起自动下载并校验 SHA-1？\n（「是」= 全部下载，「否」= 仅下载当前 Mod）");

                    var choice = MessageBox.Show(this, sb.ToString(), "检测到必需前置依赖", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                    if (choice == MessageBoxResult.Cancel)
                    {
                        btn.Content = file.ActionButtonText;
                        BottomStatusText.Text = "已取消下载。";
                        return;
                    }

                    if (choice == MessageBoxResult.Yes)
                    {
                        depsToDownload = missingDownloadable;
                    }
                }
                else if (unresolved.Count > 0)
                {
                    var sb = new StringBuilder();
                    sb.AppendLine($"以下必需前置依赖暂未找到适配当前版本的直链：");
                    foreach (var u in unresolved)
                    {
                        sb.AppendLine($"• {u.ProjectName}（{u.ErrorMessage}）");
                    }
                    sb.AppendLine();
                    sb.Append("是否仍继续仅下载当前 Mod？");

                    var choice = MessageBox.Show(this, sb.ToString(), "前置依赖提醒", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (choice != MessageBoxResult.Yes)
                    {
                        btn.Content = file.ActionButtonText;
                        BottomStatusText.Text = "已取消下载。";
                        return;
                    }
                }
            }

            int totalCount = depsToDownload.Count + 1;
            int stepIndex = 0;

            foreach (var dep in depsToDownload)
            {
                stepIndex++;
                btn.Content = $"前置 {stepIndex}/{totalCount}";
                ModDexDownloadProgressBar.Value = 0;
                BottomStatusText.Text = $"[{stepIndex}/{totalCount}] 正在下载前置依赖 {dep.ProjectName}...";

                var depProgress = new Progress<double>(ratio =>
                {
                    ModDexDownloadProgressBar.Value = ratio * 100.0;
                    BottomStatusText.Text = $"[{stepIndex}/{totalCount}] 正在下载前置依赖 {dep.ProjectName}（{ratio * 100.0:F0}%）...";
                });

                string depPath = await _modDexClient.DownloadModFileAsync(dep.File!, targetDir, depProgress);
                EnqueueLog($"[在线下载] 已自动补全前置依赖 {dep.ProjectName}：{depPath}");
            }

            stepIndex++;
            btn.Content = totalCount > 1 ? $"下载 {stepIndex}/{totalCount}" : "下载中...";
            ModDexDownloadProgressBar.Value = 0;
            BottomStatusText.Text = totalCount > 1
                ? $"[{stepIndex}/{totalCount}] 正在下载 {file.FileName}..."
                : $"正在下载 {file.FileName}...";

            var progress = new Progress<double>(ratio =>
            {
                ModDexDownloadProgressBar.Value = ratio * 100.0;
                BottomStatusText.Text = totalCount > 1
                    ? $"[{stepIndex}/{totalCount}] 正在下载 {file.FileName}（{ratio * 100.0:F0}%）..."
                    : $"正在下载 {file.FileName}（{ratio * 100.0:F0}%）...";
            });

            string savedPath = await _modDexClient.DownloadModFileAsync(file, targetDir, progress);
            file.IsInstalledLocally = true;
            btn.Content = "已安装 ✓";
            btn.Background = new SolidColorBrush(Color.FromRgb(23, 42, 32));
            btn.BorderBrush = new SolidColorBrush(Color.FromRgb(36, 83, 56));
            btn.Foreground = new SolidColorBrush(Color.FromRgb(134, 239, 172));

            string statusMsg = depsToDownload.Count > 0
                ? $"下载完成：{Path.GetFileName(savedPath)}（已一并补全 {depsToDownload.Count} 个前置依赖）"
                : alreadyInstalledDepNames.Count > 0
                    ? $"下载完成：{Path.GetFileName(savedPath)}（所需前置 {string.Join("、", alreadyInstalledDepNames)} 已在本地安装）"
                    : $"下载并校验完成：{Path.GetFileName(savedPath)}";

            BottomStatusText.Text = statusMsg;
            EnqueueLog($"[在线下载] 已下载保存：{savedPath}");
        }
        catch (Exception ex)
        {
            btn.Content = "下载";
            BottomStatusText.Text = $"下载失败：{ex.Message}";
            MessageBox.Show(this, $"下载 {file.FileName} 失败：\n{ex.Message}", "下载失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _isDownloadingMod = false;
            btn.IsEnabled = true;
            ModDexDownloadProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void ModDexOpenWebButton_Click(object sender, RoutedEventArgs e)
    {
        string? url = _selectedModDexProject?.Links?.Web;
        if (!string.IsNullOrWhiteSpace(url))
        {
            OpenUrlInBrowser(url);
        }
    }

    private void ModDexOpenModsDirButton_Click(object sender, RoutedEventArgs e)
    {
        string targetDir = GetCurrentOnlineTargetDirectory();
        if (string.IsNullOrWhiteSpace(targetDir))
        {
            MessageBox.Show(this, "请先选择有效的 .minecraft 目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(targetDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{targetDir}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法打开目录：{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void OpenUrlInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    #endregion
}
