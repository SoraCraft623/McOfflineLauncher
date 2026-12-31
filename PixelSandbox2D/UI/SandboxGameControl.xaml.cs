using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PixelSandbox2D.Core;
using PixelSandbox2D.Rendering;
using PixelSandbox2D.World;

namespace PixelSandbox2D.UI
{
    /// <summary>
    /// 可直接嵌入主启动器或任意 WPF 容器的 2D 像素沙盒独立控件（对外唯一公开类型）。
    /// 支持单文件打包、显隐自动启停渲染循环与自动读写 sandbox_egg.json 存档、防按键冒泡及 ExitRequested 退出回调。
    /// </summary>
    public partial class SandboxGameControl : UserControl
    {
        public static readonly DependencyProperty ShowBuiltInToolbarProperty =
            DependencyProperty.Register(
                "ShowBuiltInToolbar",
                typeof(bool),
                typeof(SandboxGameControl),
                new PropertyMetadata(true, OnShowBuiltInToolbarChanged));

        public static readonly DependencyProperty SaveFilePathProperty =
            DependencyProperty.Register(
                "SaveFilePath",
                typeof(string),
                typeof(SandboxGameControl),
                new PropertyMetadata(WorldSaveService.GetDefaultSaveFilePath()));

        public static readonly DependencyProperty AutoJumpEnabledProperty =
            DependencyProperty.Register(
                "AutoJumpEnabled",
                typeof(bool),
                typeof(SandboxGameControl),
                new PropertyMetadata(true, OnAutoJumpEnabledChanged));

        public static readonly DependencyProperty AutoFilePersistenceProperty =
            DependencyProperty.Register(
                "AutoFilePersistence",
                typeof(bool),
                typeof(SandboxGameControl),
                new PropertyMetadata(true));

        private readonly SandboxGameEngine _engine = new SandboxGameEngine();
        private readonly GameInputState _input = new GameInputState();
        private readonly Stopwatch _frameClock = new Stopwatch();

        private bool _isLoopAttached;
        private bool _isSessionActive;
        private bool _pausedByDeactivation;
        private double _lastTimestampSeconds;
        private bool _isInventoryOpen;
        private int _selectedBackpackSlotIndex = -1;
        private ChestContainer _activeChest;
        private FurnaceContainer _activeFurnace;
        private RecipeCategory _selectedRecipeCategory = RecipeCategory.Recommended;
        private readonly InventorySlot[] _craftingGridSlots = CreateEmptyGridSlots(9);
        private int _activeCraftingGridSize = 2;

        private static InventorySlot[] CreateEmptyGridSlots(int count)
        {
            InventorySlot[] arr = new InventorySlot[count];
            for (int i = 0; i < count; i++) arr[i] = new InventorySlot();
            return arr;
        }

        /// <summary>
        /// 玩家在 Esc 暂停菜单中选择退出时触发，通知主启动器关闭或隐藏彩蛋视图。
        /// </summary>
#if NETFRAMEWORK
        public event EventHandler ExitRequested;
#else
        public event EventHandler? ExitRequested;
#endif

        /// <summary>
        /// 可选的 JSON 存档路径；默认指向 AppContext.BaseDirectory 下的 sandbox_egg.json（兼容 PublishSingleFile）。
        /// </summary>
        public string SaveFilePath
        {
            get { return (string)GetValue(SaveFilePathProperty); }
            set { SetValue(SaveFilePathProperty, value); }
        }

        public bool ShowBuiltInToolbar
        {
            get { return (bool)GetValue(ShowBuiltInToolbarProperty); }
            set { SetValue(ShowBuiltInToolbarProperty, value); }
        }

        public bool AutoJumpEnabled
        {
            get { return (bool)GetValue(AutoJumpEnabledProperty); }
            set { SetValue(AutoJumpEnabledProperty, value); }
        }

        /// <summary>
        /// 控制是否在显隐切换时自动读写独立文件 sandbox_egg.json。
        /// 宿主启动器若将存档融入自身配置文件，可设为 false 并改用 ExportWorldJson / ImportWorldJson。
        /// </summary>
        public bool AutoFilePersistence
        {
            get { return (bool)GetValue(AutoFilePersistenceProperty); }
            set { SetValue(AutoFilePersistenceProperty, value); }
        }

        /// <summary>
        /// 可选的宿主保存回调（接收序列化后的世界 JSON，返回是否成功）。设置后，游戏内“保存”按钮将直接写入宿主配置，不再弹出独立文件对话框。
        /// </summary>
#if NETFRAMEWORK
        public Func<string, bool> HostSaveHandler { get; set; }
        public Func<string> HostLoadHandler { get; set; }
#else
        public Func<string, bool>? HostSaveHandler { get; set; }
        public Func<string?>? HostLoadHandler { get; set; }
#endif

        internal SandboxGameEngine Engine
        {
            get { return _engine; }
        }

        internal bool IsInventoryOpen
        {
            get { return _isInventoryOpen; }
        }

        internal bool IsLoopAttached
        {
            get { return _isLoopAttached; }
        }

        private string EffectiveSaveFilePath
        {
            get
            {
                string configured = SaveFilePath;
                return string.IsNullOrWhiteSpace(configured)
                    ? WorldSaveService.GetDefaultSaveFilePath()
                    : configured;
            }
        }

        public SandboxGameControl()
        {
            InitializeComponent();
            InternationalInputMapper.ConfigureGameImeCompatibility(this);

            ViewportCanvas.BindEngine(_engine);
            _engine.AutoJumpEnabled = AutoJumpEnabled;
            _engine.RunStateChanged += OnEngineRunStateChanged;
            _engine.OpenCraftingRequested += OnEngineOpenCraftingRequested;
            _engine.OpenChestRequested += OnEngineOpenChestRequested;
            _engine.OpenFurnaceRequested += OnEngineOpenFurnaceRequested;

            Loaded += OnControlLoaded;
            Unloaded += OnControlUnloaded;
            IsVisibleChanged += OnControlIsVisibleChanged;
            SizeChanged += OnControlSizeChanged;

            PreviewTextInput += OnPreviewTextInput;
            GotKeyboardFocus += OnGotKeyboardFocus;
            LostKeyboardFocus += OnLostKeyboardFocus;

            ViewportCanvas.MouseMove += OnViewportMouseMove;
            ViewportCanvas.MouseDown += OnViewportMouseDown;
            ViewportCanvas.MouseUp += OnViewportMouseUp;
            ViewportCanvas.MouseLeave += OnViewportMouseLeave;
            PreviewMouseWheel += OnPreviewMouseWheel;

            SyncOverlayAndToolbar();
        }

        #region 公开辅助方法（仅暴露基础类型参数，适合宿主启动器调用）

        public void NewWorld(int? seed = null)
        {
            CloseInventoryPanel(false);
            _input.ResetAll();
            _engine.NewWorld(seed);
            SyncOverlayAndToolbar();
            ViewportCanvas.RequestRedraw();
            FocusGameSurface();
        }

        public void RestartWorld()
        {
            CloseInventoryPanel(false);
            _input.ResetAll();
            _engine.RestartWorld();
            SyncOverlayAndToolbar();
            ViewportCanvas.RequestRedraw();
            FocusGameSurface();
        }

        public void Pause()
        {
            CloseInventoryPanel(false);
            _input.ResetAll();
            _engine.SetPaused(true);
            SyncOverlayAndToolbar();
            ViewportCanvas.RequestRedraw();
        }

        public void Resume()
        {
            CloseInventoryPanel(false);
            _engine.SetPaused(false);
            SyncOverlayAndToolbar();
            ViewportCanvas.RequestRedraw();
            FocusGameSurface();
        }

        public void TogglePause()
        {
            if (_isInventoryOpen)
            {
                CloseInventoryPanel(true);
                return;
            }

            _input.ResetAll();
            _engine.TogglePause();
            SyncOverlayAndToolbar();
            ViewportCanvas.RequestRedraw();
            if (_engine.RunState == GameRunState.Running)
            {
                FocusGameSurface();
            }
        }

        public bool SaveWorld(string filePath)
        {
            try
            {
                CraftingSystem.ReturnGridToInventory(_craftingGridSlots, 3, _engine.Inventory);
                WorldSaveData data = _engine.CreateSaveData();
                WorldSaveService.SaveToFile(filePath, data);
                _engine.ShowStatus("已保存存档：" + Path.GetFileName(filePath));
                ViewportCanvas.RequestRedraw();
                return true;
            }
            catch (Exception ex)
            {
                _engine.ShowStatus("保存失败：" + ex.Message);
                ViewportCanvas.RequestRedraw();
                return false;
            }
        }

        public bool LoadWorld(string filePath)
        {
            try
            {
                WorldSaveData data = WorldSaveService.LoadFromFile(filePath);
                CloseInventoryPanel(false);
                _input.ResetAll();
                _engine.LoadSaveData(data);
                SyncOverlayAndToolbar();
                ViewportCanvas.RequestRedraw();
                FocusGameSurface();
                return true;
            }
            catch (Exception ex)
            {
                _engine.ShowStatus("加载失败：" + ex.Message);
                ViewportCanvas.RequestRedraw();
                return false;
            }
        }

        public string ExportWorldJson()
        {
            if (_engine.Map == null)
            {
                return string.Empty;
            }

            CraftingSystem.ReturnGridToInventory(_craftingGridSlots, 3, _engine.Inventory);
            WorldSaveData data = _engine.CreateSaveData();
            return WorldSaveService.Serialize(data);
        }

        public bool ImportWorldJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                WorldSaveData data = WorldSaveService.Deserialize(json);
                CloseInventoryPanel(false);
                _input.ResetAll();
                _engine.LoadSaveData(data);
                SyncOverlayAndToolbar();
                ViewportCanvas.RequestRedraw();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void FocusGameSurface()
        {
            if (IsVisible)
            {
                Focus();
                Keyboard.Focus(this);
                InternationalInputMapper.SuppressActiveImeIfPossible();
            }
        }

        #endregion

        #region 显隐与卸载生命周期管理（防后台空转 + 自动存取档）

        private void OnControlLoaded(object sender, RoutedEventArgs e)
        {
            UpdateViewportBounds();
            if (IsVisible)
            {
                ActivateSession();
            }
        }

        private void OnControlIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible)
            {
                ActivateSession();
            }
            else
            {
                DeactivateSession();
            }
        }

        private void OnControlUnloaded(object sender, RoutedEventArgs e)
        {
            DeactivateSession();
        }

        private void ActivateSession()
        {
            UpdateViewportBounds();

            if (!_isSessionActive)
            {
                _isSessionActive = true;
                if (AutoFilePersistence)
                {
                    TryAutoLoadFromSavePath();
                }

                if (_pausedByDeactivation && _engine.RunState == GameRunState.Paused)
                {
                    _engine.SetPaused(false);
                }
                _pausedByDeactivation = false;
            }

            AttachGameLoop();
            SyncOverlayAndToolbar();
            ViewportCanvas.RequestRedraw();
            FocusGameSurface();
        }

        private void DeactivateSession()
        {
            DetachGameLoop();
            _input.ResetAll();
            CloseInventoryPanel(false);

            if (_isSessionActive)
            {
                _isSessionActive = false;
                if (AutoFilePersistence)
                {
                    TryAutoSaveToSavePath();
                }
            }

            if (_engine.RunState == GameRunState.Running)
            {
                _engine.SetPaused(true);
                _pausedByDeactivation = true;
            }

            SyncOverlayAndToolbar();
        }

        private void TryAutoLoadFromSavePath()
        {
            try
            {
                string path = EffectiveSaveFilePath;
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    WorldSaveData data = WorldSaveService.LoadFromFile(path);
                    _engine.LoadSaveData(data);
                }
            }
            catch
            {
                // 自动读档失败时保持当前新世界，避免损坏文件阻塞宿主启动器
            }
        }

        private void TryAutoSaveToSavePath()
        {
            try
            {
                string path = EffectiveSaveFilePath;
                if (!string.IsNullOrWhiteSpace(path) && _engine.Map != null)
                {
                    CraftingSystem.ReturnGridToInventory(_craftingGridSlots, 3, _engine.Inventory);
                    WorldSaveData data = _engine.CreateSaveData();
                    WorldSaveService.SaveToFile(path, data);
                }
            }
            catch
            {
                // 只读目录或权限受限时静默忽略，防止隐藏/卸载时抛出异常影响宿主窗口
            }
        }

        private void OnControlSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateViewportBounds();
            ViewportCanvas.RequestRedraw();
        }

        private void UpdateViewportBounds()
        {
            double w = ViewportCanvas.ActualWidth > 1.0 ? ViewportCanvas.ActualWidth : ActualWidth;
            double h = ViewportCanvas.ActualHeight > 1.0 ? ViewportCanvas.ActualHeight : ActualHeight;
            if (w > 1.0 && h > 1.0)
            {
                _engine.SetViewportSize(w, h);
            }
        }

        private void AttachGameLoop()
        {
            if (_isLoopAttached)
            {
                return;
            }

            _frameClock.Restart();
            _lastTimestampSeconds = 0.0;
            CompositionTarget.Rendering += OnRenderingFrame;
            _isLoopAttached = true;
        }

        private void DetachGameLoop()
        {
            if (!_isLoopAttached)
            {
                return;
            }

            CompositionTarget.Rendering -= OnRenderingFrame;
            _frameClock.Stop();
            _isLoopAttached = false;
        }

        private void OnRenderingFrame(object sender, EventArgs e)
        {
            if (!IsVisible)
            {
                DetachGameLoop();
                return;
            }

            double now = _frameClock.Elapsed.TotalSeconds;
            double dt = now - _lastTimestampSeconds;
            _lastTimestampSeconds = now;

            if (dt < 0.0)
            {
                dt = 0.0;
            }

            if (!_isInventoryOpen)
            {
                _engine.Update(dt, _input);
            }
            else if (_activeFurnace != null)
            {
                bool produced = _activeFurnace.Update(Math.Min(0.05, dt));
                RefreshFurnacePanel();
                if (produced)
                {
                    RefreshInventoryAndCraftingUi();
                }
            }

            ViewportCanvas.RequestRedraw();
        }

        #endregion

        #region 背包与工作台合成面板

        private void ToggleInventory()
        {
            if (_engine.RunState == GameRunState.GameOver)
            {
                return;
            }

            if (_isInventoryOpen)
            {
                CloseInventoryPanel(true);
            }
            else
            {
                OpenInventoryPanel();
            }
        }

        private void OpenInventoryPanel(ChestContainer chest = null, FurnaceContainer furnace = null, bool forceCraftingTable3x3 = false)
        {
            _input.ResetAll();
            _engine.Interactor.CancelMining();
            _isInventoryOpen = true;
            _selectedBackpackSlotIndex = -1;
            _activeChest = chest;
            _activeFurnace = furnace;
            _activeCraftingGridSize = (forceCraftingTable3x3 || _engine.IsNearCraftingTable) ? 3 : 2;
            InventoryOverlay.Visibility = Visibility.Visible;
            OverlayMask.Visibility = Visibility.Collapsed;
            RefreshInventoryAndCraftingUi();
            ViewportCanvas.RequestRedraw();
        }

        private void CloseInventoryPanel(bool refocus)
        {
            if (!_isInventoryOpen)
            {
                return;
            }

            CraftingSystem.ReturnGridToInventory(_craftingGridSlots, 3, _engine.Inventory);

            _isInventoryOpen = false;
            _selectedBackpackSlotIndex = -1;
            _activeChest = null;
            _activeFurnace = null;
            InventoryOverlay.Visibility = Visibility.Collapsed;
            SyncOverlayAndToolbar();
            ViewportCanvas.RequestRedraw();
            if (refocus)
            {
                FocusGameSurface();
            }
        }

        private void RefreshInventoryAndCraftingUi()
        {
            if (!_isInventoryOpen)
            {
                return;
            }

            bool nearTable = _engine.IsNearCraftingTable;
            if (_activeFurnace != null)
            {
                StationStatusText.Text = _activeFurnace.IsBurning ? "熔炉正在熊熊燃烧中！" : "熔炉待机（放入原料与燃料自动点火）";
                StationStatusText.Foreground = new SolidColorBrush(_activeFurnace.IsBurning ? Color.FromRgb(255, 166, 66) : Color.FromRgb(186, 200, 222));
            }
            else if (_activeChest != null)
            {
                StationStatusText.Text = "正在查看：" + _activeChest.Title + "（点击物品即可存取）";
                StationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(255, 214, 86));
            }
            else
            {
                StationStatusText.Text = string.Format(
                    "随身合成 ✓  |  工作台 {0}  |  右键熔炉可独立点火烧制",
                    nearTable ? "已连接 ✓" : "未靠近");
                StationStatusText.Foreground = nearTable
                    ? new SolidColorBrush(Color.FromRgb(118, 228, 140))
                    : new SolidColorBrush(Color.FromRgb(186, 200, 222));
            }

            RebuildSlotGrid(BackpackSlotsGrid, InventorySystem.HotbarSize, InventorySystem.BackpackSize);
            RebuildSlotGrid(HotbarSlotsGrid, 0, InventorySystem.HotbarSize);
            UpdateSelectedSlotInfo();
            CraftingAdviceText.Text = CraftingSystem.BuildNextStepAdvice(_engine.Inventory, nearTable);

            if (_activeFurnace != null)
            {
                CraftingSidePanel.Visibility = Visibility.Collapsed;
                ChestSidePanel.Visibility = Visibility.Collapsed;
                FurnaceSidePanel.Visibility = Visibility.Visible;
                RefreshFurnacePanel();
            }
            else if (_activeChest != null)
            {
                CraftingSidePanel.Visibility = Visibility.Collapsed;
                FurnaceSidePanel.Visibility = Visibility.Collapsed;
                ChestSidePanel.Visibility = Visibility.Visible;
                ChestTitleText.Text = _activeChest.Title;
                RebuildChestGrid();
            }
            else
            {
                ChestSidePanel.Visibility = Visibility.Collapsed;
                FurnaceSidePanel.Visibility = Visibility.Collapsed;
                CraftingSidePanel.Visibility = Visibility.Visible;
                RebuildCraftingGridUi();
                UpdateCategoryButtonHighlights();
                RebuildRecipeList(_activeCraftingGridSize >= 3);
            }
        }

        private void RebuildCraftingGridUi()
        {
            int size = _activeCraftingGridSize;
            CraftingGridTitleText.Text = (size >= 3) ? "3×3 工作台合成格" : "2×2 背包合成格（右键工作台解锁 3×3）";
            CraftingInputGrid.Columns = size;
            CraftingInputGrid.Rows = size;
            CraftingInputGrid.Children.Clear();

            double cellPx = (size >= 3) ? 44.0 : 52.0;

            for (int i = 0; i < size * size; i++)
            {
                InventorySlot slot = _craftingGridSlots[i];
                Button btn = new Button();
                btn.Width = cellPx;
                btn.Height = cellPx;
                btn.Margin = new Thickness(2.0);
                btn.Focusable = false;
                btn.Cursor = Cursors.Hand;
                btn.Tag = i;
                btn.Click += OnCraftingGridCellClick;
                btn.MouseRightButtonUp += OnCraftingGridCellRightClick;

                Border border = new Border();
                border.CornerRadius = new CornerRadius(4.0);
                border.BorderThickness = new Thickness(1.0);
                border.BorderBrush = slot.IsEmpty
                    ? new SolidColorBrush(Color.FromArgb(95, 160, 180, 210))
                    : new SolidColorBrush(Color.FromRgb(255, 214, 86));
                border.Background = slot.IsEmpty
                    ? new SolidColorBrush(Color.FromRgb(24, 30, 44))
                    : new SolidColorBrush(Color.FromRgb(42, 52, 72));

                if (!slot.IsEmpty)
                {
                    ItemDefinition def = ItemRegistry.Get(slot.ItemType);
                    Grid inner = new Grid();
                    inner.Margin = new Thickness(2.0);

                    Border swatch = new Border();
                    swatch.Width = 14.0;
                    swatch.Height = 14.0;
                    swatch.CornerRadius = new CornerRadius(2.0);
                    swatch.Background = new SolidColorBrush(def.PrimaryColor);
                    swatch.BorderBrush = new SolidColorBrush(def.SecondaryColor);
                    swatch.BorderThickness = new Thickness(1.5);
                    swatch.HorizontalAlignment = HorizontalAlignment.Center;
                    swatch.VerticalAlignment = VerticalAlignment.Top;
                    swatch.Margin = new Thickness(0, 2, 0, 0);

                    TextBlock nameTb = new TextBlock();
                    nameTb.Text = def.DisplayName;
                    nameTb.Foreground = Brushes.White;
                    nameTb.FontSize = 8.5;
                    nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                    nameTb.HorizontalAlignment = HorizontalAlignment.Center;
                    nameTb.VerticalAlignment = VerticalAlignment.Bottom;

                    inner.Children.Add(swatch);
                    inner.Children.Add(nameTb);

                    if (slot.Count > 1)
                    {
                        TextBlock cntTb = new TextBlock();
                        cntTb.Text = slot.Count.ToString();
                        cntTb.Foreground = new SolidColorBrush(Color.FromRgb(255, 224, 120));
                        cntTb.FontSize = 9.0;
                        cntTb.FontWeight = FontWeights.Bold;
                        cntTb.HorizontalAlignment = HorizontalAlignment.Right;
                        cntTb.VerticalAlignment = VerticalAlignment.Top;
                        inner.Children.Add(cntTb);
                    }

                    border.Child = inner;
                    btn.ToolTip = def.DisplayName + "（右键或空手点击可退回背包）";
                }
                else
                {
                    btn.ToolTip = "先点击左侧背包选中材料，再点此格放入 1 个";
                }

                btn.Template = BuildFlatSlotTemplate();
                btn.Content = border;
                CraftingInputGrid.Children.Add(btn);
            }

            CraftingRecipe matched = CraftingSystem.MatchGrid(_craftingGridSlots, size);
            if (matched != null)
            {
                ItemDefinition outDef = ItemRegistry.Get(matched.OutputItem);
                CraftingOutputBtn.Content = string.Format("{0}\n×{1}", outDef.DisplayName, matched.OutputCount);
                CraftingOutputBtn.IsEnabled = true;
                CraftingOutputBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(94, 224, 134));
                CraftingOutputBtn.Background = new SolidColorBrush(Color.FromArgb(225, 34, 68, 52));
            }
            else
            {
                CraftingOutputBtn.Content = "无匹配";
                CraftingOutputBtn.IsEnabled = false;
                CraftingOutputBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));
                CraftingOutputBtn.Background = new SolidColorBrush(Color.FromArgb(180, 22, 27, 38));
            }
        }

        private void RefreshFurnacePanel()
        {
            if (_activeFurnace == null)
            {
                return;
            }

            FurnaceStatusTitle.Text = _activeFurnace.IsBurning ? "熔炉烧制中 🔥" : "熔炉烧制（未点火）";
            FurnaceInputBtn.Content = FormatFurnaceSlotLabel(_activeFurnace.InputSlot, "放入原料");
            FurnaceFuelBtn.Content = FormatFurnaceSlotLabel(_activeFurnace.FuelSlot, "放入燃料");
            FurnaceOutputBtn.Content = FormatFurnaceSlotLabel(_activeFurnace.OutputSlot, "成品槽");

            int smeltPct = (int)Math.Round(_activeFurnace.SmeltRatio * 100.0);
            FurnaceSmeltLabel.Text = string.Format("烧制进度 {0}%", smeltPct);
            FurnaceSmeltBar.Width = Math.Max(0.0, _activeFurnace.SmeltRatio * 120.0);

            if (_activeFurnace.IsBurning)
            {
                FurnaceBurnLabel.Text = string.Format("火焰余量：{0:0.0} 秒", _activeFurnace.BurnTimeRemaining);
                FurnaceBurnBar.Width = Math.Max(0.0, _activeFurnace.BurnRatio * 195.0);
            }
            else
            {
                FurnaceBurnLabel.Text = "火焰余量：未点火";
                FurnaceBurnBar.Width = 0.0;
            }
        }

        private static string FormatFurnaceSlotLabel(InventorySlot slot, string emptyText)
        {
            if (slot == null || slot.IsEmpty)
            {
                return emptyText;
            }

            return string.Format("{0}\n×{1}", ItemRegistry.Get(slot.ItemType).DisplayName, slot.Count);
        }

        private void UpdateCategoryButtonHighlights()
        {
            Button[] buttons = new Button[] { CatRecommendedBtn, CatAllBtn, CatToolsBtn, CatBuildingBtn, CatFarmingBtn, CatCircuitBtn };
            for (int i = 0; i < buttons.Length; i++)
            {
                Button b = buttons[i];
                if (b == null) continue;
                bool active = string.Equals(b.Tag as string, _selectedRecipeCategory.ToString(), StringComparison.Ordinal);
                b.BorderBrush = active
                    ? new SolidColorBrush(Color.FromRgb(255, 214, 86))
                    : new SolidColorBrush(Color.FromArgb(112, 255, 255, 255));
                b.Background = active
                    ? new SolidColorBrush(Color.FromArgb(230, 48, 66, 94))
                    : new SolidColorBrush(Color.FromArgb(184, 22, 27, 38));
            }
        }

        private void RebuildChestGrid()
        {
            ChestSlotsGrid.Children.Clear();
            if (_activeChest == null)
            {
                return;
            }

            for (int i = 0; i < ChestContainer.SlotCount; i++)
            {
                InventorySlot slot = _activeChest.GetSlot(i);
                Button btn = new Button();
                btn.Height = 48.0;
                btn.Margin = new Thickness(2.5);
                btn.Padding = new Thickness(2.0);
                btn.Focusable = false;
                btn.Cursor = Cursors.Hand;
                btn.Tag = i;
                btn.Click += OnChestSlotClick;

                Border border = new Border();
                border.CornerRadius = new CornerRadius(4.0);
                border.BorderThickness = new Thickness(1.0);
                border.BorderBrush = slot.IsEmpty
                    ? new SolidColorBrush(Color.FromArgb(80, 150, 170, 200))
                    : new SolidColorBrush(Color.FromRgb(236, 196, 84));
                border.Background = slot.IsEmpty
                    ? new SolidColorBrush(Color.FromRgb(24, 30, 44))
                    : new SolidColorBrush(Color.FromRgb(40, 46, 62));

                if (!slot.IsEmpty)
                {
                    ItemDefinition def = ItemRegistry.Get(slot.ItemType);
                    Grid inner = new Grid();
                    inner.Margin = new Thickness(2.0);

                    Border swatch = new Border();
                    swatch.Width = 14.0;
                    swatch.Height = 14.0;
                    swatch.CornerRadius = new CornerRadius(2.0);
                    swatch.Background = new SolidColorBrush(def.PrimaryColor);
                    swatch.BorderBrush = new SolidColorBrush(def.SecondaryColor);
                    swatch.BorderThickness = new Thickness(1.5);
                    swatch.HorizontalAlignment = HorizontalAlignment.Center;
                    swatch.VerticalAlignment = VerticalAlignment.Top;
                    swatch.Margin = new Thickness(0, 2, 0, 0);

                    TextBlock nameTb = new TextBlock();
                    nameTb.Text = def.DisplayName;
                    nameTb.Foreground = Brushes.White;
                    nameTb.FontSize = 9.0;
                    nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                    nameTb.HorizontalAlignment = HorizontalAlignment.Center;
                    nameTb.VerticalAlignment = VerticalAlignment.Bottom;
                    nameTb.Margin = new Thickness(0, 0, 0, 1);

                    inner.Children.Add(swatch);
                    inner.Children.Add(nameTb);

                    if (slot.Count > 1)
                    {
                        TextBlock cntTb = new TextBlock();
                        cntTb.Text = slot.Count.ToString();
                        cntTb.Foreground = new SolidColorBrush(Color.FromRgb(255, 224, 120));
                        cntTb.FontSize = 9.5;
                        cntTb.FontWeight = FontWeights.Bold;
                        cntTb.HorizontalAlignment = HorizontalAlignment.Right;
                        cntTb.VerticalAlignment = VerticalAlignment.Top;
                        inner.Children.Add(cntTb);
                    }

                    border.Child = inner;
                    btn.ToolTip = BuildItemTooltip(slot, def) + "\n（点击收入背包）";
                }

                btn.Template = BuildFlatSlotTemplate();
                btn.Content = border;
                ChestSlotsGrid.Children.Add(btn);
            }
        }

        private void RebuildSlotGrid(System.Windows.Controls.Primitives.UniformGrid grid, int startIndex, int count)
        {
            grid.Children.Clear();
            for (int i = 0; i < count; i++)
            {
                int slotIdx = startIndex + i;
                InventorySlot slot = _engine.Inventory.GetSlot(slotIdx);
                bool isPicked = (slotIdx == _selectedBackpackSlotIndex);
                bool isHotbarActive = (slotIdx < InventorySystem.HotbarSize && slotIdx == _engine.Inventory.SelectedIndex);

                Button btn = new Button();
                btn.Height = 46.0;
                btn.Margin = new Thickness(2.0);
                btn.Padding = new Thickness(2.0);
                btn.Focusable = false;
                btn.Cursor = Cursors.Hand;
                btn.Tag = slotIdx;
                btn.Click += OnInventorySlotClick;

                Border contentBorder = new Border();
                contentBorder.CornerRadius = new CornerRadius(4.0);
                contentBorder.BorderThickness = new Thickness(isPicked ? 2.0 : 1.0);
                contentBorder.BorderBrush = isPicked
                    ? new SolidColorBrush(Color.FromRgb(255, 214, 86))
                    : (isHotbarActive
                        ? new SolidColorBrush(Color.FromRgb(110, 198, 255))
                        : new SolidColorBrush(Color.FromArgb(95, 160, 180, 210)));
                contentBorder.Background = isPicked
                    ? new SolidColorBrush(Color.FromRgb(56, 68, 92))
                    : new SolidColorBrush(Color.FromRgb(28, 34, 48));

                if (!slot.IsEmpty)
                {
                    ItemDefinition def = ItemRegistry.Get(slot.ItemType);
                    Grid inner = new Grid();
                    inner.Margin = new Thickness(2.0);

                    Border swatch = new Border();
                    swatch.Width = 14.0;
                    swatch.Height = 14.0;
                    swatch.CornerRadius = new CornerRadius(2.0);
                    swatch.Background = new SolidColorBrush(def.PrimaryColor);
                    swatch.BorderBrush = new SolidColorBrush(def.SecondaryColor);
                    swatch.BorderThickness = new Thickness(1.5);
                    swatch.HorizontalAlignment = HorizontalAlignment.Center;
                    swatch.VerticalAlignment = VerticalAlignment.Top;
                    swatch.Margin = new Thickness(0, 2, 0, 0);

                    TextBlock nameTb = new TextBlock();
                    nameTb.Text = def.DisplayName;
                    nameTb.Foreground = Brushes.White;
                    nameTb.FontSize = 9.0;
                    nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                    nameTb.HorizontalAlignment = HorizontalAlignment.Center;
                    nameTb.VerticalAlignment = VerticalAlignment.Bottom;
                    nameTb.Margin = new Thickness(0, 0, 0, 1);

                    inner.Children.Add(swatch);
                    inner.Children.Add(nameTb);

                    if (slot.Count > 1)
                    {
                        TextBlock cntTb = new TextBlock();
                        cntTb.Text = slot.Count.ToString();
                        cntTb.Foreground = new SolidColorBrush(Color.FromRgb(255, 224, 120));
                        cntTb.FontSize = 9.5;
                        cntTb.FontWeight = FontWeights.Bold;
                        cntTb.HorizontalAlignment = HorizontalAlignment.Right;
                        cntTb.VerticalAlignment = VerticalAlignment.Top;
                        inner.Children.Add(cntTb);
                    }

                    contentBorder.Child = inner;
                    btn.ToolTip = BuildItemTooltip(slot, def);
                }
                else
                {
                    if (slotIdx < InventorySystem.HotbarSize)
                    {
                        TextBlock numTb = new TextBlock();
                        numTb.Text = (slotIdx + 1).ToString();
                        numTb.Foreground = new SolidColorBrush(Color.FromArgb(110, 180, 196, 220));
                        numTb.FontSize = 10.0;
                        numTb.HorizontalAlignment = HorizontalAlignment.Center;
                        numTb.VerticalAlignment = VerticalAlignment.Center;
                        contentBorder.Child = numTb;
                    }
                }

                btn.Template = BuildFlatSlotTemplate();
                btn.Content = contentBorder;
                grid.Children.Add(btn);
            }
        }

        private static ControlTemplate BuildFlatSlotTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            template.VisualTree = cp;
            return template;
        }

        private static string BuildItemTooltip(InventorySlot slot, ItemDefinition def)
        {
            string tip = def.DisplayName;
            if (slot.Count > 1)
            {
                tip += " ×" + slot.Count;
            }
            if (def.MaxDurability > 0)
            {
                tip += string.Format("\n耐久: {0}/{1}  伤害: {2}  效率: {3:0.0}x", slot.Durability, def.MaxDurability, def.AttackDamage, def.MiningSpeedMultiplier);
            }
            if (def.IsFood)
            {
                tip += string.Format("\n食物：恢复饱食 +{0}，生命 +{1}", def.RestoreHunger, def.RestoreHealth);
            }
            return tip;
        }

        private void UpdateSelectedSlotInfo()
        {
            EatSelectedButton.Visibility = Visibility.Collapsed;
            if (_selectedBackpackSlotIndex < 0)
            {
                SelectedSlotInfoText.Text = "提示：点击两个格子可交换/合并物品；将工具或方块移入下方快捷栏即可用 1-9 切换。";
                return;
            }

            InventorySlot slot = _engine.Inventory.GetSlot(_selectedBackpackSlotIndex);
            if (slot.IsEmpty)
            {
                SelectedSlotInfoText.Text = "已选中空槽位，点击另一个非空槽位可将物品移至此处。";
                return;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            string info = string.Format("已选中：{0} ×{1}", def.DisplayName, slot.Count);
            if (def.MaxDurability > 0)
            {
                info += string.Format(" | 耐久 {0}/{1} | 攻击 {2}", slot.Durability, def.MaxDurability, def.AttackDamage);
            }
            if (def.IsFood)
            {
                info += string.Format(" | 饱食+{0} 生命+{1}", def.RestoreHunger, def.RestoreHealth);
                EatSelectedButton.Visibility = Visibility.Visible;
            }
            SelectedSlotInfoText.Text = info;
        }

        private void RebuildRecipeList(bool nearTable)
        {
            RecipeListPanel.Children.Clear();
            bool onlyCraftable = OnlyCraftableCheckBox.IsChecked == true;
            List<CraftingRecipe> recipes = CraftingSystem.GetSortedRecipes(_engine.Inventory, nearTable, _selectedRecipeCategory, onlyCraftable);

            for (int i = 0; i < recipes.Count; i++)
            {
                CraftingRecipe recipe = recipes[i];
                bool canCraft = CraftingSystem.CanCraft(recipe, _engine.Inventory, nearTable);
                bool stationOk = CraftingSystem.IsStationAvailable(recipe.Station, nearTable);
                ItemDefinition outDef = ItemRegistry.Get(recipe.OutputItem);

                Border row = new Border();
                row.Margin = new Thickness(0, 0, 0, 6);
                row.Padding = new Thickness(8, 6, 8, 6);
                row.CornerRadius = new CornerRadius(5);
                row.Background = canCraft
                    ? new SolidColorBrush(Color.FromArgb(205, 32, 58, 46))
                    : new SolidColorBrush(Color.FromArgb(170, 26, 32, 46));
                row.BorderBrush = canCraft
                    ? new SolidColorBrush(Color.FromRgb(94, 214, 132))
                    : new SolidColorBrush(Color.FromArgb(70, 150, 170, 200));
                row.BorderThickness = new Thickness(1);

                DockPanel dock = new DockPanel();

                Button craftBtn = new Button();
                craftBtn.Content = "填入";
                craftBtn.Padding = new Thickness(9, 3, 9, 3);
                craftBtn.FontSize = 11.0;
                craftBtn.FontWeight = FontWeights.Bold;
                craftBtn.Focusable = false;
                craftBtn.Cursor = Cursors.Hand;
                craftBtn.IsEnabled = canCraft;
                craftBtn.Tag = recipe;
                craftBtn.Click += OnCraftRecipeClick;
                craftBtn.Style = (Style)FindResource("HudActionButtonStyle");
                DockPanel.SetDock(craftBtn, Dock.Right);
                dock.Children.Add(craftBtn);

                Border iconSwatch = new Border();
                iconSwatch.Width = 22;
                iconSwatch.Height = 22;
                iconSwatch.CornerRadius = new CornerRadius(3);
                iconSwatch.Margin = new Thickness(0, 0, 8, 0);
                iconSwatch.Background = new SolidColorBrush(outDef.PrimaryColor);
                iconSwatch.BorderBrush = new SolidColorBrush(outDef.SecondaryColor);
                iconSwatch.BorderThickness = new Thickness(1.5);
                iconSwatch.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(iconSwatch, Dock.Left);
                dock.Children.Add(iconSwatch);

                StackPanel textStack = new StackPanel();
                textStack.VerticalAlignment = VerticalAlignment.Center;

                StackPanel topLine = new StackPanel();
                topLine.Orientation = Orientation.Horizontal;

                if (canCraft)
                {
                    TextBlock starTb = new TextBlock();
                    starTb.Text = "★ ";
                    starTb.Foreground = new SolidColorBrush(Color.FromRgb(255, 214, 86));
                    starTb.FontSize = 11.5;
                    starTb.FontWeight = FontWeights.Bold;
                    topLine.Children.Add(starTb);
                }

                TextBlock titleTb = new TextBlock();
                titleTb.Text = string.Format("{0} ×{1}", outDef.DisplayName, recipe.OutputCount);
                titleTb.Foreground = Brushes.White;
                titleTb.FontSize = 12.0;
                titleTb.FontWeight = FontWeights.SemiBold;
                topLine.Children.Add(titleTb);

                TextBlock stationTb = new TextBlock();
                stationTb.Text = " [" + recipe.GetStationLabel() + "]";
                stationTb.Foreground = stationOk
                    ? new SolidColorBrush(Color.FromRgb(126, 224, 152))
                    : new SolidColorBrush(Color.FromRgb(235, 134, 114));
                stationTb.FontSize = 10.5;
                stationTb.VerticalAlignment = VerticalAlignment.Center;
                topLine.Children.Add(stationTb);

                TextBlock ingTb = new TextBlock();
                ingTb.Text = CraftingSystem.FormatIngredientsSummary(recipe, _engine.Inventory);
                ingTb.Foreground = new SolidColorBrush(Color.FromRgb(186, 202, 224));
                ingTb.FontSize = 10.5;
                ingTb.Margin = new Thickness(0, 2, 0, 0);
                ingTb.TextWrapping = TextWrapping.Wrap;

                textStack.Children.Add(topLine);
                textStack.Children.Add(ingTb);
                dock.Children.Add(textStack);

                row.Child = dock;
                RecipeListPanel.Children.Add(row);
            }

            if (RecipeListPanel.Children.Count == 0)
            {
                TextBlock emptyTb = new TextBlock();
                emptyTb.Text = "该分类下暂无可合成配方。可切换到“全部”查看所需材料，或砍树/挖矿/开箱后再来！";
                emptyTb.Foreground = new SolidColorBrush(Color.FromRgb(176, 192, 214));
                emptyTb.FontSize = 11.5;
                emptyTb.TextWrapping = TextWrapping.Wrap;
                emptyTb.Margin = new Thickness(4, 12, 4, 4);
                RecipeListPanel.Children.Add(emptyTb);
            }
        }

        private void OnInventorySlotClick(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null || !(btn.Tag is int))
            {
                return;
            }

            int clickedIndex = (int)btn.Tag;

            if (_activeFurnace != null)
            {
                InventorySlot src = _engine.Inventory.GetSlot(clickedIndex);
                if (!src.IsEmpty)
                {
                    bool inserted = false;
                    if (FurnaceContainer.IsSmeltable(src.ItemType) && !FurnaceContainer.IsFuel(src.ItemType))
                    {
                        inserted = _activeFurnace.TryInsertInput(src);
                    }
                    else if (FurnaceContainer.IsFuel(src.ItemType) && !FurnaceContainer.IsSmeltable(src.ItemType))
                    {
                        inserted = _activeFurnace.TryInsertFuel(src);
                    }
                    else
                    {
                        inserted = _activeFurnace.FuelSlot.IsEmpty
                            ? _activeFurnace.TryInsertFuel(src)
                            : _activeFurnace.TryInsertInput(src);
                        if (!inserted)
                        {
                            inserted = _activeFurnace.TryInsertInput(src) || _activeFurnace.TryInsertFuel(src);
                        }
                    }

                    if (inserted)
                    {
                        RefreshInventoryAndCraftingUi();
                        ViewportCanvas.RequestRedraw();
                        return;
                    }
                }
            }

            if (_activeChest != null)
            {
                InventorySlot src = _engine.Inventory.GetSlot(clickedIndex);
                if (!src.IsEmpty)
                {
                    int stored = _activeChest.AddItem(src.ItemType, src.Count, src.Durability);
                    if (stored > 0)
                    {
                        src.Count -= stored;
                        if (src.Count <= 0)
                        {
                            src.Clear();
                        }
                        RefreshInventoryAndCraftingUi();
                        ViewportCanvas.RequestRedraw();
                        return;
                    }
                }
            }

            if (_selectedBackpackSlotIndex < 0)
            {
                _selectedBackpackSlotIndex = clickedIndex;
            }
            else if (_selectedBackpackSlotIndex == clickedIndex)
            {
                _selectedBackpackSlotIndex = -1;
            }
            else
            {
                _engine.Inventory.SwapOrMergeSlots(_selectedBackpackSlotIndex, clickedIndex);
                _selectedBackpackSlotIndex = -1;
            }

            RefreshInventoryAndCraftingUi();
            ViewportCanvas.RequestRedraw();
        }

        private void OnChestSlotClick(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (_activeChest == null || btn == null || !(btn.Tag is int))
            {
                return;
            }

            int chestIdx = (int)btn.Tag;
            InventorySlot slot = _activeChest.GetSlot(chestIdx);
            if (slot.IsEmpty)
            {
                return;
            }

            int taken = _engine.Inventory.AddItemWithDurability(slot.ItemType, slot.Count, slot.Durability);
            if (taken > 0)
            {
                string itemName = ItemRegistry.Get(slot.ItemType).DisplayName;
                slot.Count -= taken;
                if (slot.Count <= 0)
                {
                    slot.Clear();
                }
                _engine.ShowStatus(string.Format("从箱子获得：{0} ×{1}", itemName, taken));
            }
            else
            {
                _engine.ShowStatus("背包空间已满");
            }

            RefreshInventoryAndCraftingUi();
            ViewportCanvas.RequestRedraw();
        }

        private void OnTakeAllChestClick(object sender, RoutedEventArgs e)
        {
            if (_activeChest == null)
            {
                return;
            }

            int moved = _activeChest.TakeAllInto(_engine.Inventory);
            _engine.ShowStatus(moved > 0 ? string.Format("已从{0}拿走 {1} 格奖励品！", _activeChest.Title, moved) : "箱子已空或背包已满");
            RefreshInventoryAndCraftingUi();
            ViewportCanvas.RequestRedraw();
        }

        private void OnEngineOpenChestRequested(ChestContainer chest)
        {
            OpenInventoryPanel(chest, null);
        }

        private void OnEngineOpenFurnaceRequested(FurnaceContainer furnace)
        {
            OpenInventoryPanel(null, furnace);
        }

        private void OnRecipeCategoryClick(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            string tag = btn != null ? btn.Tag as string : null;
            if (!string.IsNullOrEmpty(tag))
            {
                RecipeCategory parsed;
                if (Enum.TryParse(tag, out parsed))
                {
                    _selectedRecipeCategory = parsed;
                    RefreshInventoryAndCraftingUi();
                }
            }
        }

        private void OnFurnaceInputClick(object sender, RoutedEventArgs e)
        {
            if (_activeFurnace != null)
            {
                WithdrawFurnaceSlot(_activeFurnace.InputSlot);
            }
        }

        private void OnFurnaceFuelClick(object sender, RoutedEventArgs e)
        {
            if (_activeFurnace != null)
            {
                WithdrawFurnaceSlot(_activeFurnace.FuelSlot);
            }
        }

        private void OnFurnaceOutputClick(object sender, RoutedEventArgs e)
        {
            if (_activeFurnace != null)
            {
                WithdrawFurnaceSlot(_activeFurnace.OutputSlot);
            }
        }

        private void WithdrawFurnaceSlot(InventorySlot slot)
        {
            if (slot == null || slot.IsEmpty) return;
            int added = _engine.Inventory.AddItemWithDurability(slot.ItemType, slot.Count, slot.Durability);
            if (added > 0)
            {
                slot.Count -= added;
                if (slot.Count <= 0) slot.Clear();
                RefreshInventoryAndCraftingUi();
                ViewportCanvas.RequestRedraw();
            }
        }

        private void OnFurnaceAutoLoadClick(object sender, RoutedEventArgs e)
        {
            if (_activeFurnace == null) return;
            bool any = false;

            for (int i = 0; i < _engine.Inventory.TotalSlotCount; i++)
            {
                InventorySlot s = _engine.Inventory.GetSlot(i);
                if (s.IsEmpty) continue;
                if (FurnaceContainer.IsSmeltable(s.ItemType) && s.ItemType != ItemType.Wood && _activeFurnace.TryInsertInput(s))
                {
                    any = true;
                }
                else if (FurnaceContainer.IsFuel(s.ItemType) && _activeFurnace.TryInsertFuel(s))
                {
                    any = true;
                }
            }

            _engine.ShowStatus(any ? "已自动装入原料与燃料，熔炉点火！" : "背包中暂无可烧制原料或燃料");
            RefreshInventoryAndCraftingUi();
            ViewportCanvas.RequestRedraw();
        }

        private void OnEatSelectedFromBackpackClick(object sender, RoutedEventArgs e)
        {
            if (_selectedBackpackSlotIndex < 0)
            {
                return;
            }

            InventorySlot slot = _engine.Inventory.GetSlot(_selectedBackpackSlotIndex);
            if (slot.IsEmpty)
            {
                return;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            if (!def.IsFood)
            {
                return;
            }

            slot.Count--;
            if (slot.Count <= 0)
            {
                slot.Clear();
            }

            _engine.Player.EatFood(def);
            _engine.ShowStatus(string.Format("食用 {0}（饱食+{1} 生命+{2}）", def.DisplayName, def.RestoreHunger, def.RestoreHealth));
            RefreshInventoryAndCraftingUi();
            ViewportCanvas.RequestRedraw();
        }

        private void OnCraftRecipeClick(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            CraftingRecipe recipe = btn != null ? btn.Tag as CraftingRecipe : null;
            if (recipe == null)
            {
                return;
            }

            string msg;
            CraftingSystem.TryAutoFillGrid(recipe, _craftingGridSlots, _activeCraftingGridSize, _engine.Inventory, out msg);
            if (!string.IsNullOrEmpty(msg))
            {
                _engine.ShowStatus(msg);
            }
            RefreshInventoryAndCraftingUi();
            ViewportCanvas.RequestRedraw();
        }

        private void OnCraftingGridCellClick(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null || !(btn.Tag is int)) return;
            int cellIdx = (int)btn.Tag;
            InventorySlot cell = _craftingGridSlots[cellIdx];

            if (_selectedBackpackSlotIndex >= 0)
            {
                InventorySlot src = _engine.Inventory.GetSlot(_selectedBackpackSlotIndex);
                if (!src.IsEmpty)
                {
                    ItemDefinition def = ItemRegistry.Get(src.ItemType);
                    if (cell.IsEmpty)
                    {
                        cell.Set(src.ItemType, 1, src.Durability);
                        src.Count--;
                        if (src.Count <= 0)
                        {
                            src.Clear();
                            _selectedBackpackSlotIndex = -1;
                        }
                        RefreshInventoryAndCraftingUi();
                        return;
                    }
                    else if (cell.ItemType == src.ItemType && cell.Count < def.MaxStack)
                    {
                        cell.Count++;
                        src.Count--;
                        if (src.Count <= 0)
                        {
                            src.Clear();
                            _selectedBackpackSlotIndex = -1;
                        }
                        RefreshInventoryAndCraftingUi();
                        return;
                    }
                }
            }

            if (!cell.IsEmpty)
            {
                int added = _engine.Inventory.AddItemWithDurability(cell.ItemType, cell.Count, cell.Durability);
                cell.Count -= added;
                if (cell.Count <= 0) cell.Clear();
                RefreshInventoryAndCraftingUi();
            }
        }

        private void OnCraftingGridCellRightClick(object sender, MouseButtonEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null || !(btn.Tag is int)) return;
            int cellIdx = (int)btn.Tag;
            InventorySlot cell = _craftingGridSlots[cellIdx];
            if (!cell.IsEmpty)
            {
                int added = _engine.Inventory.AddItemWithDurability(cell.ItemType, cell.Count, cell.Durability);
                cell.Count -= added;
                if (cell.Count <= 0) cell.Clear();
                RefreshInventoryAndCraftingUi();
                e.Handled = true;
            }
        }

        private void OnCraftingOutputClick(object sender, RoutedEventArgs e)
        {
            string msg;
            CraftingSystem.TryCraftFromGrid(_craftingGridSlots, _activeCraftingGridSize, _engine.Inventory, out msg);
            if (!string.IsNullOrEmpty(msg))
            {
                _engine.ShowStatus(msg);
            }
            RefreshInventoryAndCraftingUi();
            ViewportCanvas.RequestRedraw();
        }

        private void OnClearCraftingGridClick(object sender, RoutedEventArgs e)
        {
            CraftingSystem.ReturnGridToInventory(_craftingGridSlots, 3, _engine.Inventory);
            RefreshInventoryAndCraftingUi();
        }

        private void OnRecipeFilterChanged(object sender, RoutedEventArgs e)
        {
            RefreshInventoryAndCraftingUi();
        }

        private void OnEngineOpenCraftingRequested()
        {
            OpenInventoryPanel(null, null, true);
        }

        #endregion

        #region 键盘与鼠标输入处理（严格拦截游戏按键，防止事件冒泡到宿主父窗口）

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);

            GameActionKey action = InternationalInputMapper.ResolveAction(e);
            if (action == GameActionKey.None)
            {
                return;
            }

            // 无论游戏处于运行、背包还是暂停态，已识别的游戏按键一律拦截，防止冒泡触发宿主启动器快捷键
            e.Handled = true;

            if (action == GameActionKey.ToggleInventory)
            {
                if (!e.IsRepeat)
                {
                    ToggleInventory();
                }
                return;
            }

            if (action == GameActionKey.TogglePause)
            {
                if (!e.IsRepeat)
                {
                    TogglePause();
                }
                return;
            }

            if (_isInventoryOpen || _engine.RunState != GameRunState.Running)
            {
                return;
            }

            switch (action)
            {
                case GameActionKey.MoveLeft:
                    _input.MoveLeft = true;
                    break;

                case GameActionKey.MoveRight:
                    _input.MoveRight = true;
                    break;

                case GameActionKey.MoveDown:
                    // 吞掉 S / Down 防止父窗口滚动
                    break;

                case GameActionKey.Jump:
                    if (!_input.JumpHeld)
                    {
                        _input.JumpJustPressed = true;
                    }
                    _input.JumpHeld = true;
                    break;

                case GameActionKey.Shift:
                    _input.ShiftHeld = true;
                    break;

                default:
                    int slotIdx = InternationalInputMapper.GetHotbarIndex(action);
                    if (slotIdx >= 0)
                    {
                        _engine.Inventory.SelectSlot(slotIdx);
                    }
                    break;
            }
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            base.OnPreviewKeyUp(e);

            GameActionKey action = InternationalInputMapper.ResolveAction(e);
            if (action == GameActionKey.None)
            {
                return;
            }

            e.Handled = true;

            switch (action)
            {
                case GameActionKey.MoveLeft:
                    _input.MoveLeft = false;
                    break;

                case GameActionKey.MoveRight:
                    _input.MoveRight = false;
                    break;

                case GameActionKey.Jump:
                    _input.JumpHeld = false;
                    break;

                case GameActionKey.Shift:
                    _input.ShiftHeld = false;
                    break;
            }
        }

        private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = true;
        }

        private void OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            InternationalInputMapper.SuppressActiveImeIfPossible();
        }

        private void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _input.ResetAll();
        }

        private void OnViewportMouseMove(object sender, MouseEventArgs e)
        {
            if (_isInventoryOpen)
            {
                return;
            }

            Point pt = e.GetPosition(ViewportCanvas);
            _input.MouseScreenX = pt.X;
            _input.MouseScreenY = pt.Y;
            _input.MouseInsideViewport = true;
        }

        private void OnViewportMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_isInventoryOpen)
            {
                return;
            }

            FocusGameSurface();

            Point pt = e.GetPosition(ViewportCanvas);
            _input.MouseScreenX = pt.X;
            _input.MouseScreenY = pt.Y;
            _input.MouseInsideViewport = true;

            if (e.ChangedButton == MouseButton.Left && TrySelectHotbarByPoint(pt))
            {
                e.Handled = true;
                return;
            }

            if (e.ChangedButton == MouseButton.Left)
            {
                _input.MineHeld = true;
                ViewportCanvas.CaptureMouse();
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                _input.PlaceHeld = true;
                _input.PlaceJustPressed = true;
                ViewportCanvas.CaptureMouse();
                e.Handled = true;
            }
        }

        private void OnViewportMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                _input.MineHeld = false;
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                _input.PlaceHeld = false;
            }

            if (!_input.MineHeld && !_input.PlaceHeld && ViewportCanvas.IsMouseCaptured)
            {
                ViewportCanvas.ReleaseMouseCapture();
            }
        }

        private void OnViewportMouseLeave(object sender, MouseEventArgs e)
        {
            if (!ViewportCanvas.IsMouseCaptured)
            {
                _input.MouseInsideViewport = false;
                _input.MineHeld = false;
                _input.PlaceHeld = false;
            }
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_isInventoryOpen || _engine.RunState != GameRunState.Running)
            {
                return;
            }

            if (e.Delta > 0)
            {
                _engine.Inventory.CycleSelection(-1);
                e.Handled = true;
            }
            else if (e.Delta < 0)
            {
                _engine.Inventory.CycleSelection(1);
                e.Handled = true;
            }
        }

        private bool TrySelectHotbarByPoint(Point pt)
        {
            double w = ViewportCanvas.ActualWidth;
            double h = ViewportCanvas.ActualHeight;
            int count = _engine.Inventory.SlotCount;

            for (int i = 0; i < count; i++)
            {
                Rect slotRect = GameRenderer.GetHotbarSlotRect(i, count, w, h);
                if (slotRect.Contains(pt))
                {
                    _engine.Inventory.SelectSlot(i);
                    return true;
                }
            }

            return false;
        }

        #endregion

        #region 工具栏、存档对话框与浮层事件

        private static void OnShowBuiltInToolbarChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            SandboxGameControl control = d as SandboxGameControl;
            if (control != null)
            {
                control.SyncOverlayAndToolbar();
            }
        }

        private static void OnAutoJumpEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            SandboxGameControl control = d as SandboxGameControl;
            if (control != null)
            {
                control._engine.AutoJumpEnabled = control.AutoJumpEnabled;
                control.SyncOverlayAndToolbar();
            }
        }

        private void OnEngineRunStateChanged(GameRunState state)
        {
            SyncOverlayAndToolbar();
        }

        private void SyncOverlayAndToolbar()
        {
            ToolbarPanel.Visibility = ShowBuiltInToolbar ? Visibility.Visible : Visibility.Collapsed;
            AutoJumpToggleButton.Content = _engine.AutoJumpEnabled ? "自动跳跃：开" : "自动跳跃：关";

            if (_isInventoryOpen && _engine.RunState != GameRunState.GameOver)
            {
                OverlayMask.Visibility = Visibility.Collapsed;
                return;
            }

            switch (_engine.RunState)
            {
                case GameRunState.Running:
                    OverlayMask.Visibility = Visibility.Collapsed;
                    PauseButton.Content = "暂停";
                    break;

                case GameRunState.Paused:
                    OverlayMask.Visibility = Visibility.Visible;
                    OverlayTitleText.Text = "游戏已暂停";
                    OverlaySubtitleText.Text = "按 Esc 或点击“继续游戏”返回世界";
                    OverlayPrimaryButton.Content = "继续游戏";
                    PauseButton.Content = "继续";
                    break;

                case GameRunState.GameOver:
                    CloseInventoryPanel(false);
                    OverlayMask.Visibility = Visibility.Visible;
                    OverlayTitleText.Text = "生命值耗尽";
                    OverlaySubtitleText.Text = "你可以原地重生（保留当前建造地形与背包），或重新开始世界";
                    OverlayPrimaryButton.Content = "安全点重生";
                    PauseButton.Content = "暂停";
                    break;
            }
        }

        private bool SaveWorldWithDialog()
        {
            if (HostSaveHandler != null)
            {
                try
                {
                    string json = ExportWorldJson();
                    bool ok = !string.IsNullOrWhiteSpace(json) && HostSaveHandler(json);
                    _engine.ShowStatus(ok ? "已保存到启动器配置（launcher_config.json）" : "保存到启动器配置失败");
                    ViewportCanvas.RequestRedraw();
                    FocusGameSurface();
                    return ok;
                }
                catch (Exception ex)
                {
                    _engine.ShowStatus("保存失败：" + ex.Message);
                    ViewportCanvas.RequestRedraw();
                    FocusGameSurface();
                    return false;
                }
            }

            bool wasRunning = _engine.RunState == GameRunState.Running && !_isInventoryOpen;
            if (wasRunning)
            {
                _engine.SetPaused(true);
                _input.ResetAll();
            }

            string initialPath = EffectiveSaveFilePath;
            string initialDir = Path.GetDirectoryName(initialPath);
            if (!string.IsNullOrEmpty(initialDir) && !Directory.Exists(initialDir))
            {
                Directory.CreateDirectory(initialDir);
            }

            SaveFileDialog dialog = new SaveFileDialog();
            dialog.Title = "保存 2D 生存世界";
            dialog.Filter = "世界存档 (*.json)|*.json|所有文件 (*.*)|*.*";
            dialog.DefaultExt = ".json";
            dialog.FileName = Path.GetFileName(initialPath);
            if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir))
            {
                dialog.InitialDirectory = initialDir;
            }

            bool saved = false;
            if (dialog.ShowDialog() == true)
            {
                saved = SaveWorld(dialog.FileName);
            }

            if (wasRunning)
            {
                _engine.SetPaused(false);
            }

            SyncOverlayAndToolbar();
            FocusGameSurface();
            return saved;
        }

        private bool LoadWorldWithDialog()
        {
            if (HostLoadHandler != null)
            {
                try
                {
                    string json = HostLoadHandler();
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        _engine.ShowStatus("启动器配置中暂无已保存的世界");
                        ViewportCanvas.RequestRedraw();
                        FocusGameSurface();
                        return false;
                    }

                    bool ok = ImportWorldJson(json);
                    _engine.ShowStatus(ok ? "已从启动器配置读取存档" : "读取启动器存档失败");
                    ViewportCanvas.RequestRedraw();
                    FocusGameSurface();
                    return ok;
                }
                catch (Exception ex)
                {
                    _engine.ShowStatus("读取失败：" + ex.Message);
                    ViewportCanvas.RequestRedraw();
                    FocusGameSurface();
                    return false;
                }
            }

            bool wasRunning = _engine.RunState == GameRunState.Running && !_isInventoryOpen;
            if (wasRunning)
            {
                _engine.SetPaused(true);
                _input.ResetAll();
            }

            string initialPath = EffectiveSaveFilePath;
            string initialDir = Path.GetDirectoryName(initialPath);

            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Title = "加载 2D 生存世界";
            dialog.Filter = "世界存档 (*.json)|*.json|所有文件 (*.*)|*.*";
            if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir))
            {
                dialog.InitialDirectory = initialDir;
            }

            bool loaded = false;
            if (dialog.ShowDialog() == true)
            {
                loaded = LoadWorld(dialog.FileName);
            }
            else if (wasRunning)
            {
                _engine.SetPaused(false);
            }

            SyncOverlayAndToolbar();
            FocusGameSurface();
            return loaded;
        }

        private void OnToggleBackpackClick(object sender, RoutedEventArgs e)
        {
            ToggleInventory();
        }

        private void OnCloseBackpackClick(object sender, RoutedEventArgs e)
        {
            CloseInventoryPanel(true);
        }

        private void OnPauseClick(object sender, RoutedEventArgs e)
        {
            TogglePause();
        }

        private void OnToggleAutoJumpClick(object sender, RoutedEventArgs e)
        {
            AutoJumpEnabled = !AutoJumpEnabled;
            _engine.ShowStatus(AutoJumpEnabled ? "自动跳跃已开启" : "自动跳跃已关闭");
            SyncOverlayAndToolbar();
            ViewportCanvas.RequestRedraw();
        }

        private void OnOverlayPrimaryClick(object sender, RoutedEventArgs e)
        {
            if (_engine.RunState == GameRunState.GameOver)
            {
                _input.ResetAll();
                _engine.RespawnPlayer();
                SyncOverlayAndToolbar();
                ViewportCanvas.RequestRedraw();
                FocusGameSurface();
            }
            else
            {
                Resume();
            }
        }

        private void OnExitGameClick(object sender, RoutedEventArgs e)
        {
            if (AutoFilePersistence)
            {
                TryAutoSaveToSavePath();
            }
            DetachGameLoop();
            _input.ResetAll();
            CloseInventoryPanel(false);
            _isSessionActive = false;

            EventHandler handler = ExitRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnNewWorldClick(object sender, RoutedEventArgs e)
        {
            NewWorld(null);
        }

        private void OnRestartClick(object sender, RoutedEventArgs e)
        {
            RestartWorld();
        }

        private void OnSaveWorldClick(object sender, RoutedEventArgs e)
        {
            SaveWorldWithDialog();
        }

        private void OnLoadWorldClick(object sender, RoutedEventArgs e)
        {
            LoadWorldWithDialog();
        }

        #endregion
    }
}
