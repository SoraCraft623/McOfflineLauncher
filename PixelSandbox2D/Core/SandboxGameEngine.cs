using System;
using System.Collections.Generic;
using System.Windows.Media;
using PixelSandbox2D.Circuit;
using PixelSandbox2D.Entities;
using PixelSandbox2D.Rendering;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Core
{
    /// <summary>
    /// 2D 生存沙盒核心引擎：整合多群系地图、物理/饥饿、工具采矿、背包与工作台合成、生物 AI、赤晶电路、昼夜循环与 JSON 存档。
    /// </summary>
    internal sealed class SandboxGameEngine
    {
        private const double MaxFrameDelta = 0.05;
        private const double FixedStep = 1.0 / 60.0;

        private readonly PlayerPhysics _physics = new PlayerPhysics();
        private readonly Random _seedRandom = new Random();
        private readonly Random _farmRandom = new Random(2026);
        private double _accumulator;
        private double _cropTickAccumulator;
        private double _furnaceParticleTimer;

        public WorldMap Map { get; private set; }
        public PlayerState Player { get; private set; }
        public InventorySystem Inventory { get; private set; }
        public MobManager Mobs { get; private set; }
        public CircuitSimulator Circuit { get; private set; }
        public BlockInteractor Interactor { get; private set; }
        public Camera2D Camera { get; private set; }
        public DayNightCycle DayNight { get; private set; }
        public ParticleSystem Particles { get; private set; }
        public GameRunState RunState { get; private set; }

        public string WorldName { get; set; }
        public string StatusBannerText { get; private set; }
        public double StatusBannerTimer { get; private set; }
        public bool HasBedSpawn { get; private set; }
        public int BedSpawnTileX { get; private set; }
        public int BedSpawnTileY { get; private set; }

        public bool AutoJumpEnabled
        {
            get { return _physics.AutoJumpEnabled; }
            set { _physics.AutoJumpEnabled = value; }
        }

        public BiomeType CurrentBiome
        {
            get
            {
                if (Map == null)
                {
                    return BiomeType.Plains;
                }

                return Map.GetBiome((int)Math.Floor(Player.CenterX));
            }
        }

        public bool IsNearCraftingTable
        {
            get { return Map != null && Map.HasBlockNear(Player.CenterX, Player.CenterY, 5, BlockType.CraftingTable); }
        }

        public bool IsNearFurnace
        {
            get { return Map != null && Map.HasBlockNear(Player.CenterX, Player.CenterY, 5, BlockType.Furnace); }
        }

        public event Action<GameRunState> RunStateChanged;
        public event Action<string> StatusMessageRaised;
        public event Action OpenCraftingRequested;
        public event Action<ChestContainer> OpenChestRequested;
        public event Action<FurnaceContainer> OpenFurnaceRequested;

        public SandboxGameEngine()
        {
            Player = new PlayerState();
            Inventory = new InventorySystem();
            Mobs = new MobManager();
            Circuit = new CircuitSimulator();
            Interactor = new BlockInteractor();
            Camera = new Camera2D(WorldMap.TileSize);
            DayNight = new DayNightCycle();
            Particles = new ParticleSystem();
            WorldName = "Sandbox World";
            RunState = GameRunState.Running;

            NewWorld(null);
        }

        public void SetViewportSize(double width, double height)
        {
            Camera.SetViewportSize(width, height);
            if (Map != null)
            {
                Camera.SnapToTarget(Player.CenterX, Player.CenterY, Map);
            }
        }

        public void NewWorld(int? seed)
        {
            int actualSeed = seed.HasValue ? seed.Value : _seedRandom.Next(1, int.MaxValue);
            Map = WorldGenerator.Generate(WorldMap.DefaultWidth, WorldMap.DefaultHeight, actualSeed);
            WorldName = "World-" + (actualSeed % 10000);

            ResetGameplayForCurrentMap(true);
            ShowStatus(string.Format("空手开局！种子:{0} | 可徒手撸树，或往右进木屋开宝箱", actualSeed));
        }

        public void RestartWorld()
        {
            int currentSeed = Map != null ? Map.Seed : _seedRandom.Next(1, int.MaxValue);
            Map = WorldGenerator.Generate(WorldMap.DefaultWidth, WorldMap.DefaultHeight, currentSeed);
            ResetGameplayForCurrentMap(true);
            ShowStatus("世界已重新开始");
        }

        public void RespawnPlayer()
        {
            if (Map == null)
            {
                NewWorld(null);
                return;
            }

            double spawnX;
            double spawnY;
            if (HasBedSpawn && Map.IsInBounds(BedSpawnTileX, BedSpawnTileY) && BlockRegistry.IsBed(Map.GetBlock(BedSpawnTileX, BedSpawnTileY)))
            {
                spawnX = Clamp(BedSpawnTileX + 0.5, 0.05, Map.Width - Player.Width - 0.05);
                spawnY = Clamp(BedSpawnTileY - Player.Height + 0.95, 0.05, Map.Height - Player.Height - 1.05);
                ShowStatus("已在床边重生点复活");
            }
            else
            {
                WorldGenerator.FindSafeSpawn(Map, Player.Width, Player.Height, out spawnX, out spawnY);
                ShowStatus("已在安全点重生");
            }

            Player.ResetAt(spawnX, spawnY);
            Interactor.Reset();
            Particles.Clear();
            Camera.SnapToTarget(Player.CenterX, Player.CenterY, Map);
            SetRunState(GameRunState.Running);
        }

        public void UseBedAt(int leftX, int y)
        {
            HasBedSpawn = true;
            BedSpawnTileX = leftX;
            BedSpawnTileY = y;

            bool isNightOrDusk = DayNight.GetDaylightFactor() < 0.60;
            if (isNightOrDusk)
            {
                int nextDay = (DayNight.TimeOfDay >= 0.50) ? (DayNight.DayCount + 1) : DayNight.DayCount;
                DayNight.SetState(0.36, nextDay);
                Player.Heal(40);
                Particles.EmitBlockBurst(leftX + 0.5, y - 0.3, Color.FromRgb(255, 224, 106), Color.FromRgb(255, 255, 255), 12);
                ShowStatus("在床上睡至清晨！（已设重生点，生命 +40）");
            }
            else
            {
                if (Player.Health < Player.MaxHealth)
                {
                    Player.Heal(15);
                    Particles.EmitBlockBurst(leftX + 0.5, y - 0.3, Color.FromRgb(126, 226, 146), Color.FromRgb(255, 255, 255), 8);
                    ShowStatus("已设此床为重生点并小憩回血（夜晚右键可睡到天亮）");
                }
                else
                {
                    Particles.EmitBlockBurst(leftX + 0.5, y - 0.3, Color.FromRgb(255, 224, 106), Color.FromRgb(255, 255, 255), 6);
                    ShowStatus("已设此床为重生点（黄昏或夜晚右键可睡到天亮）");
                }
            }
        }

        public bool TryCraftRecipe(CraftingRecipe recipe)
        {
            string message;
            bool ok = CraftingSystem.TryCraft(recipe, Inventory, IsNearCraftingTable, out message);
            if (!string.IsNullOrEmpty(message))
            {
                ShowStatus(message);
            }
            return ok;
        }

        public void SetPaused(bool paused)
        {
            if (RunState == GameRunState.GameOver)
            {
                return;
            }

            SetRunState(paused ? GameRunState.Paused : GameRunState.Running);
            if (paused)
            {
                Interactor.CancelMining();
            }
        }

        public void TogglePause()
        {
            if (RunState == GameRunState.Running)
            {
                SetPaused(true);
            }
            else if (RunState == GameRunState.Paused)
            {
                SetPaused(false);
            }
        }

        public void Update(double deltaSeconds, GameInputState input)
        {
            double clampedDt = Math.Max(0.0, Math.Min(MaxFrameDelta, deltaSeconds));

            if (StatusBannerTimer > 0.0)
            {
                StatusBannerTimer = Math.Max(0.0, StatusBannerTimer - clampedDt);
                if (StatusBannerTimer <= 0.0)
                {
                    StatusBannerText = string.Empty;
                }
            }

            if (RunState != GameRunState.Running)
            {
                if (input != null)
                {
                    input.ConsumeEdgeTriggers();
                }
                return;
            }

            _accumulator += clampedDt;
            int maxSubSteps = 4;
            int steps = 0;

            while (_accumulator >= FixedStep && steps < maxSubSteps)
            {
                StepSimulation(FixedStep, input);
                if (input != null)
                {
                    input.ConsumeEdgeTriggers();
                }

                _accumulator -= FixedStep;
                steps++;
            }

            if (steps == 0 && clampedDt > 0.0)
            {
                Camera.Follow(Player.CenterX, Player.CenterY, Map, clampedDt);
            }
        }

        private void StepSimulation(double dt, GameInputState input)
        {
            GameInputState safeInput = input ?? new GameInputState();

            string physReason;
            int physDamage = _physics.Update(Player, Map, safeInput, dt, out physReason);
            if (physDamage > 0)
            {
                Particles.EmitBlockBurst(
                    Player.X,
                    Player.Y + Player.Height * 0.5,
                    Color.FromRgb(220, 48, 48),
                    Color.FromRgb(255, 130, 130),
                    10);
                ShowStatus(string.Format("{0} -{1} HP", physReason ?? "受伤", physDamage));
            }

            string mobReason;
            string killNotice;
            int mobDamage = Mobs.Update(Map, Player, Inventory, DayNight, Particles, dt, out mobReason, out killNotice);
            if (!string.IsNullOrEmpty(killNotice))
            {
                ShowStatus(killNotice);
            }
            if (mobDamage > 0)
            {
                Particles.EmitBlockBurst(
                    Player.X,
                    Player.Y + Player.Height * 0.4,
                    Color.FromRgb(220, 48, 48),
                    Color.FromRgb(255, 160, 160),
                    9);
                ShowStatus(string.Format("{0} -{1} HP", mobReason ?? "受到攻击", mobDamage));
            }

            if (Player.IsDead)
            {
                Interactor.CancelMining();
                SetRunState(GameRunState.GameOver);
                ShowStatus("生命值耗尽，游戏结束");
                return;
            }

            string interactMsg;
            bool openCrafting;
            bool useBed;
            int bedX;
            int bedY;
            bool openChest;
            int chestX;
            int chestY;
            bool openFurnace;
            int furnaceX;
            int furnaceY;
            Interactor.Update(Map, Player, Inventory, Mobs, Camera, Particles, safeInput, dt,
                out interactMsg, out openCrafting, out useBed, out bedX, out bedY,
                out openChest, out chestX, out chestY, out openFurnace, out furnaceX, out furnaceY);
            if (!string.IsNullOrEmpty(interactMsg))
            {
                ShowStatus(interactMsg);
            }

            if (useBed)
            {
                UseBedAt(bedX, bedY);
            }

            if (openFurnace)
            {
                FurnaceContainer furnace = Map.GetOrCreateFurnace(furnaceX, furnaceY);
                Action<FurnaceContainer> furnaceHandler = OpenFurnaceRequested;
                if (furnaceHandler != null)
                {
                    furnaceHandler(furnace);
                }
            }

            if (openChest)
            {
                BlockType cb = Map.GetBlock(chestX, chestY);
                string defaultTitle = BlockRegistry.IsDispenser(cb)
                    ? "发射器（装入箭矢/方块）"
                    : (BlockRegistry.IsDropper(cb) ? "投掷器（装入待喷射/传输物品）" : "储物箱");
                ChestContainer chest = Map.GetOrCreateChest(chestX, chestY, defaultTitle);
                Action<ChestContainer> chestHandler = OpenChestRequested;
                if (chestHandler != null)
                {
                    chestHandler(chest);
                }
            }

            if (openCrafting)
            {
                Action openHandler = OpenCraftingRequested;
                if (openHandler != null)
                {
                    openHandler();
                }
            }

            UpdateFurnaces(dt);
            UpdateCropGrowth(dt);
            Circuit.Update(Map, Player, Inventory, Mobs, Particles, dt);
            DayNight.Update(dt);
            Particles.Update(dt);
            Camera.Follow(Player.CenterX, Player.CenterY, Map, dt);
        }

        private void UpdateFurnaces(double dt)
        {
            _furnaceParticleTimer += dt;
            bool emitSpark = _furnaceParticleTimer >= 0.35;
            if (emitSpark)
            {
                _furnaceParticleTimer = 0.0;
            }

            foreach (FurnaceContainer f in Map.AllFurnaces)
            {
                bool produced = f.Update(dt);
                if (produced)
                {
                    Particles.EmitBlockBurst(f.TileX, f.TileY - 0.2, Color.FromRgb(255, 224, 110), Color.FromRgb(255, 130, 36), 6);
                }
                else if (emitSpark && f.IsBurning)
                {
                    Particles.EmitBlockBurst(f.TileX, f.TileY + 0.1, Color.FromRgb(255, 152, 36), Color.FromRgb(90, 90, 96), 1);
                }
            }
        }

        private void UpdateCropGrowth(double dt)
        {
            _cropTickAccumulator += dt;
            if (_cropTickAccumulator < 1.5)
            {
                return;
            }

            _cropTickAccumulator -= 1.5;
            bool sunny = DayNight.GetDaylightFactor() > 0.55;

            for (int x = 1; x < Map.Width - 1; x++)
            {
                for (int y = 1; y < Map.Height - 2; y++)
                {
                    BlockType b = Map.GetBlock(x, y);
                    if (b == BlockType.Wheat0 || b == BlockType.Wheat1 || b == BlockType.Wheat2)
                    {
                        if (Map.GetBlock(x, y + 1) != BlockType.Farmland)
                        {
                            continue;
                        }

                        bool lit = sunny || Map.HasBlockNear(x + 0.5, y + 0.5, 5, BlockType.Torch) || Map.HasBlockNear(x + 0.5, y + 0.5, 5, BlockType.RedstoneLamp);
                        double growChance = lit ? 0.16 : 0.05;
                        if (_farmRandom.NextDouble() < growChance)
                        {
                            Map.SetBlock(x, y, (BlockType)((int)b + 1));
                        }
                    }
                }
            }
        }

        public WorldSaveData CreateSaveData()
        {
            int[] itemIds;
            int[] counts;
            int[] durabilities;
            Inventory.ExportSlots(out itemIds, out counts, out durabilities);

            IList<MobEntity> mobList = Mobs.Mobs;
            int[] mobTypes = new int[mobList.Count];
            double[] mobXs = new double[mobList.Count];
            double[] mobYs = new double[mobList.Count];
            int[] mobHps = new int[mobList.Count];
            for (int i = 0; i < mobList.Count; i++)
            {
                mobTypes[i] = (int)mobList[i].Type;
                mobXs[i] = mobList[i].X;
                mobYs[i] = mobList[i].Y;
                mobHps[i] = mobList[i].Health;
            }

            return new WorldSaveData
            {
                Version = WorldSaveService.CurrentFormatVersion,
                WorldName = WorldName,
                Seed = Map.Seed,
                Width = Map.Width,
                Height = Map.Height,
                BlocksRle = Map.EncodeRle(),
                WallsRle = Map.EncodeWallsRle(),
                BiomesRle = Map.EncodeBiomesRle(),
                PlayerX = Player.X,
                PlayerY = Player.Y,
                PlayerHealth = Player.Health,
                PlayerHunger = Player.Hunger,
                PlayerFacing = Player.FacingDirection,
                HasBedSpawn = HasBedSpawn,
                BedSpawnX = BedSpawnTileX,
                BedSpawnY = BedSpawnTileY,
                TimeOfDay = DayNight.TimeOfDay,
                DayCount = DayNight.DayCount,
                InventoryItemIds = itemIds,
                InventoryCounts = counts,
                InventoryDurabilities = durabilities,
                SelectedSlot = Inventory.SelectedIndex,
                MobTypes = mobTypes,
                MobXs = mobXs,
                MobYs = mobYs,
                MobHealths = mobHps,
                Chests = ExportChests(),
                Furnaces = ExportFurnaces(),
                SavedAtUtc = DateTime.UtcNow.ToString("o")
            };
        }

        private FurnaceSaveData[] ExportFurnaces()
        {
            List<FurnaceSaveData> list = new List<FurnaceSaveData>();
            foreach (FurnaceContainer f in Map.AllFurnaces)
            {
                list.Add(new FurnaceSaveData
                {
                    X = f.TileX,
                    Y = f.TileY,
                    InputItemId = (int)f.InputSlot.ItemType,
                    InputCount = f.InputSlot.Count,
                    FuelItemId = (int)f.FuelSlot.ItemType,
                    FuelCount = f.FuelSlot.Count,
                    OutputItemId = (int)f.OutputSlot.ItemType,
                    OutputCount = f.OutputSlot.Count,
                    BurnTimeRemaining = f.BurnTimeRemaining,
                    BurnTimeTotal = f.BurnTimeTotal,
                    SmeltProgress = f.SmeltProgress
                });
            }
            return list.ToArray();
        }

        private ChestSaveData[] ExportChests()
        {
            List<ChestSaveData> list = new List<ChestSaveData>();
            foreach (ChestContainer c in Map.AllChests)
            {
                int[] ids;
                int[] cnts;
                int[] durs;
                c.ExportSlots(out ids, out cnts, out durs);
                list.Add(new ChestSaveData
                {
                    X = c.TileX,
                    Y = c.TileY,
                    Title = c.Title,
                    ItemIds = ids,
                    Counts = cnts,
                    Durabilities = durs
                });
            }
            return list.ToArray();
        }

        public void LoadSaveData(WorldSaveData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException("data");
            }

            WorldMap loadedMap = WorldMap.DecodeRle(data.BlocksRle, data.WallsRle, data.BiomesRle, data.Width, data.Height, data.Seed);
            if (data.Chests != null)
            {
                for (int i = 0; i < data.Chests.Length; i++)
                {
                    ChestSaveData cs = data.Chests[i];
                    if (cs == null) continue;
                    ChestContainer chest = new ChestContainer(cs.X, cs.Y, cs.Title);
                    chest.ImportSlots(cs.ItemIds, cs.Counts, cs.Durabilities);
                    loadedMap.SetChest(chest);
                }
            }
            if (data.Furnaces != null)
            {
                for (int i = 0; i < data.Furnaces.Length; i++)
                {
                    FurnaceSaveData fs = data.Furnaces[i];
                    if (fs == null) continue;
                    FurnaceContainer fc = new FurnaceContainer(fs.X, fs.Y);
                    if (ItemRegistry.IsValidItemByte(fs.InputItemId) && fs.InputCount > 0) fc.InputSlot.Set((ItemType)fs.InputItemId, fs.InputCount, 0);
                    if (ItemRegistry.IsValidItemByte(fs.FuelItemId) && fs.FuelCount > 0) fc.FuelSlot.Set((ItemType)fs.FuelItemId, fs.FuelCount, 0);
                    if (ItemRegistry.IsValidItemByte(fs.OutputItemId) && fs.OutputCount > 0) fc.OutputSlot.Set((ItemType)fs.OutputItemId, fs.OutputCount, 0);
                    fc.BurnTimeRemaining = fs.BurnTimeRemaining;
                    fc.BurnTimeTotal = fs.BurnTimeTotal;
                    fc.SmeltProgress = fs.SmeltProgress;
                    loadedMap.SetFurnace(fc);
                }
            }
            Map = loadedMap;
            WorldName = string.IsNullOrWhiteSpace(data.WorldName) ? "Loaded World" : data.WorldName;

            double px = Clamp(data.PlayerX, 0.05, Map.Width - Player.Width - 0.05);
            double py = Clamp(data.PlayerY, 0.05, Map.Height - Player.Height - 1.05);

            Player.ResetAt(px, py);
            Player.SetHealth(data.PlayerHealth > 0 ? data.PlayerHealth : Player.MaxHealth);
            Player.SetHunger(data.Version >= 2 ? data.PlayerHunger : Player.MaxHunger);
            Player.FacingDirection = data.PlayerFacing < 0 ? -1 : 1;
            HasBedSpawn = data.HasBedSpawn;
            BedSpawnTileX = data.BedSpawnX;
            BedSpawnTileY = data.BedSpawnY;

            if (data.InventoryItemIds != null && data.InventoryCounts != null)
            {
                Inventory.ImportSlots(data.InventoryItemIds, data.InventoryCounts, data.InventoryDurabilities, data.SelectedSlot);
            }
            else
            {
                Inventory.ResetDefaultStarterKit();
            }

            Mobs.Clear();
            if (data.MobTypes != null && data.MobXs != null && data.MobYs != null)
            {
                int n = Math.Min(data.MobTypes.Length, Math.Min(data.MobXs.Length, data.MobYs.Length));
                for (int i = 0; i < n; i++)
                {
                    if (data.MobTypes[i] >= 0 && data.MobTypes[i] <= 6)
                    {
                        double mx = Clamp(data.MobXs[i], 0.05, Map.Width - 1.25);
                        double my = Clamp(data.MobYs[i], 0.05, Map.Height - 2.8);
                        MobEntity mob = MobEntity.Create((MobType)data.MobTypes[i], mx, my);
                        if (data.MobHealths != null && i < data.MobHealths.Length && data.MobHealths[i] > 0)
                        {
                            mob.Health = Math.Min(mob.MaxHealth, data.MobHealths[i]);
                        }
                        Mobs.Mobs.Add(mob);
                    }
                }
            }
            else
            {
                Mobs.SpawnInitialWildlife(Map, Player);
            }

            DayNight.SetState(data.TimeOfDay, data.DayCount);
            Circuit.Reset();
            Interactor.Reset();
            Particles.Clear();
            _accumulator = 0.0;

            Camera.SnapToTarget(Player.CenterX, Player.CenterY, Map);
            SetRunState(Player.IsDead ? GameRunState.GameOver : GameRunState.Running);
            ShowStatus(string.Format("已加载世界：{0}", WorldName));
        }

        public void ShowStatus(string message)
        {
            StatusBannerText = message ?? string.Empty;
            StatusBannerTimer = 3.0;
            Action<string> handler = StatusMessageRaised;
            if (handler != null)
            {
                handler(StatusBannerText);
            }
        }

        private void ResetGameplayForCurrentMap(bool resetInventoryAndTime)
        {
            double spawnX;
            double spawnY;
            WorldGenerator.FindSafeSpawn(Map, Player.Width, Player.Height, out spawnX, out spawnY);

            Player.ResetAt(spawnX, spawnY);
            if (resetInventoryAndTime)
            {
                Inventory.ResetDefaultStarterKit();
                DayNight.Reset();
                HasBedSpawn = false;
                BedSpawnTileX = 0;
                BedSpawnTileY = 0;
            }

            Mobs.SpawnInitialWildlife(Map, Player);
            Circuit.Reset();
            Interactor.Reset();
            Particles.Clear();
            _accumulator = 0.0;
            _cropTickAccumulator = 0.0;

            Camera.SnapToTarget(Player.CenterX, Player.CenterY, Map);
            SetRunState(GameRunState.Running);
        }

        private void SetRunState(GameRunState next)
        {
            if (RunState == next)
            {
                return;
            }

            RunState = next;
            Action<GameRunState> handler = RunStateChanged;
            if (handler != null)
            {
                handler(RunState);
            }
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min)
            {
                return min;
            }

            if (value > max)
            {
                return max;
            }

            return value;
        }
    }
}
