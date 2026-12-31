using System;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Core
{
    /// <summary>
    /// 背包/快捷栏中的物品堆叠（支持数量与工具耐久度）。
    /// </summary>
    internal sealed class InventorySlot
    {
        public ItemType ItemType { get; set; }
        public int Count { get; set; }
        public int Durability { get; set; }

        public bool IsEmpty
        {
            get { return ItemType == ItemType.None || Count <= 0; }
        }

        public int MaxDurability
        {
            get { return ItemRegistry.Get(ItemType).MaxDurability; }
        }

        public InventorySlot()
        {
            Clear();
        }

        public void Set(ItemType itemType, int count, int durability)
        {
            if (itemType == ItemType.None || count <= 0)
            {
                Clear();
                return;
            }

            ItemDefinition def = ItemRegistry.Get(itemType);
            ItemType = itemType;
            Count = Math.Min(def.MaxStack, count);
            if (def.MaxDurability > 0)
            {
                Durability = durability > 0 ? Math.Min(def.MaxDurability, durability) : def.MaxDurability;
            }
            else
            {
                Durability = 0;
            }
        }

        public void Clear()
        {
            ItemType = ItemType.None;
            Count = 0;
            Durability = 0;
        }
    }

    /// <summary>
    /// 36 格完整生存背包系统：前 9 格为快捷栏（1-9 键），后 27 格为背包格。
    /// </summary>
    internal sealed class InventorySystem
    {
        public const int HotbarSize = 9;
        public const int BackpackSize = 27;
        public const int TotalSlots = HotbarSize + BackpackSize;

        private readonly InventorySlot[] _slots;

        public int SlotCount
        {
            get { return HotbarSize; }
        }

        public int TotalSlotCount
        {
            get { return TotalSlots; }
        }

        public int SelectedIndex { get; private set; }

        public InventorySlot SelectedSlot
        {
            get { return _slots[SelectedIndex]; }
        }

        public InventorySystem()
        {
            _slots = new InventorySlot[TotalSlots];
            for (int i = 0; i < TotalSlots; i++)
            {
                _slots[i] = new InventorySlot();
            }

            ResetDefaultStarterKit();
        }

        public void ResetDefaultStarterKit()
        {
            for (int i = 0; i < TotalSlots; i++)
            {
                _slots[i].Clear();
            }

            // 空手开局：物品栏默认为空，可先徒手撸树，或前往附近自然建筑开箱获取奖励
            SelectedIndex = 0;
        }

        public InventorySlot GetSlot(int index)
        {
            if (index < 0 || index >= TotalSlots)
            {
                return _slots[0];
            }

            return _slots[index];
        }

        public void SelectSlot(int index)
        {
            if (index >= 0 && index < HotbarSize)
            {
                SelectedIndex = index;
            }
        }

        public void CycleSelection(int delta)
        {
            if (delta == 0)
            {
                return;
            }

            int next = (SelectedIndex + delta) % HotbarSize;
            if (next < 0)
            {
                next += HotbarSize;
            }

            SelectedIndex = next;
        }

        public int GetTotalCount(ItemType type)
        {
            if (type == ItemType.None)
            {
                return 0;
            }

            int total = 0;
            for (int i = 0; i < TotalSlots; i++)
            {
                if (_slots[i].ItemType == type)
                {
                    total += _slots[i].Count;
                }
            }

            return total;
        }

        public bool CanAddItem(ItemType type, int amount)
        {
            if (type == ItemType.None || amount <= 0)
            {
                return true;
            }

            ItemDefinition def = ItemRegistry.Get(type);
            int remaining = amount;

            if (def.MaxStack > 1)
            {
                for (int i = 0; i < TotalSlots && remaining > 0; i++)
                {
                    if (_slots[i].ItemType == type && _slots[i].Count < def.MaxStack)
                    {
                        remaining -= (def.MaxStack - _slots[i].Count);
                    }
                }
            }

            for (int i = 0; i < TotalSlots && remaining > 0; i++)
            {
                if (_slots[i].IsEmpty)
                {
                    remaining -= def.MaxStack;
                }
            }

            return remaining <= 0;
        }

        public int AddItem(ItemType type, int amount)
        {
            return AddItemWithDurability(type, amount, 0);
        }

        public int AddItemWithDurability(ItemType type, int amount, int durability)
        {
            if (type == ItemType.None || amount <= 0)
            {
                return 0;
            }

            ItemDefinition def = ItemRegistry.Get(type);
            int remaining = amount;

            if (def.MaxStack > 1)
            {
                for (int i = 0; i < TotalSlots && remaining > 0; i++)
                {
                    if (_slots[i].ItemType == type && _slots[i].Count < def.MaxStack)
                    {
                        int add = Math.Min(remaining, def.MaxStack - _slots[i].Count);
                        _slots[i].Count += add;
                        remaining -= add;
                    }
                }
            }

            for (int i = 0; i < TotalSlots && remaining > 0; i++)
            {
                if (_slots[i].IsEmpty)
                {
                    int add = Math.Min(remaining, def.MaxStack);
                    int dur = (def.MaxDurability > 0 && durability > 0) ? durability : def.MaxDurability;
                    _slots[i].Set(type, add, dur);
                    remaining -= add;
                }
            }

            return amount - remaining;
        }

        public bool TryRemoveItem(ItemType type, int amount)
        {
            if (amount <= 0)
            {
                return true;
            }

            if (GetTotalCount(type) < amount)
            {
                return false;
            }

            int remaining = amount;
            for (int i = TotalSlots - 1; i >= 0 && remaining > 0; i--)
            {
                if (_slots[i].ItemType == type)
                {
                    int take = Math.Min(remaining, _slots[i].Count);
                    _slots[i].Count -= take;
                    remaining -= take;
                    if (_slots[i].Count <= 0)
                    {
                        _slots[i].Clear();
                    }
                }
            }

            return true;
        }

        public bool CanPlaceSelected()
        {
            InventorySlot slot = SelectedSlot;
            if (slot.IsEmpty)
            {
                return false;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            return def.IsPlaceableBlock || def.IsPlaceableWall || def.PlacesDoor || def.PlacesBed;
        }

        public bool TryConsumeSelectedBlock(out BlockType placedBlock)
        {
            InventorySlot slot = SelectedSlot;
            if (slot.IsEmpty)
            {
                placedBlock = BlockType.Air;
                return false;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            if (!def.IsPlaceableBlock)
            {
                placedBlock = BlockType.Air;
                return false;
            }

            placedBlock = def.PlacesBlock;
            slot.Count--;
            if (slot.Count <= 0)
            {
                slot.Clear();
            }

            return true;
        }

        public bool TryConsumeSelectedWall(out WallType placedWall)
        {
            InventorySlot slot = SelectedSlot;
            if (slot.IsEmpty)
            {
                placedWall = WallType.None;
                return false;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            if (!def.IsPlaceableWall)
            {
                placedWall = WallType.None;
                return false;
            }

            placedWall = def.PlacesWall;
            slot.Count--;
            if (slot.Count <= 0)
            {
                slot.Clear();
            }

            return true;
        }

        public bool TryConsumeSelectedDoor()
        {
            InventorySlot slot = SelectedSlot;
            if (slot.IsEmpty)
            {
                return false;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            if (!def.PlacesDoor)
            {
                return false;
            }

            slot.Count--;
            if (slot.Count <= 0)
            {
                slot.Clear();
            }

            return true;
        }

        public bool TryConsumeSelectedBed()
        {
            InventorySlot slot = SelectedSlot;
            if (slot.IsEmpty)
            {
                return false;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            if (!def.PlacesBed)
            {
                return false;
            }

            slot.Count--;
            if (slot.Count <= 0)
            {
                slot.Clear();
            }

            return true;
        }

        public bool TryConsumeSelectedFood(out ItemDefinition foodDef)
        {
            InventorySlot slot = SelectedSlot;
            if (slot.IsEmpty)
            {
                foodDef = null;
                return false;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            if (!def.IsFood)
            {
                foodDef = null;
                return false;
            }

            foodDef = def;
            slot.Count--;
            if (slot.Count <= 0)
            {
                slot.Clear();
            }

            return true;
        }

        public bool DamageSelectedTool(int amount)
        {
            InventorySlot slot = SelectedSlot;
            if (slot.IsEmpty || amount <= 0)
            {
                return false;
            }

            ItemDefinition def = ItemRegistry.Get(slot.ItemType);
            if (def.MaxDurability <= 0)
            {
                return false;
            }

            slot.Durability -= amount;
            if (slot.Durability <= 0)
            {
                slot.Clear();
                return true;
            }

            return false;
        }

        public void SwapOrMergeSlots(int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || fromIndex >= TotalSlots || toIndex < 0 || toIndex >= TotalSlots || fromIndex == toIndex)
            {
                return;
            }

            InventorySlot a = _slots[fromIndex];
            InventorySlot b = _slots[toIndex];

            if (!a.IsEmpty && !b.IsEmpty && a.ItemType == b.ItemType)
            {
                int maxStack = ItemRegistry.Get(a.ItemType).MaxStack;
                if (maxStack > 1 && b.Count < maxStack)
                {
                    int transfer = Math.Min(a.Count, maxStack - b.Count);
                    b.Count += transfer;
                    a.Count -= transfer;
                    if (a.Count <= 0)
                    {
                        a.Clear();
                    }
                    return;
                }
            }

            ItemType tmpType = a.ItemType;
            int tmpCount = a.Count;
            int tmpDur = a.Durability;

            a.Set(b.ItemType, b.Count, b.Durability);
            b.Set(tmpType, tmpCount, tmpDur);
        }

        public void ExportSlots(out int[] itemIds, out int[] counts, out int[] durabilities)
        {
            itemIds = new int[TotalSlots];
            counts = new int[TotalSlots];
            durabilities = new int[TotalSlots];
            for (int i = 0; i < TotalSlots; i++)
            {
                itemIds[i] = (int)_slots[i].ItemType;
                counts[i] = _slots[i].Count;
                durabilities[i] = _slots[i].Durability;
            }
        }

        public void ImportSlots(int[] itemIds, int[] counts, int[] durabilities, int selectedIndex)
        {
            for (int i = 0; i < TotalSlots; i++)
            {
                _slots[i].Clear();
                if (itemIds != null && counts != null && i < itemIds.Length && i < counts.Length)
                {
                    int id = itemIds[i];
                    int cnt = counts[i];
                    int dur = (durabilities != null && i < durabilities.Length) ? durabilities[i] : 0;
                    if (ItemRegistry.IsValidItemByte(id) && cnt > 0)
                    {
                        _slots[i].Set((ItemType)id, cnt, dur);
                    }
                }
            }

            SelectSlot(selectedIndex >= 0 && selectedIndex < HotbarSize ? selectedIndex : 0);
        }
    }
}
