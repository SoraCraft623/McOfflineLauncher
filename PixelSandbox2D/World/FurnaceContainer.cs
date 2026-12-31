using System;
using PixelSandbox2D.Core;

namespace PixelSandbox2D.World
{
    /// <summary>
    /// 真实实时燃烧的熔炉容器：含原料槽、燃料槽、成品槽、火焰余量与烧制进度。
    /// </summary>
    internal sealed class FurnaceContainer
    {
        public const double SmeltDurationSeconds = 4.0;

        public int TileX { get; private set; }
        public int TileY { get; private set; }

        public InventorySlot InputSlot { get; private set; }
        public InventorySlot FuelSlot { get; private set; }
        public InventorySlot OutputSlot { get; private set; }

        public double BurnTimeRemaining { get; set; }
        public double BurnTimeTotal { get; set; }
        public double SmeltProgress { get; set; }

        public bool IsBurning
        {
            get { return BurnTimeRemaining > 0.0; }
        }

        public double BurnRatio
        {
            get { return BurnTimeTotal > 0.0 ? Math.Max(0.0, Math.Min(1.0, BurnTimeRemaining / BurnTimeTotal)) : 0.0; }
        }

        public double SmeltRatio
        {
            get { return Math.Max(0.0, Math.Min(1.0, SmeltProgress / SmeltDurationSeconds)); }
        }

        public FurnaceContainer(int tileX, int tileY)
        {
            TileX = tileX;
            TileY = tileY;
            InputSlot = new InventorySlot();
            FuelSlot = new InventorySlot();
            OutputSlot = new InventorySlot();
        }

        public static ItemType GetSmeltOutput(ItemType input)
        {
            switch (input)
            {
                case ItemType.RawIron: return ItemType.IronIngot;
                case ItemType.RawGold: return ItemType.GoldIngot;
                case ItemType.RawMeat: return ItemType.CookedMeat;
                case ItemType.Cobblestone: return ItemType.Stone;
                case ItemType.Wood: return ItemType.Coal;
                case ItemType.Sand: return ItemType.Sandstone;
                default: return ItemType.None;
            }
        }

        public static double GetFuelBurnSeconds(ItemType fuel)
        {
            switch (fuel)
            {
                case ItemType.Coal: return 40.0;
                case ItemType.Wood: return 14.0;
                case ItemType.Planks: return 12.0;
                case ItemType.Stick: return 6.0;
                case ItemType.WoodDoor: return 10.0;
                default: return 0.0;
            }
        }

        public static bool IsSmeltable(ItemType item)
        {
            return GetSmeltOutput(item) != ItemType.None;
        }

        public static bool IsFuel(ItemType item)
        {
            return GetFuelBurnSeconds(item) > 0.0;
        }

        public bool CanSmeltCurrentInput()
        {
            if (InputSlot.IsEmpty)
            {
                return false;
            }

            ItemType output = GetSmeltOutput(InputSlot.ItemType);
            if (output == ItemType.None)
            {
                return false;
            }

            if (OutputSlot.IsEmpty)
            {
                return true;
            }

            int maxStack = ItemRegistry.Get(output).MaxStack;
            return OutputSlot.ItemType == output && OutputSlot.Count < maxStack;
        }

        public bool Update(double dt)
        {
            bool produced = false;

            if (BurnTimeRemaining > 0.0)
            {
                BurnTimeRemaining = Math.Max(0.0, BurnTimeRemaining - dt);
                if (BurnTimeRemaining <= 0.0)
                {
                    BurnTimeTotal = 0.0;
                }
            }

            bool canSmelt = CanSmeltCurrentInput();

            if (canSmelt && BurnTimeRemaining <= 0.0 && !FuelSlot.IsEmpty)
            {
                double fuelDuration = GetFuelBurnSeconds(FuelSlot.ItemType);
                if (fuelDuration > 0.0)
                {
                    FuelSlot.Count--;
                    if (FuelSlot.Count <= 0)
                    {
                        FuelSlot.Clear();
                    }
                    BurnTimeRemaining = fuelDuration;
                    BurnTimeTotal = fuelDuration;
                }
            }

            if (canSmelt && BurnTimeRemaining > 0.0)
            {
                SmeltProgress += dt;
                if (SmeltProgress >= SmeltDurationSeconds)
                {
                    SmeltProgress = 0.0;
                    ItemType result = GetSmeltOutput(InputSlot.ItemType);
                    InputSlot.Count--;
                    if (InputSlot.Count <= 0)
                    {
                        InputSlot.Clear();
                    }

                    if (OutputSlot.IsEmpty)
                    {
                        OutputSlot.Set(result, 1, 0);
                    }
                    else
                    {
                        OutputSlot.Count++;
                    }
                    produced = true;
                }
            }
            else if (!canSmelt)
            {
                SmeltProgress = 0.0;
            }
            else
            {
                SmeltProgress = Math.Max(0.0, SmeltProgress - dt * 1.5);
            }

            return produced;
        }

        public bool TryInsertInput(InventorySlot fromSlot)
        {
            if (fromSlot == null || fromSlot.IsEmpty || !IsSmeltable(fromSlot.ItemType))
            {
                return false;
            }

            return TransferIntoSlot(fromSlot, InputSlot);
        }

        public bool TryInsertFuel(InventorySlot fromSlot)
        {
            if (fromSlot == null || fromSlot.IsEmpty || !IsFuel(fromSlot.ItemType))
            {
                return false;
            }

            return TransferIntoSlot(fromSlot, FuelSlot);
        }

        public int DumpAllInto(InventorySystem inv)
        {
            int moved = 0;
            moved += MoveSlotToInventory(InputSlot, inv);
            moved += MoveSlotToInventory(FuelSlot, inv);
            moved += MoveSlotToInventory(OutputSlot, inv);
            return moved;
        }

        private static int MoveSlotToInventory(InventorySlot slot, InventorySystem inv)
        {
            if (slot.IsEmpty) return 0;
            int added = inv.AddItemWithDurability(slot.ItemType, slot.Count, slot.Durability);
            if (added > 0)
            {
                slot.Count -= added;
                if (slot.Count <= 0) slot.Clear();
                return 1;
            }
            return 0;
        }

        private static bool TransferIntoSlot(InventorySlot src, InventorySlot dst)
        {
            int maxStack = ItemRegistry.Get(src.ItemType).MaxStack;
            if (dst.IsEmpty)
            {
                dst.Set(src.ItemType, src.Count, src.Durability);
                src.Clear();
                return true;
            }

            if (dst.ItemType == src.ItemType && dst.Count < maxStack)
            {
                int add = Math.Min(src.Count, maxStack - dst.Count);
                dst.Count += add;
                src.Count -= add;
                if (src.Count <= 0)
                {
                    src.Clear();
                }
                return true;
            }

            return false;
        }
    }
}
