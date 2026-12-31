using System;
using PixelSandbox2D.Core;

namespace PixelSandbox2D.World
{
    /// <summary>
    /// 放置在世界中的 18 格储物箱 / 奖励宝箱容器。
    /// </summary>
    internal sealed class ChestContainer
    {
        public const int SlotCount = 18;

        private readonly InventorySlot[] _slots;

        public int TileX { get; private set; }
        public int TileY { get; private set; }
        public string Title { get; set; }

        public ChestContainer(int tileX, int tileY, string title)
        {
            TileX = tileX;
            TileY = tileY;
            Title = string.IsNullOrWhiteSpace(title) ? "储物箱" : title;
            _slots = new InventorySlot[SlotCount];
            for (int i = 0; i < SlotCount; i++)
            {
                _slots[i] = new InventorySlot();
            }
        }

        public InventorySlot GetSlot(int index)
        {
            if (index < 0 || index >= SlotCount)
            {
                return _slots[0];
            }

            return _slots[index];
        }

        public bool IsEmpty()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (!_slots[i].IsEmpty)
                {
                    return false;
                }
            }

            return true;
        }

        public int AddItem(ItemType type, int amount, int durability = 0)
        {
            if (type == ItemType.None || amount <= 0)
            {
                return 0;
            }

            ItemDefinition def = ItemRegistry.Get(type);
            int remaining = amount;

            if (def.MaxStack > 1)
            {
                for (int i = 0; i < SlotCount && remaining > 0; i++)
                {
                    if (_slots[i].ItemType == type && _slots[i].Count < def.MaxStack)
                    {
                        int add = Math.Min(remaining, def.MaxStack - _slots[i].Count);
                        _slots[i].Count += add;
                        remaining -= add;
                    }
                }
            }

            for (int i = 0; i < SlotCount && remaining > 0; i++)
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

        public int TakeAllInto(InventorySystem playerInventory)
        {
            int movedSlots = 0;
            for (int i = 0; i < SlotCount; i++)
            {
                InventorySlot slot = _slots[i];
                if (slot.IsEmpty)
                {
                    continue;
                }

                int added = playerInventory.AddItemWithDurability(slot.ItemType, slot.Count, slot.Durability);
                if (added > 0)
                {
                    slot.Count -= added;
                    if (slot.Count <= 0)
                    {
                        slot.Clear();
                    }
                    movedSlots++;
                }
            }

            return movedSlots;
        }

        public void ExportSlots(out int[] itemIds, out int[] counts, out int[] durabilities)
        {
            itemIds = new int[SlotCount];
            counts = new int[SlotCount];
            durabilities = new int[SlotCount];
            for (int i = 0; i < SlotCount; i++)
            {
                itemIds[i] = (int)_slots[i].ItemType;
                counts[i] = _slots[i].Count;
                durabilities[i] = _slots[i].Durability;
            }
        }

        public void ImportSlots(int[] itemIds, int[] counts, int[] durabilities)
        {
            for (int i = 0; i < SlotCount; i++)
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
        }
    }
}
