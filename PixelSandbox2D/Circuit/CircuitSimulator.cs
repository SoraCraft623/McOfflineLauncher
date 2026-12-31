using System;
using System.Collections.Generic;
using System.Windows.Media;
using PixelSandbox2D.Core;
using PixelSandbox2D.Entities;
using PixelSandbox2D.Rendering;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Circuit
{
    /// <summary>
    /// 单个赤晶中继器的延迟状态（1~4 电路刻，单向放大至 15 格强充能）。
    /// </summary>
    internal sealed class RepeaterState
    {
        public int DelayTicks { get; set; }
        public byte QueueMask { get; set; }
        public bool IsOutputting { get; set; }

        public RepeaterState()
        {
            DelayTicks = 1;
            QueueMask = 0;
            IsOutputting = false;
        }

        public void CycleDelay()
        {
            DelayTicks++;
            if (DelayTicks > 4)
            {
                DelayTicks = 1;
            }
        }
    }

    /// <summary>
    /// 2D 赤晶电路引擎（10 Hz 电路刻，0~15 信号衰减、强/弱充能、赤晶火把非门、中继器 1-4 刻延迟、赤晶灯、自动门、普通/粘性活塞、发射器与投掷器）。
    /// </summary>
    internal sealed class CircuitSimulator
    {
        public const double CircuitTickInterval = 0.10; // 标准 10 Hz 电路刻（每刻 0.1 秒）
        private const int MaxPistonPushBlocks = 6;

        private double _tickAccumulator;
        private readonly HashSet<long> _poweredDoors = new HashSet<long>();
        private readonly HashSet<long> _poweredDispensers = new HashSet<long>();
        private readonly HashSet<long> _activePlates = new HashSet<long>();

        public void Reset()
        {
            _tickAccumulator = 0.0;
            _poweredDoors.Clear();
            _poweredDispensers.Clear();
            _activePlates.Clear();
        }

        public void Update(WorldMap map, PlayerState player, InventorySystem playerInventory, MobManager mobs, ParticleSystem particles, double dt)
        {
            if (map == null)
            {
                return;
            }

            _tickAccumulator += dt;
            if (_tickAccumulator < CircuitTickInterval)
            {
                return;
            }

            while (_tickAccumulator >= CircuitTickInterval)
            {
                _tickAccumulator -= CircuitTickInterval;
                StepCircuitTick(map, player, playerInventory, mobs, particles);
            }
        }

        public void StepCircuitTick(WorldMap map, PlayerState player, MobManager mobs)
        {
            StepCircuitTick(map, player, null, mobs, null);
        }

        public void StepCircuitTick(WorldMap map, PlayerState player, InventorySystem playerInventory, MobManager mobs, ParticleSystem particles)
        {
            int w = map.Width;
            int h = map.Height;

            byte[,] wirePower = new byte[w, h];
            byte[,] strongSolidPower = new byte[w, h];
            byte[,] weakSolidPower = new byte[w, h];

            _activePlates.Clear();

            // 1. 收集所有电源（拉杆、被踩踏的压力板、亮起的赤晶火把、处于输出态的中继器）
            Queue<int> queueX = new Queue<int>(64);
            Queue<int> queueY = new Queue<int>(64);

            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    BlockType b = map.GetBlock(x, y);
                    if (b == BlockType.LeverOn)
                    {
                        EmitSourcePower(map, x, y, 15, wirePower, strongSolidPower, queueX, queueY, true);
                    }
                    else if (b == BlockType.PressurePlate)
                    {
                        if (IsEntityOnTile(x, y, player, mobs))
                        {
                            _activePlates.Add(MakeKey(x, y));
                            EmitSourcePower(map, x, y, 15, wirePower, strongSolidPower, queueX, queueY, true);
                        }
                    }
                    else if (b == BlockType.RedstoneTorch)
                    {
                        wirePower[x, y] = 15;
                        EnqueueNeighborsForWire(map, x, y, 15, wirePower, queueX, queueY);
                        if (map.IsInBounds(x, y - 1) && IsConductiveSolid(map.GetBlock(x, y - 1)))
                        {
                            strongSolidPower[x, y - 1] = 15;
                            EnqueueNeighborsForWire(map, x, y - 1, 15, wirePower, queueX, queueY);
                        }
                    }
                    else if (BlockRegistry.IsRepeater(b))
                    {
                        RepeaterState rep = map.GetOrCreateRepeater(x, y);
                        if (rep.IsOutputting)
                        {
                            wirePower[x, y] = 15;
                            int outX = (b == BlockType.RepeaterRight) ? (x + 1) : (x - 1);
                            if (map.IsInBounds(outX, y))
                            {
                                BlockType outB = map.GetBlock(outX, y);
                                if (outB == BlockType.RedstoneWire)
                                {
                                    if (15 > wirePower[outX, y])
                                    {
                                        wirePower[outX, y] = 15;
                                        queueX.Enqueue(outX);
                                        queueY.Enqueue(y);
                                    }
                                }
                                else if (IsConductiveSolid(outB))
                                {
                                    strongSolidPower[outX, y] = 15;
                                    EnqueueNeighborsForWire(map, outX, y, 15, wirePower, queueX, queueY);
                                }
                            }
                        }
                    }
                }
            }

            // 2. BFS 传播赤晶线信号（每格衰减 1，支持 2D 上下左右 + 1 格对角爬坡连线）
            while (queueX.Count > 0)
            {
                int cx = queueX.Dequeue();
                int cy = queueY.Dequeue();
                byte curP = wirePower[cx, cy];
                if (curP <= 1)
                {
                    continue;
                }

                byte nextP = (byte)(curP - 1);

                TryPropagateToWire(map, cx - 1, cy, nextP, wirePower, queueX, queueY);
                TryPropagateToWire(map, cx + 1, cy, nextP, wirePower, queueX, queueY);
                TryPropagateToWire(map, cx, cy - 1, nextP, wirePower, queueX, queueY);
                TryPropagateToWire(map, cx, cy + 1, nextP, wirePower, queueX, queueY);

                if (!map.IsSolid(cx, cy - 1))
                {
                    TryPropagateToWire(map, cx - 1, cy - 1, nextP, wirePower, queueX, queueY);
                    TryPropagateToWire(map, cx + 1, cy - 1, nextP, wirePower, queueX, queueY);
                }
                if (!map.IsSolid(cx - 1, cy))
                {
                    TryPropagateToWire(map, cx - 1, cy + 1, nextP, wirePower, queueX, queueY);
                }
                if (!map.IsSolid(cx + 1, cy))
                {
                    TryPropagateToWire(map, cx + 1, cy + 1, nextP, wirePower, queueX, queueY);
                }
            }

            // 3. 赤晶线向邻接实体方块传递弱充能
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    if (map.GetBlock(x, y) == BlockType.RedstoneWire && wirePower[x, y] > 0)
                    {
                        byte wp = wirePower[x, y];
                        MarkWeakSolid(map, x - 1, y, wp, weakSolidPower);
                        MarkWeakSolid(map, x + 1, y, wp, weakSolidPower);
                        MarkWeakSolid(map, x, y - 1, wp, weakSolidPower);
                        MarkWeakSolid(map, x, y + 1, wp, weakSolidPower);
                    }
                }
            }

            // 4. 写回地图能量网格
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    byte p = Math.Max(wirePower[x, y], Math.Max(strongSolidPower[x, y], weakSolidPower[x, y]));
                    BlockType b = map.GetBlock(x, y);
                    if (b == BlockType.RedstoneLamp && p == 0)
                    {
                        if (HasAdjacentPower(map, x, y, wirePower, strongSolidPower, weakSolidPower))
                        {
                            p = 15;
                        }
                    }
                    map.SetPower(x, y, p);
                }
            }

            // 5. 更新有状态器件
            UpdateStatefulDevices(map, player, playerInventory, mobs, particles, wirePower, strongSolidPower, weakSolidPower);
        }

        public bool IsPlatePressed(int x, int y)
        {
            return _activePlates.Contains(MakeKey(x, y));
        }

        private void UpdateStatefulDevices(
            WorldMap map,
            PlayerState player,
            InventorySystem playerInventory,
            MobManager mobs,
            ParticleSystem particles,
            byte[,] wirePower,
            byte[,] strongSolidPower,
            byte[,] weakSolidPower)
        {
            int w = map.Width;
            int h = map.Height;

            List<int> torchToggleX = new List<int>();
            List<int> torchToggleY = new List<int>();
            List<BlockType> torchNext = new List<BlockType>();

            List<int> pistonX = new List<int>();
            List<int> pistonY = new List<int>();
            List<bool> pistonWantExtend = new List<bool>();

            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    BlockType b = map.GetBlock(x, y);

                    // 5a. 赤晶火把非门反转逻辑
                    if (b == BlockType.RedstoneTorch || b == BlockType.RedstoneTorchOff)
                    {
                        bool attachedPowered = IsSolidTilePowered(map, x, y + 1, strongSolidPower, weakSolidPower)
                            || IsSolidTilePowered(map, x - 1, y, strongSolidPower, weakSolidPower)
                            || IsSolidTilePowered(map, x + 1, y, strongSolidPower, weakSolidPower);

                        BlockType desired = attachedPowered ? BlockType.RedstoneTorchOff : BlockType.RedstoneTorch;
                        if (desired != b)
                        {
                            torchToggleX.Add(x);
                            torchToggleY.Add(y);
                            torchNext.Add(desired);
                        }
                    }
                    // 5b. 中继器 1~4 刻延迟移位队列
                    else if (BlockRegistry.IsRepeater(b))
                    {
                        RepeaterState rep = map.GetOrCreateRepeater(x, y);
                        int inX = (b == BlockType.RepeaterRight) ? (x - 1) : (x + 1);
                        bool inputHigh = IsTileDeliveringPower(map, inX, y, wirePower, strongSolidPower, weakSolidPower);

                        rep.QueueMask = (byte)((rep.QueueMask << 1) | (inputHigh ? 1 : 0));
                        int bitIndex = Math.Max(0, rep.DelayTicks - 1);
                        rep.IsOutputting = ((rep.QueueMask >> bitIndex) & 1) != 0;
                    }
                    // 5c. 电路自动开关门
                    else if (BlockRegistry.IsDoorBottom(b))
                    {
                        bool doorPowered = HasAdjacentPower(map, x, y, wirePower, strongSolidPower, weakSolidPower)
                            || HasAdjacentPower(map, x, y - 1, wirePower, strongSolidPower, weakSolidPower);
                        long key = MakeKey(x, y);
                        bool wasPowered = _poweredDoors.Contains(key);

                        if (doorPowered && !wasPowered)
                        {
                            _poweredDoors.Add(key);
                            map.SetBlock(x, y, BlockType.DoorOpenBottom);
                            if (map.IsInBounds(x, y - 1) && BlockRegistry.IsDoor(map.GetBlock(x, y - 1)))
                            {
                                map.SetBlock(x, y - 1, BlockType.DoorOpenTop);
                            }
                        }
                        else if (!doorPowered && wasPowered)
                        {
                            _poweredDoors.Remove(key);
                            map.SetBlock(x, y, BlockType.DoorClosedBottom);
                            if (map.IsInBounds(x, y - 1) && BlockRegistry.IsDoor(map.GetBlock(x, y - 1)))
                            {
                                map.SetBlock(x, y - 1, BlockType.DoorClosedTop);
                            }
                        }
                    }
                    // 5d. 活塞 / 粘性活塞伸缩检测
                    else if (BlockRegistry.IsPiston(b))
                    {
                        bool powered = HasAdjacentPower(map, x, y, wirePower, strongSolidPower, weakSolidPower);
                        pistonX.Add(x);
                        pistonY.Add(y);
                        pistonWantExtend.Add(powered);
                    }
                    // 5e. 发射器与投掷器（上升沿触发）
                    else if (BlockRegistry.IsCircuitContainer(b))
                    {
                        bool powered = HasAdjacentPower(map, x, y, wirePower, strongSolidPower, weakSolidPower);
                        long key = MakeKey(x, y);
                        bool wasPowered = _poweredDispensers.Contains(key);

                        if (powered && !wasPowered)
                        {
                            _poweredDispensers.Add(key);
                            TriggerDispenserOrDropper(map, x, y, b, player, playerInventory, mobs, particles);
                        }
                        else if (!powered && wasPowered)
                        {
                            _poweredDispensers.Remove(key);
                        }
                    }
                }
            }

            for (int i = 0; i < torchToggleX.Count; i++)
            {
                map.SetBlock(torchToggleX[i], torchToggleY[i], torchNext[i]);
            }

            for (int i = 0; i < pistonX.Count; i++)
            {
                ApplyPistonAction(map, pistonX[i], pistonY[i], pistonWantExtend[i]);
            }
        }

        private static void ApplyPistonAction(WorldMap map, int px, int py, bool wantExtend)
        {
            BlockType pBlock = map.GetBlock(px, py);
            if (!BlockRegistry.IsPiston(pBlock))
            {
                return;
            }

            bool isSticky = BlockRegistry.IsStickyPiston(pBlock);
            int dir = (pBlock == BlockType.PistonRight || pBlock == BlockType.StickyPistonRight) ? 1 : -1;
            int headX = px + dir;
            if (!map.IsInBounds(headX, py))
            {
                return;
            }

            BlockType headType = isSticky ? BlockType.StickyPistonHead : BlockType.PistonHead;
            bool isExtended = BlockRegistry.IsPistonHead(map.GetBlock(headX, py));

            if (wantExtend && !isExtended)
            {
                int pushCount = 0;
                for (int step = 1; step <= MaxPistonPushBlocks + 1; step++)
                {
                    int tx = px + dir * step;
                    if (!map.IsInBounds(tx, py))
                    {
                        return;
                    }

                    BlockType cur = map.GetBlock(tx, py);
                    if (cur == BlockType.Air)
                    {
                        for (int k = pushCount; k >= 1; k--)
                        {
                            int srcX = px + dir * k;
                            int dstX = px + dir * (k + 1);
                            map.SetBlock(dstX, py, map.GetBlock(srcX, py));
                        }
                        map.SetBlock(headX, py, headType);
                        return;
                    }

                    if (!BlockRegistry.IsPistonMovable(cur) || pushCount >= MaxPistonPushBlocks)
                    {
                        return;
                    }

                    pushCount++;
                }
            }
            else if (!wantExtend && isExtended)
            {
                map.SetBlock(headX, py, BlockType.Air);

                if (isSticky)
                {
                    int pullX = px + dir * 2;
                    if (map.IsInBounds(pullX, py))
                    {
                        BlockType pullBlock = map.GetBlock(pullX, py);
                        if (pullBlock != BlockType.Air && BlockRegistry.IsPistonMovable(pullBlock))
                        {
                            map.SetBlock(headX, py, pullBlock);
                            map.SetBlock(pullX, py, BlockType.Air);
                        }
                    }
                }
            }
        }

        private static void TriggerDispenserOrDropper(
            WorldMap map,
            int x,
            int y,
            BlockType block,
            PlayerState player,
            InventorySystem playerInventory,
            MobManager mobs,
            ParticleSystem particles)
        {
            ChestContainer container = map.GetChest(x, y);
            if (container == null || container.IsEmpty())
            {
                return;
            }

            bool isDispenser = BlockRegistry.IsDispenser(block);
            int dir = (block == BlockType.DispenserRight || block == BlockType.DropperRight) ? 1 : -1;
            int outX = x + dir;
            if (!map.IsInBounds(outX, y))
            {
                return;
            }

            InventorySlot src = null;
            for (int i = 0; i < ChestContainer.SlotCount; i++)
            {
                InventorySlot s = container.GetSlot(i);
                if (!s.IsEmpty)
                {
                    src = s;
                    break;
                }
            }

            if (src == null)
            {
                return;
            }

            ItemType item = src.ItemType;
            int itemDur = src.Durability;
            ItemDefinition def = ItemRegistry.Get(item);

            if (isDispenser)
            {
                if (item == ItemType.Arrow && mobs != null)
                {
                    src.Count--;
                    if (src.Count <= 0) src.Clear();
                    mobs.SpawnArrow(x + 0.5 + dir * 0.65, y + 0.45, dir * 13.5, -1.0, 20, false);
                    if (particles != null)
                    {
                        particles.EmitBlockBurst(outX, y, Color.FromRgb(220, 224, 232), Color.FromRgb(160, 166, 174), 4);
                    }
                    return;
                }

                if (def.IsPlaceableBlock && map.GetBlock(outX, y) == BlockType.Air)
                {
                    src.Count--;
                    if (src.Count <= 0) src.Clear();
                    map.SetBlock(outX, y, def.PlacesBlock);
                    if (particles != null)
                    {
                        particles.EmitBlockBurst(outX, y, def.PrimaryColor, def.SecondaryColor, 5);
                    }
                    return;
                }
            }

            BlockType frontBlock = map.GetBlock(outX, y);
            if (frontBlock == BlockType.Chest || BlockRegistry.IsCircuitContainer(frontBlock))
            {
                ChestContainer dstChest = map.GetOrCreateChest(outX, y, "储物箱");
                if (dstChest.AddItem(item, 1, itemDur) > 0)
                {
                    src.Count--;
                    if (src.Count <= 0) src.Clear();
                    if (particles != null) particles.EmitBlockBurst(outX, y, def.PrimaryColor, def.SecondaryColor, 3);
                }
                return;
            }

            if (frontBlock == BlockType.Furnace)
            {
                FurnaceContainer dstFurnace = map.GetOrCreateFurnace(outX, y);
                InventorySlot oneItem = new InventorySlot();
                oneItem.Set(item, 1, itemDur);
                bool inserted = FurnaceContainer.IsSmeltable(item)
                    ? dstFurnace.TryInsertInput(oneItem)
                    : dstFurnace.TryInsertFuel(oneItem);
                if (inserted)
                {
                    src.Count--;
                    if (src.Count <= 0) src.Clear();
                    if (particles != null) particles.EmitBlockBurst(outX, y, Color.FromRgb(255, 192, 86), def.PrimaryColor, 3);
                }
                return;
            }

            src.Count--;
            if (src.Count <= 0) src.Clear();
            if (player != null && playerInventory != null)
            {
                double distToOut = Math.Sqrt(Math.Pow(player.CenterX - (outX + 0.5), 2) + Math.Pow(player.CenterY - (y + 0.5), 2));
                if (distToOut <= 4.5)
                {
                    playerInventory.AddItemWithDurability(item, 1, itemDur);
                }
            }
            if (particles != null)
            {
                particles.EmitBlockBurst(outX, y, def.PrimaryColor, def.SecondaryColor, 6);
            }
        }

        private static void EmitSourcePower(
            WorldMap map,
            int x,
            int y,
            byte power,
            byte[,] wirePower,
            byte[,] strongSolidPower,
            Queue<int> qx,
            Queue<int> qy,
            bool strongPowerNeighbors)
        {
            wirePower[x, y] = power;
            EnqueueNeighborsForWire(map, x, y, power, wirePower, qx, qy);

            if (strongPowerNeighbors)
            {
                int[] dx = new int[] { -1, 1, 0, 0 };
                int[] dy = new int[] { 0, 0, -1, 1 };
                for (int i = 0; i < 4; i++)
                {
                    int nx = x + dx[i];
                    int ny = y + dy[i];
                    if (map.IsInBounds(nx, ny) && IsConductiveSolid(map.GetBlock(nx, ny)))
                    {
                        if (power > strongSolidPower[nx, ny])
                        {
                            strongSolidPower[nx, ny] = power;
                        }
                        EnqueueNeighborsForWire(map, nx, ny, power, wirePower, qx, qy);
                    }
                }
            }
        }

        private static void EnqueueNeighborsForWire(WorldMap map, int x, int y, byte power, byte[,] wirePower, Queue<int> qx, Queue<int> qy)
        {
            TryPropagateToWire(map, x - 1, y, power, wirePower, qx, qy);
            TryPropagateToWire(map, x + 1, y, power, wirePower, qx, qy);
            TryPropagateToWire(map, x, y - 1, power, wirePower, qx, qy);
            TryPropagateToWire(map, x, y + 1, power, wirePower, qx, qy);
        }

        private static void TryPropagateToWire(WorldMap map, int nx, int ny, byte power, byte[,] wirePower, Queue<int> qx, Queue<int> qy)
        {
            if (!map.IsInBounds(nx, ny) || power == 0)
            {
                return;
            }

            if (map.GetBlock(nx, ny) == BlockType.RedstoneWire && power > wirePower[nx, ny])
            {
                wirePower[nx, ny] = power;
                qx.Enqueue(nx);
                qy.Enqueue(ny);
            }
        }

        private static void MarkWeakSolid(WorldMap map, int nx, int ny, byte power, byte[,] weakSolidPower)
        {
            if (map.IsInBounds(nx, ny) && IsConductiveSolid(map.GetBlock(nx, ny)) && power > weakSolidPower[nx, ny])
            {
                weakSolidPower[nx, ny] = power;
            }
        }

        private static bool IsConductiveSolid(BlockType type)
        {
            return BlockRegistry.IsSolid(type)
                && !BlockRegistry.IsDoor(type)
                && !BlockRegistry.IsPiston(type)
                && !BlockRegistry.IsPistonHead(type)
                && !BlockRegistry.IsCircuitContainer(type);
        }

        private static bool IsSolidTilePowered(WorldMap map, int x, int y, byte[,] strongSolid, byte[,] weakSolid)
        {
            if (!map.IsInBounds(x, y)) return false;
            return strongSolid[x, y] > 0 || weakSolid[x, y] > 0;
        }

        private static bool IsTileDeliveringPower(WorldMap map, int x, int y, byte[,] wirePower, byte[,] strongSolid, byte[,] weakSolid)
        {
            if (!map.IsInBounds(x, y)) return false;
            return wirePower[x, y] > 0 || strongSolid[x, y] > 0 || weakSolid[x, y] > 0;
        }

        private static bool HasAdjacentPower(WorldMap map, int x, int y, byte[,] wirePower, byte[,] strongSolid, byte[,] weakSolid)
        {
            return IsTileDeliveringPower(map, x - 1, y, wirePower, strongSolid, weakSolid)
                || IsTileDeliveringPower(map, x + 1, y, wirePower, strongSolid, weakSolid)
                || IsTileDeliveringPower(map, x, y - 1, wirePower, strongSolid, weakSolid)
                || IsTileDeliveringPower(map, x, y + 1, wirePower, strongSolid, weakSolid);
        }

        private static bool IsEntityOnTile(int tx, int ty, PlayerState player, MobManager mobs)
        {
            if (player != null && !player.IsDead && player.IntersectsTile(tx, ty))
            {
                return true;
            }

            if (mobs != null)
            {
                IList<MobEntity> list = mobs.Mobs;
                for (int i = 0; i < list.Count; i++)
                {
                    MobEntity m = list[i];
                    if ((m.X + m.Width) > tx && m.X < (tx + 1.0) && (m.Y + m.Height) > ty && m.Y < (ty + 1.0))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static long MakeKey(int x, int y)
        {
            return (((long)x) << 32) ^ (uint)y;
        }
    }
}
