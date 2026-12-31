using System.Runtime.Serialization;

namespace PixelSandbox2D.World
{
    /// <summary>
    /// 轻量 JSON 生存世界存档数据结构（v3：含群系、双层 RLE 地图、36 格背包/耐久、箱子、熔炉与生物状态）。
    /// </summary>
    [DataContract]
    internal sealed class WorldSaveData
    {
        [DataMember]
        public int Version { get; set; }

        [DataMember]
        public string WorldName { get; set; }

        [DataMember]
        public int Seed { get; set; }

        [DataMember]
        public int Width { get; set; }

        [DataMember]
        public int Height { get; set; }

        [DataMember]
        public string BlocksRle { get; set; }

        [DataMember]
        public string WallsRle { get; set; }

        [DataMember]
        public string BiomesRle { get; set; }

        [DataMember]
        public double PlayerX { get; set; }

        [DataMember]
        public double PlayerY { get; set; }

        [DataMember]
        public int PlayerHealth { get; set; }

        [DataMember]
        public int PlayerHunger { get; set; }

        [DataMember]
        public int PlayerFacing { get; set; }

        [DataMember]
        public bool HasBedSpawn { get; set; }

        [DataMember]
        public int BedSpawnX { get; set; }

        [DataMember]
        public int BedSpawnY { get; set; }

        [DataMember]
        public double TimeOfDay { get; set; }

        [DataMember]
        public int DayCount { get; set; }

        [DataMember]
        public int[] InventoryItemIds { get; set; }

        [DataMember]
        public int[] InventoryCounts { get; set; }

        [DataMember]
        public int[] InventoryDurabilities { get; set; }

        [DataMember]
        public int SelectedSlot { get; set; }

        [DataMember]
        public int[] MobTypes { get; set; }

        [DataMember]
        public double[] MobXs { get; set; }

        [DataMember]
        public double[] MobYs { get; set; }

        [DataMember]
        public int[] MobHealths { get; set; }

        [DataMember]
        public ChestSaveData[] Chests { get; set; }

        [DataMember]
        public FurnaceSaveData[] Furnaces { get; set; }

        [DataMember]
        public string SavedAtUtc { get; set; }
    }

    [DataContract]
    internal sealed class FurnaceSaveData
    {
        [DataMember] public int X { get; set; }
        [DataMember] public int Y { get; set; }
        [DataMember] public int InputItemId { get; set; }
        [DataMember] public int InputCount { get; set; }
        [DataMember] public int FuelItemId { get; set; }
        [DataMember] public int FuelCount { get; set; }
        [DataMember] public int OutputItemId { get; set; }
        [DataMember] public int OutputCount { get; set; }
        [DataMember] public double BurnTimeRemaining { get; set; }
        [DataMember] public double BurnTimeTotal { get; set; }
        [DataMember] public double SmeltProgress { get; set; }
    }

    [DataContract]
    internal sealed class ChestSaveData
    {
        [DataMember]
        public int X { get; set; }

        [DataMember]
        public int Y { get; set; }

        [DataMember]
        public string Title { get; set; }

        [DataMember]
        public int[] ItemIds { get; set; }

        [DataMember]
        public int[] Counts { get; set; }

        [DataMember]
        public int[] Durabilities { get; set; }
    }
}
