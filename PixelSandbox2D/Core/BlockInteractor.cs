using System;
using PixelSandbox2D.Circuit;
using PixelSandbox2D.Entities;
using PixelSandbox2D.Rendering;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Core
{
    /// <summary>
    /// 双层世界鼠标交互系统：
    /// 左键：攻击生物 / 挖掘前景方块或门 / 持锤(或按住 Shift)拆除第二层背景墙；
    /// 右键：开关木门、打开工作台/熔炉/箱子、食用食物、拉弓射箭、切换电路器件、放置前景方块或背景墙。
    /// </summary>
    internal sealed class BlockInteractor
    {
        public const double MaxReachTiles = 5.5;
        private const double PlaceRepeatInterval = 0.18;
        private const double MiningParticleInterval = 0.11;

        private readonly Random _rng = new Random();

        public int HoverTileX { get; private set; }
        public int HoverTileY { get; private set; }
        public bool HasHoverTarget { get; private set; }
        public bool IsHoverInRange { get; private set; }

        public bool IsMining { get; private set; }
        public bool IsMiningWall { get; private set; }
        public int MiningTileX { get; private set; }
        public int MiningTileY { get; private set; }
        public double MiningProgress { get; private set; }

        private double _placeCooldown;
        private double _miningParticleTimer;

        public BlockInteractor()
        {
            Reset();
        }

        public void Reset()
        {
            HoverTileX = -1;
            HoverTileY = -1;
            HasHoverTarget = false;
            IsHoverInRange = false;
            CancelMining();
            _placeCooldown = 0.0;
            _miningParticleTimer = 0.0;
        }

        public void CancelMining()
        {
            IsMining = false;
            IsMiningWall = false;
            MiningTileX = -1;
            MiningTileY = -1;
            MiningProgress = 0.0;
        }

        public void Update(
            WorldMap map,
            PlayerState player,
            InventorySystem inventory,
            MobManager mobs,
            Camera2D camera,
            ParticleSystem particles,
            GameInputState input,
            double dt,
            out string statusFeedback,
            out bool requestOpenCrafting,
            out bool requestUseBed,
            out int bedTileX,
            out int bedTileY,
            out bool requestOpenChest,
            out int chestTileX,
            out int chestTileY,
            out bool requestOpenFurnace,
            out int furnaceTileX,
            out int furnaceTileY)
        {
            statusFeedback = null;
            requestOpenCrafting = false;
            requestUseBed = false;
            bedTileX = -1;
            bedTileY = -1;
            requestOpenChest = false;
            chestTileX = -1;
            chestTileY = -1;
            requestOpenFurnace = false;
            furnaceTileX = -1;
            furnaceTileY = -1;

            if (_placeCooldown > 0.0)
            {
                _placeCooldown = Math.Max(0.0, _placeCooldown - dt);
            }

            if (player.IsDead || !input.MouseInsideViewport)
            {
                HasHoverTarget = false;
                IsHoverInRange = false;
                CancelMining();
                player.IsSwinging = false;
                return;
            }

            double cursorWorldX = (input.MouseScreenX + camera.X) / camera.TileSize;
            double cursorWorldY = (input.MouseScreenY + camera.Y) / camera.TileSize;
            int tx = (int)Math.Floor(cursorWorldX);
            int ty = (int)Math.Floor(cursorWorldY);

            HasHoverTarget = map.IsInBounds(tx, ty);
            HoverTileX = tx;
            HoverTileY = ty;

            // 1. 左键优先检测近战攻击生物
            if (input.MineHeld && mobs != null)
            {
                string combatMsg;
                if (mobs.TryPlayerAttack(cursorWorldX, cursorWorldY, player, inventory, particles, out combatMsg))
                {
                    CancelMining();
                    statusFeedback = combatMsg;
                    return;
                }
            }

            // 2. 右键食用手持食物 或 手持弓拉弓射箭（消耗背包中的 1 支箭）
            if (input.PlaceJustPressed && !input.MineHeld)
            {
                ItemDefinition heldDef = ItemRegistry.Get(inventory.SelectedSlot.ItemType);
                if (heldDef.ToolCategory == ToolCategory.Bow && mobs != null)
                {
                    if (player.AttackCooldown <= 0.0)
                    {
                        if (inventory.TryRemoveItem(ItemType.Arrow, 1))
                        {
                            double startX = player.CenterX;
                            double startY = player.EyeY;
                            double aimDx = cursorWorldX - startX;
                            double aimDy = cursorWorldY - startY;
                            double aimDist = Math.Max(0.25, Math.Sqrt(aimDx * aimDx + aimDy * aimDy));
                            double arrowSpeed = 15.0;

                            mobs.SpawnArrow(
                                startX + (aimDx / aimDist) * 0.45,
                                startY + (aimDy / aimDist) * 0.45,
                                (aimDx / aimDist) * arrowSpeed,
                                (aimDy / aimDist) * arrowSpeed - 1.2,
                                24,
                                false);

                            player.FacingDirection = (aimDx >= 0.0) ? 1 : -1;
                            player.AttackCooldown = 0.42;
                            player.IsSwinging = true;
                            player.SwingPhase = 1.0;
                            player.AddExertion(0.35);

                            bool bowBroke = inventory.DamageSelectedTool(1);
                            statusFeedback = bowBroke ? "射出箭矢（弓耐久耗尽损坏）" : string.Format("射出箭矢（剩余箭：{0}）", inventory.GetTotalCount(ItemType.Arrow));
                            _placeCooldown = PlaceRepeatInterval;
                        }
                        else
                        {
                            statusFeedback = "背包中没有【箭】，请先合成箭或击败骷髅获取";
                            _placeCooldown = PlaceRepeatInterval;
                        }
                    }
                    return;
                }

                if (heldDef.IsFood && (player.Hunger < player.MaxHunger || player.Health < player.MaxHealth))
                {
                    ItemDefinition eaten;
                    if (inventory.TryConsumeSelectedFood(out eaten))
                    {
                        player.EatFood(eaten);
                        particles.EmitBlockBurst(player.X, player.Y + 0.4, eaten.PrimaryColor, eaten.SecondaryColor, 6);
                        statusFeedback = string.Format("食用 {0}（饱食+{1} 生命+{2}）", eaten.DisplayName, eaten.RestoreHunger, eaten.RestoreHealth);
                        _placeCooldown = PlaceRepeatInterval;
                        return;
                    }
                }
            }

            if (!HasHoverTarget)
            {
                IsHoverInRange = false;
                CancelMining();
                player.IsSwinging = false;
                return;
            }

            double dx = (tx + 0.5) - player.CenterX;
            double dy = (ty + 0.5) - player.EyeY;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            IsHoverInRange = distance <= MaxReachTiles;

            if (!IsHoverInRange)
            {
                CancelMining();
                player.IsSwinging = false;
                return;
            }

            if ((input.MineHeld || input.PlaceJustPressed) && Math.Abs(dx) > 0.15)
            {
                player.FacingDirection = dx >= 0.0 ? 1 : -1;
            }

            // 3. 右键交互：开关木门 / 睡觉与设重生点(床) / 打开箱子 / 打开熔炉 / 切换拉杆 / 调中继器 / 锄地 / 打开工作台
            if (input.PlaceJustPressed && !input.MineHeld)
            {
                BlockType clickedBlock = map.GetBlock(tx, ty);
                if (BlockRegistry.IsDoor(clickedBlock))
                {
                    statusFeedback = ToggleDoorAt(map, player, particles, tx, ty);
                    _placeCooldown = PlaceRepeatInterval;
                    return;
                }

                if (BlockRegistry.IsBed(clickedBlock))
                {
                    int leftX;
                    int rightX;
                    map.GetBedHorizontalBounds(tx, ty, out leftX, out rightX);
                    requestUseBed = true;
                    bedTileX = leftX;
                    bedTileY = ty;
                    _placeCooldown = PlaceRepeatInterval;
                    return;
                }

                if (clickedBlock == BlockType.Chest || BlockRegistry.IsCircuitContainer(clickedBlock))
                {
                    requestOpenChest = true;
                    chestTileX = tx;
                    chestTileY = ty;
                    _placeCooldown = PlaceRepeatInterval;
                    return;
                }

                if (clickedBlock == BlockType.Furnace)
                {
                    requestOpenFurnace = true;
                    furnaceTileX = tx;
                    furnaceTileY = ty;
                    _placeCooldown = PlaceRepeatInterval;
                    return;
                }

                if (clickedBlock == BlockType.LeverOff || clickedBlock == BlockType.LeverOn)
                {
                    bool turnOn = (clickedBlock == BlockType.LeverOff);
                    map.SetBlock(tx, ty, turnOn ? BlockType.LeverOn : BlockType.LeverOff);
                    statusFeedback = turnOn ? "拉杆：已开启（输出赤晶信号 15）" : "拉杆：已关闭";
                    _placeCooldown = PlaceRepeatInterval;
                    return;
                }

                if (BlockRegistry.IsRepeater(clickedBlock))
                {
                    RepeaterState rep = map.GetOrCreateRepeater(tx, ty);
                    rep.CycleDelay();
                    statusFeedback = string.Format("赤晶中继器延迟：{0} 档（{1:0.0} 秒）", rep.DelayTicks, rep.DelayTicks * 0.1);
                    _placeCooldown = PlaceRepeatInterval;
                    return;
                }

                if (clickedBlock == BlockType.CraftingTable)
                {
                    requestOpenCrafting = true;
                    return;
                }

                ItemDefinition heldItem = ItemRegistry.Get(inventory.SelectedSlot.ItemType);
                if (heldItem.ToolCategory == ToolCategory.Hoe
                    && (clickedBlock == BlockType.Grass || clickedBlock == BlockType.Dirt)
                    && map.IsInBounds(tx, ty - 1)
                    && map.GetBlock(tx, ty - 1) == BlockType.Air)
                {
                    map.SetBlock(tx, ty, BlockType.Farmland);
                    BlockDefinition farmDef = BlockRegistry.Get(BlockType.Farmland);
                    particles.EmitBlockBurst(tx, ty, farmDef.PrimaryColor, farmDef.SecondaryColor, 6);
                    bool broke = inventory.DamageSelectedTool(1);
                    statusFeedback = broke ? "已开垦耕地（锄头耐久耗尽损坏）" : "已开垦耕地（右键种植小麦种子）";
                    _placeCooldown = PlaceRepeatInterval;
                    return;
                }
            }

            // 4. 左键挖掘
            if (input.MineHeld)
            {
                ItemDefinition held = ItemRegistry.Get(inventory.SelectedSlot.ItemType);
                BlockType fgBlock = map.GetBlock(tx, ty);
                WallType bgWall = map.GetWall(tx, ty);

                bool isBackgroundTree = (fgBlock == BlockType.Air && WallRegistry.IsTree(bgWall));
                bool wantWallMining = (held.ToolCategory == ToolCategory.Hammer)
                    || (input.ShiftHeld && fgBlock == BlockType.Air)
                    || isBackgroundTree;

                if (wantWallMining && bgWall != WallType.None)
                {
                    UpdateWallMining(map, player, inventory, particles, tx, ty, dt, out statusFeedback);
                }
                else
                {
                    UpdateBlockMining(map, player, inventory, particles, tx, ty, dt, out statusFeedback);
                }
            }
            else
            {
                CancelMining();
                player.IsSwinging = false;
            }

            // 5. 右键放置
            if ((input.PlaceJustPressed || (input.PlaceHeld && _placeCooldown <= 0.0)) && !input.MineHeld)
            {
                if (TryPlaceSelected(map, player, inventory, particles, tx, ty))
                {
                    _placeCooldown = PlaceRepeatInterval;
                    player.SwingPhase = 0.0;
                }
            }
        }

        public bool CanPlaceAt(WorldMap map, PlayerState player, InventorySystem inventory, int tx, int ty)
        {
            if (!map.IsInBounds(tx, ty) || !inventory.CanPlaceSelected())
            {
                return false;
            }

            ItemDefinition held = ItemRegistry.Get(inventory.SelectedSlot.ItemType);

            if (held.IsPlaceableWall)
            {
                WallType existing = map.GetWall(tx, ty);
                return (existing == WallType.None || WallRegistry.IsTree(existing)) && map.HasWallOrSolidSupport(tx, ty);
            }

            if (held.PlacesDoor)
            {
                int bottomY;
                return TryResolveDoorPlacement(map, player, tx, ty, out bottomY);
            }

            if (held.PlacesBed)
            {
                int leftX;
                return TryResolveBedPlacement(map, tx, ty, out leftX);
            }

            if (!held.IsPlaceableBlock)
            {
                return false;
            }

            if (map.GetBlock(tx, ty) != BlockType.Air)
            {
                return false;
            }

            if (held.PlacesBlock == BlockType.Wheat0)
            {
                return map.IsInBounds(tx, ty + 1) && map.GetBlock(tx, ty + 1) == BlockType.Farmland;
            }

            if (held.PlacesBlock == BlockType.PressurePlate || BlockRegistry.IsRepeater(held.PlacesBlock))
            {
                return map.IsInBounds(tx, ty + 1) && map.IsSolid(tx, ty + 1);
            }

            BlockDefinition toPlace = BlockRegistry.Get(held.PlacesBlock);
            if (toPlace.IsSolid && player.IntersectsTile(tx, ty))
            {
                return false;
            }

            return map.HasWallOrSolidSupport(tx, ty);
        }

        private string ToggleDoorAt(WorldMap map, PlayerState player, ParticleSystem particles, int tx, int ty)
        {
            BlockType b = map.GetBlock(tx, ty);
            int topY;
            int bottomY;
            map.GetDoorVerticalBounds(tx, ty, out topY, out bottomY);

            if (!map.IsInBounds(tx, topY) || !map.IsInBounds(tx, bottomY))
            {
                return null;
            }

            if (BlockRegistry.IsDoorClosed(b))
            {
                map.SetBlock(tx, topY, BlockType.DoorOpenTop);
                map.SetBlock(tx, bottomY, BlockType.DoorOpenBottom);
                BlockDefinition def = BlockRegistry.Get(BlockType.DoorOpenBottom);
                particles.EmitBlockBurst(tx, bottomY, def.PrimaryColor, def.AccentColor, 3);
                return "打开木门";
            }
            else
            {
                if (player.IntersectsTile(tx, topY) || player.IntersectsTile(tx, bottomY))
                {
                    return "请先离开门口再关闭木门";
                }

                map.SetBlock(tx, topY, BlockType.DoorClosedTop);
                map.SetBlock(tx, bottomY, BlockType.DoorClosedBottom);
                BlockDefinition def = BlockRegistry.Get(BlockType.DoorClosedBottom);
                particles.EmitBlockBurst(tx, bottomY, def.PrimaryColor, def.SecondaryColor, 3);
                return "关闭木门";
            }
        }

        private static bool TryResolveDoorPlacement(WorldMap map, PlayerState player, int tx, int ty, out int bottomY)
        {
            int[] candidates = new int[] { ty, ty + 1 };
            for (int i = 0; i < candidates.Length; i++)
            {
                int by = candidates[i];
                int topY = by - 1;
                if (!map.IsInBounds(tx, by) || !map.IsInBounds(tx, topY))
                {
                    continue;
                }

                if (map.GetBlock(tx, by) != BlockType.Air || map.GetBlock(tx, topY) != BlockType.Air)
                {
                    continue;
                }

                if (!map.IsSolid(tx, by + 1))
                {
                    continue;
                }

                if (player.IntersectsTile(tx, by) || player.IntersectsTile(tx, topY))
                {
                    continue;
                }

                bottomY = by;
                return true;
            }

            bottomY = ty;
            return false;
        }

        private static bool TryResolveBedPlacement(WorldMap map, int tx, int ty, out int leftX)
        {
            int[] candidates = new int[] { tx, tx - 1 };
            for (int i = 0; i < candidates.Length; i++)
            {
                int lx = candidates[i];
                int rx = lx + 1;
                if (!map.IsInBounds(lx, ty) || !map.IsInBounds(rx, ty))
                {
                    continue;
                }

                if (map.GetBlock(lx, ty) != BlockType.Air || map.GetBlock(rx, ty) != BlockType.Air)
                {
                    continue;
                }

                if (!map.IsSolid(lx, ty + 1) || !map.IsSolid(rx, ty + 1))
                {
                    continue;
                }

                leftX = lx;
                return true;
            }

            leftX = tx;
            return false;
        }

        private void UpdateWallMining(
            WorldMap map,
            PlayerState player,
            InventorySystem inventory,
            ParticleSystem particles,
            int tx,
            int ty,
            double dt,
            out string feedback)
        {
            feedback = null;
            WallType wall = map.GetWall(tx, ty);
            if (wall == WallType.None)
            {
                CancelMining();
                player.IsSwinging = false;
                return;
            }

            WallDefinition wallDef = WallRegistry.Get(wall);
            player.IsSwinging = true;
            player.SwingPhase += dt * 14.0;

            if (!IsMining || !IsMiningWall || MiningTileX != tx || MiningTileY != ty)
            {
                IsMining = true;
                IsMiningWall = true;
                MiningTileX = tx;
                MiningTileY = ty;
                MiningProgress = 0.0;
                _miningParticleTimer = 0.0;
            }

            ItemDefinition held = ItemRegistry.Get(inventory.SelectedSlot.ItemType);
            double speed = 0.85;
            if (wall == WallType.TreeTrunk && held.ToolCategory == ToolCategory.Axe)
            {
                speed = held.MiningSpeedMultiplier;
            }
            else if (wall == WallType.TreeTrunk || wall == WallType.TreeLeaves)
            {
                speed = 1.0;
            }
            else if (held.ToolCategory == ToolCategory.Hammer)
            {
                speed = held.MiningSpeedMultiplier;
            }

            double duration = Math.Max(0.08, wallDef.HardnessSeconds / speed);
            MiningProgress += dt / duration;

            _miningParticleTimer += dt;
            if (_miningParticleTimer >= MiningParticleInterval)
            {
                _miningParticleTimer = 0.0;
                particles.EmitBlockBurst(tx, ty, wallDef.PrimaryColor, wallDef.SecondaryColor, 2);
            }

            if (MiningProgress >= 1.0)
            {
                map.SetWall(tx, ty, WallType.None);
                player.AddExertion(0.15);
                if (wallDef.DropItem != ItemType.None)
                {
                    inventory.AddItem(wallDef.DropItem, 1);
                }

                if (wall == WallType.TreeLeaves && _rng.NextDouble() < 0.25)
                {
                    inventory.AddItem(ItemType.Apple, 1);
                    feedback = "从树叶中获得了 苹果 ×1";
                }

                bool shouldWearTool = (held.ToolCategory == ToolCategory.Hammer && !wallDef.IsNaturalTree)
                    || (held.ToolCategory == ToolCategory.Axe && wall == WallType.TreeTrunk);
                if (shouldWearTool && inventory.DamageSelectedTool(1))
                {
                    feedback = "工具耐久耗尽已损坏";
                }

                particles.EmitBlockBurst(tx, ty, wallDef.PrimaryColor, wallDef.SecondaryColor, 8);
                CancelMining();
            }
        }

        private void UpdateBlockMining(
            WorldMap map,
            PlayerState player,
            InventorySystem inventory,
            ParticleSystem particles,
            int tx,
            int ty,
            double dt,
            out string feedback)
        {
            feedback = null;
            BlockType targetBlock = map.GetBlock(tx, ty);
            BlockDefinition blockDef = BlockRegistry.Get(targetBlock);

            if (targetBlock == BlockType.Air || !blockDef.IsBreakable || map.IsBedrockBoundary(ty))
            {
                CancelMining();
                player.IsSwinging = false;
                return;
            }

            player.IsSwinging = true;
            player.SwingPhase += dt * 14.0;

            if (!IsMining || IsMiningWall || MiningTileX != tx || MiningTileY != ty)
            {
                IsMining = true;
                IsMiningWall = false;
                MiningTileX = tx;
                MiningTileY = ty;
                MiningProgress = 0.0;
                _miningParticleTimer = 0.0;
            }

            ItemDefinition heldTool = ItemRegistry.Get(inventory.SelectedSlot.ItemType);
            double speedMultiplier = 1.0;
            bool properToolMatch = (blockDef.PreferredTool != ToolCategory.None && heldTool.ToolCategory == blockDef.PreferredTool);
            if (properToolMatch)
            {
                speedMultiplier = heldTool.MiningSpeedMultiplier;
            }
            else if (blockDef.RequiredHarvestTier > 0)
            {
                speedMultiplier = 0.45;
            }

            double hardness = Math.Max(0.08, blockDef.HardnessSeconds / speedMultiplier);
            MiningProgress += dt / hardness;

            _miningParticleTimer += dt;
            if (_miningParticleTimer >= MiningParticleInterval)
            {
                _miningParticleTimer = 0.0;
                particles.EmitBlockBurst(tx, ty, blockDef.PrimaryColor, blockDef.SecondaryColor, 2);
            }

            if (MiningProgress >= 1.0)
            {
                if (BlockRegistry.IsDoor(targetBlock))
                {
                    map.BreakDoorAt(tx, ty);
                }
                else if (BlockRegistry.IsBed(targetBlock))
                {
                    map.BreakBedAt(tx, ty);
                }
                else if (targetBlock == BlockType.Chest || BlockRegistry.IsCircuitContainer(targetBlock))
                {
                    ChestContainer brokenChest = map.RemoveChest(tx, ty);
                    if (brokenChest != null)
                    {
                        int looted = brokenChest.TakeAllInto(inventory);
                        if (looted > 0)
                        {
                            feedback = string.Format("拆开容器并收取了其中 {0} 格物品", looted);
                        }
                    }
                    map.SetBlock(tx, ty, BlockType.Air);
                }
                else if (targetBlock == BlockType.Furnace)
                {
                    FurnaceContainer brokenFurnace = map.RemoveFurnace(tx, ty);
                    if (brokenFurnace != null)
                    {
                        brokenFurnace.DumpAllInto(inventory);
                    }
                    map.SetBlock(tx, ty, BlockType.Air);
                }
                else if (BlockRegistry.IsRepeater(targetBlock))
                {
                    map.RemoveRepeater(tx, ty);
                    map.SetBlock(tx, ty, BlockType.Air);
                }
                else if (BlockRegistry.IsPiston(targetBlock))
                {
                    int dir = (targetBlock == BlockType.PistonRight || targetBlock == BlockType.StickyPistonRight) ? 1 : -1;
                    if (map.IsInBounds(tx + dir, ty) && BlockRegistry.IsPistonHead(map.GetBlock(tx + dir, ty)))
                    {
                        map.SetBlock(tx + dir, ty, BlockType.Air);
                    }
                    map.SetBlock(tx, ty, BlockType.Air);
                }
                else
                {
                    map.SetBlock(tx, ty, BlockType.Air);
                }

                if (targetBlock == BlockType.Farmland && map.IsInBounds(tx, ty - 1) && BlockRegistry.IsWheat(map.GetBlock(tx, ty - 1)))
                {
                    map.SetBlock(tx, ty - 1, BlockType.Air);
                    inventory.AddItem(ItemType.WheatSeeds, 1);
                }

                player.AddExertion(0.25);

                bool canHarvest = (blockDef.RequiredHarvestTier == 0)
                    || (properToolMatch && heldTool.HarvestTier >= blockDef.RequiredHarvestTier);

                if (canHarvest)
                {
                    if (targetBlock == BlockType.RedstoneOre)
                    {
                        inventory.AddItem(ItemType.RedstoneDust, 3);
                        feedback = "开采赤晶矿，获得 赤晶粉 ×3";
                    }
                    else if (targetBlock == BlockType.Wheat3)
                    {
                        inventory.AddItem(ItemType.Wheat, 1);
                        inventory.AddItem(ItemType.WheatSeeds, 2);
                        feedback = "收获成熟小麦！获得 小麦 ×1 + 小麦种子 ×2";
                    }
                    else if (blockDef.DropItem != ItemType.None)
                    {
                        inventory.AddItem(blockDef.DropItem, 1);
                    }

                    if (targetBlock == BlockType.Grass && _rng.NextDouble() < 0.35)
                    {
                        inventory.AddItem(ItemType.WheatSeeds, 1);
                        feedback = "从草皮中发现了 小麦种子 ×1";
                    }
                    else if ((targetBlock == BlockType.Stone || targetBlock == BlockType.Dirt) && _rng.NextDouble() < 0.22)
                    {
                        inventory.AddItem(ItemType.Flint, 1);
                        feedback = "挖掘发现了 燧石 ×1";
                    }
                    else if (targetBlock == BlockType.Leaves && _rng.NextDouble() < 0.25)
                    {
                        inventory.AddItem(ItemType.Apple, 1);
                        feedback = "从树叶中获得了 苹果 ×1";
                    }
                }
                else
                {
                    string tierName = GetTierRequirementName(blockDef.RequiredHarvestTier);
                    feedback = string.Format("挖掘{0}需要{1}才能采集掉落物", blockDef.DisplayName, tierName);
                }

                if (inventory.DamageSelectedTool(1))
                {
                    feedback = "工具耐久耗尽已损坏";
                }

                particles.EmitBlockBurst(tx, ty, blockDef.PrimaryColor, blockDef.AccentColor, 10);
                CancelMining();
            }
        }

        private bool TryPlaceSelected(
            WorldMap map,
            PlayerState player,
            InventorySystem inventory,
            ParticleSystem particles,
            int tx,
            int ty)
        {
            if (!CanPlaceAt(map, player, inventory, tx, ty))
            {
                return false;
            }

            ItemDefinition held = ItemRegistry.Get(inventory.SelectedSlot.ItemType);

            if (held.IsPlaceableWall)
            {
                WallType placedWall;
                if (!inventory.TryConsumeSelectedWall(out placedWall))
                {
                    return false;
                }

                map.SetWall(tx, ty, placedWall);
                WallDefinition wDef = WallRegistry.Get(placedWall);
                particles.EmitBlockBurst(tx, ty, wDef.PrimaryColor, wDef.SecondaryColor, 4);
                return true;
            }

            if (held.PlacesDoor)
            {
                int bottomY;
                if (!TryResolveDoorPlacement(map, player, tx, ty, out bottomY))
                {
                    return false;
                }

                if (!inventory.TryConsumeSelectedDoor())
                {
                    return false;
                }

                map.PlaceDoor(tx, bottomY);
                BlockDefinition dDef = BlockRegistry.Get(BlockType.DoorClosedBottom);
                particles.EmitBlockBurst(tx, bottomY, dDef.PrimaryColor, dDef.SecondaryColor, 6);
                return true;
            }

            if (held.PlacesBed)
            {
                int leftX;
                if (!TryResolveBedPlacement(map, tx, ty, out leftX))
                {
                    return false;
                }

                if (!inventory.TryConsumeSelectedBed())
                {
                    return false;
                }

                map.PlaceBed(leftX, ty);
                BlockDefinition bDef = BlockRegistry.Get(BlockType.BedLeft);
                particles.EmitBlockBurst(leftX + 0.5, ty, bDef.PrimaryColor, bDef.SecondaryColor, 6);
                return true;
            }

            BlockType placedType;
            if (!inventory.TryConsumeSelectedBlock(out placedType))
            {
                return false;
            }

            if (placedType == BlockType.RepeaterRight && player.FacingDirection < 0)
            {
                placedType = BlockType.RepeaterLeft;
            }
            else if (placedType == BlockType.PistonRight && player.FacingDirection < 0)
            {
                placedType = BlockType.PistonLeft;
            }
            else if (placedType == BlockType.StickyPistonRight && player.FacingDirection < 0)
            {
                placedType = BlockType.StickyPistonLeft;
            }
            else if (placedType == BlockType.DispenserRight && player.FacingDirection < 0)
            {
                placedType = BlockType.DispenserLeft;
            }
            else if (placedType == BlockType.DropperRight && player.FacingDirection < 0)
            {
                placedType = BlockType.DropperLeft;
            }

            map.SetBlock(tx, ty, placedType);

            if (placedType == BlockType.Chest)
            {
                map.GetOrCreateChest(tx, ty, "储物箱");
            }
            else if (BlockRegistry.IsDispenser(placedType))
            {
                map.GetOrCreateChest(tx, ty, "发射器（装入箭矢/方块）");
            }
            else if (BlockRegistry.IsDropper(placedType))
            {
                map.GetOrCreateChest(tx, ty, "投掷器（装入待喷射/传输物品）");
            }
            else if (placedType == BlockType.Furnace)
            {
                map.GetOrCreateFurnace(tx, ty);
            }
            else if (BlockRegistry.IsRepeater(placedType))
            {
                map.GetOrCreateRepeater(tx, ty);
            }

            if (BlockRegistry.IsSolid(placedType) && map.IsInBounds(tx, ty + 1) && map.GetBlock(tx, ty + 1) == BlockType.Grass)
            {
                map.SetBlock(tx, ty + 1, BlockType.Dirt);
            }

            BlockDefinition def = BlockRegistry.Get(placedType);
            particles.EmitBlockBurst(tx, ty, def.PrimaryColor, def.SecondaryColor, 5);
            return true;
        }

        private static string GetTierRequirementName(int tier)
        {
            switch (tier)
            {
                case 1: return "木镐或更高级镐";
                case 2: return "石镐或更高级镐";
                case 3: return "铁镐或钻石镐";
                default: return "更高级工具";
            }
        }
    }
}
