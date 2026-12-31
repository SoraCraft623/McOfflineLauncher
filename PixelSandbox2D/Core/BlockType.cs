using System;
using System.Windows.Media;

namespace PixelSandbox2D.Core
{
    /// <summary>
    /// 2D 生存沙盒前景方块类型（含地形、矿物、家具、农业与赤晶电路器件）。
    /// </summary>
    internal enum BlockType : byte
    {
        Air = 0,
        Dirt = 1,
        Grass = 2,
        Stone = 3,
        Wood = 4,
        Leaves = 5,
        Sand = 6,
        Sandstone = 7,
        SnowGrass = 8,
        Cobblestone = 9,
        Planks = 10,
        CoalOre = 11,
        IronOre = 12,
        GoldOre = 13,
        DiamondOre = 14,
        CraftingTable = 15,
        Furnace = 16,
        Torch = 17,
        Cactus = 18,
        Bedrock = 19,
        DoorClosedTop = 20,
        DoorClosedBottom = 21,
        DoorOpenTop = 22,
        DoorOpenBottom = 23,
        BedLeft = 24,
        BedRight = 25,
        Chest = 26,

        // 农业系统
        Farmland = 27,
        Wheat0 = 28,
        Wheat1 = 29,
        Wheat2 = 30,
        Wheat3 = 31,

        // 赤晶电路系统
        RedstoneOre = 32,
        RedstoneWire = 33,
        RedstoneTorch = 34,
        RedstoneTorchOff = 35,
        LeverOff = 36,
        LeverOn = 37,
        PressurePlate = 38,
        RedstoneLamp = 39,
        RepeaterRight = 40,
        RepeaterLeft = 41,
        PistonRight = 42,
        PistonLeft = 43,
        PistonHead = 44,
        StickyPistonRight = 45,
        StickyPistonLeft = 46,
        StickyPistonHead = 47,
        DispenserRight = 48,
        DispenserLeft = 49,
        DropperRight = 50,
        DropperLeft = 51,
        Ladder = 52
    }

    internal enum ToolCategory
    {
        None = 0,
        Pickaxe = 1,
        Axe = 2,
        Shovel = 3,
        Sword = 4,
        Hammer = 5,
        Hoe = 6,
        Bow = 7
    }

    internal sealed class BlockDefinition
    {
        public BlockType Type { get; private set; }
        public string DisplayName { get; private set; }
        public bool IsSolid { get; private set; }
        public bool IsBreakable { get; private set; }
        public bool EmitsLight { get; private set; }
        public bool DealsContactDamage { get; private set; }
        public bool IsTransparentForeground { get; private set; }
        public double HardnessSeconds { get; private set; }
        public ToolCategory PreferredTool { get; private set; }
        public int RequiredHarvestTier { get; private set; }
        public ItemType DropItem { get; private set; }
        public Color PrimaryColor { get; private set; }
        public Color SecondaryColor { get; private set; }
        public Color AccentColor { get; private set; }

        public BlockDefinition(
            BlockType type,
            string displayName,
            bool isSolid,
            bool isBreakable,
            bool emitsLight,
            bool dealsContactDamage,
            bool isTransparentForeground,
            double hardnessSeconds,
            ToolCategory preferredTool,
            int requiredHarvestTier,
            ItemType dropItem,
            Color primaryColor,
            Color secondaryColor,
            Color accentColor)
        {
            Type = type;
            DisplayName = displayName;
            IsSolid = isSolid;
            IsBreakable = isBreakable;
            EmitsLight = emitsLight;
            DealsContactDamage = dealsContactDamage;
            IsTransparentForeground = isTransparentForeground;
            HardnessSeconds = hardnessSeconds;
            PreferredTool = preferredTool;
            RequiredHarvestTier = requiredHarvestTier;
            DropItem = dropItem;
            PrimaryColor = primaryColor;
            SecondaryColor = secondaryColor;
            AccentColor = accentColor;
        }
    }

    internal static class BlockRegistry
    {
        private static readonly BlockDefinition[] Definitions = CreateDefinitions();

        private static BlockDefinition[] CreateDefinitions()
        {
            BlockDefinition[] defs = new BlockDefinition[64];

            defs[(int)BlockType.Air] = new BlockDefinition(BlockType.Air, "空气", false, false, false, false, true, 0.0, ToolCategory.None, 0, ItemType.None, Colors.Transparent, Colors.Transparent, Colors.Transparent);
            defs[(int)BlockType.Dirt] = new BlockDefinition(BlockType.Dirt, "泥土", true, true, false, false, false, 0.45, ToolCategory.Shovel, 0, ItemType.Dirt, Color.FromRgb(134, 96, 67), Color.FromRgb(104, 72, 48), Color.FromRgb(158, 118, 86));
            defs[(int)BlockType.Grass] = new BlockDefinition(BlockType.Grass, "草方块", true, true, false, false, false, 0.50, ToolCategory.Shovel, 0, ItemType.Dirt, Color.FromRgb(134, 96, 67), Color.FromRgb(86, 168, 62), Color.FromRgb(124, 206, 90));
            defs[(int)BlockType.Stone] = new BlockDefinition(BlockType.Stone, "石头", true, true, false, false, false, 1.40, ToolCategory.Pickaxe, 1, ItemType.Cobblestone, Color.FromRgb(128, 133, 140), Color.FromRgb(96, 101, 108), Color.FromRgb(158, 163, 170));
            defs[(int)BlockType.Wood] = new BlockDefinition(BlockType.Wood, "原木", true, true, false, false, false, 0.85, ToolCategory.Axe, 0, ItemType.Wood, Color.FromRgb(124, 86, 51), Color.FromRgb(88, 58, 33), Color.FromRgb(156, 114, 74));
            defs[(int)BlockType.Leaves] = new BlockDefinition(BlockType.Leaves, "树叶", true, true, false, false, false, 0.25, ToolCategory.None, 0, ItemType.Leaves, Color.FromRgb(64, 142, 54), Color.FromRgb(46, 108, 40), Color.FromRgb(92, 176, 72));
            defs[(int)BlockType.Sand] = new BlockDefinition(BlockType.Sand, "沙子", true, true, false, false, false, 0.42, ToolCategory.Shovel, 0, ItemType.Sand, Color.FromRgb(224, 206, 148), Color.FromRgb(198, 178, 120), Color.FromRgb(242, 226, 174));
            defs[(int)BlockType.Sandstone] = new BlockDefinition(BlockType.Sandstone, "砂岩", true, true, false, false, false, 1.20, ToolCategory.Pickaxe, 1, ItemType.Sandstone, Color.FromRgb(210, 186, 132), Color.FromRgb(178, 154, 104), Color.FromRgb(230, 212, 160));
            defs[(int)BlockType.SnowGrass] = new BlockDefinition(BlockType.SnowGrass, "雪地", true, true, false, false, false, 0.50, ToolCategory.Shovel, 0, ItemType.Dirt, Color.FromRgb(134, 96, 67), Color.FromRgb(232, 242, 250), Color.FromRgb(255, 255, 255));
            defs[(int)BlockType.Cobblestone] = new BlockDefinition(BlockType.Cobblestone, "圆石", true, true, false, false, false, 1.35, ToolCategory.Pickaxe, 1, ItemType.Cobblestone, Color.FromRgb(116, 120, 126), Color.FromRgb(82, 86, 92), Color.FromRgb(148, 152, 158));
            defs[(int)BlockType.Planks] = new BlockDefinition(BlockType.Planks, "木板", true, true, false, false, false, 0.70, ToolCategory.Axe, 0, ItemType.Planks, Color.FromRgb(178, 136, 86), Color.FromRgb(142, 104, 62), Color.FromRgb(204, 164, 110));
            defs[(int)BlockType.CoalOre] = new BlockDefinition(BlockType.CoalOre, "煤矿石", true, true, false, false, false, 1.65, ToolCategory.Pickaxe, 1, ItemType.Coal, Color.FromRgb(124, 128, 134), Color.FromRgb(36, 38, 42), Color.FromRgb(68, 72, 78));
            defs[(int)BlockType.IronOre] = new BlockDefinition(BlockType.IronOre, "铁矿石", true, true, false, false, false, 2.00, ToolCategory.Pickaxe, 2, ItemType.RawIron, Color.FromRgb(124, 128, 134), Color.FromRgb(206, 166, 136), Color.FromRgb(232, 196, 166));
            defs[(int)BlockType.GoldOre] = new BlockDefinition(BlockType.GoldOre, "金矿石", true, true, false, false, false, 2.30, ToolCategory.Pickaxe, 3, ItemType.RawGold, Color.FromRgb(124, 128, 134), Color.FromRgb(236, 196, 48), Color.FromRgb(255, 228, 112));
            defs[(int)BlockType.DiamondOre] = new BlockDefinition(BlockType.DiamondOre, "钻石矿石", true, true, false, false, false, 2.80, ToolCategory.Pickaxe, 3, ItemType.Diamond, Color.FromRgb(124, 128, 134), Color.FromRgb(66, 218, 226), Color.FromRgb(148, 246, 252));
            defs[(int)BlockType.CraftingTable] = new BlockDefinition(BlockType.CraftingTable, "工作台", false, true, false, false, true, 0.85, ToolCategory.Axe, 0, ItemType.CraftingTable, Color.FromRgb(162, 116, 68), Color.FromRgb(118, 76, 40), Color.FromRgb(210, 174, 118));
            defs[(int)BlockType.Furnace] = new BlockDefinition(BlockType.Furnace, "熔炉", false, true, false, false, true, 1.40, ToolCategory.Pickaxe, 1, ItemType.Furnace, Color.FromRgb(114, 118, 124), Color.FromRgb(42, 44, 48), Color.FromRgb(245, 134, 44));
            defs[(int)BlockType.Torch] = new BlockDefinition(BlockType.Torch, "火把", false, true, true, false, true, 0.12, ToolCategory.None, 0, ItemType.Torch, Color.FromRgb(146, 102, 56), Color.FromRgb(255, 196, 56), Color.FromRgb(255, 240, 150));
            defs[(int)BlockType.Cactus] = new BlockDefinition(BlockType.Cactus, "仙人掌", true, true, false, true, true, 0.45, ToolCategory.None, 0, ItemType.Cactus, Color.FromRgb(74, 146, 64), Color.FromRgb(50, 108, 44), Color.FromRgb(112, 178, 92));
            defs[(int)BlockType.Bedrock] = new BlockDefinition(BlockType.Bedrock, "基岩", true, false, false, false, false, 999.0, ToolCategory.Pickaxe, 99, ItemType.None, Color.FromRgb(52, 54, 60), Color.FromRgb(32, 34, 38), Color.FromRgb(82, 84, 90));
            defs[(int)BlockType.DoorClosedTop] = new BlockDefinition(BlockType.DoorClosedTop, "木门", true, true, false, false, true, 0.60, ToolCategory.Axe, 0, ItemType.WoodDoor, Color.FromRgb(164, 114, 66), Color.FromRgb(112, 74, 38), Color.FromRgb(218, 186, 124));
            defs[(int)BlockType.DoorClosedBottom] = new BlockDefinition(BlockType.DoorClosedBottom, "木门", true, true, false, false, true, 0.60, ToolCategory.Axe, 0, ItemType.WoodDoor, Color.FromRgb(164, 114, 66), Color.FromRgb(112, 74, 38), Color.FromRgb(218, 186, 124));
            defs[(int)BlockType.DoorOpenTop] = new BlockDefinition(BlockType.DoorOpenTop, "木门(开)", false, true, false, false, true, 0.60, ToolCategory.Axe, 0, ItemType.WoodDoor, Color.FromRgb(164, 114, 66), Color.FromRgb(112, 74, 38), Color.FromRgb(218, 186, 124));
            defs[(int)BlockType.DoorOpenBottom] = new BlockDefinition(BlockType.DoorOpenBottom, "木门(开)", false, true, false, false, true, 0.60, ToolCategory.Axe, 0, ItemType.WoodDoor, Color.FromRgb(164, 114, 66), Color.FromRgb(112, 74, 38), Color.FromRgb(218, 186, 124));
            defs[(int)BlockType.BedLeft] = new BlockDefinition(BlockType.BedLeft, "床", false, true, false, false, true, 0.55, ToolCategory.Axe, 0, ItemType.Bed, Color.FromRgb(198, 46, 52), Color.FromRgb(242, 244, 248), Color.FromRgb(138, 92, 50));
            defs[(int)BlockType.BedRight] = new BlockDefinition(BlockType.BedRight, "床", false, true, false, false, true, 0.55, ToolCategory.Axe, 0, ItemType.Bed, Color.FromRgb(198, 46, 52), Color.FromRgb(156, 32, 38), Color.FromRgb(138, 92, 50));
            defs[(int)BlockType.Chest] = new BlockDefinition(BlockType.Chest, "箱子", false, true, false, false, true, 0.70, ToolCategory.Axe, 0, ItemType.Chest, Color.FromRgb(166, 114, 58), Color.FromRgb(108, 68, 30), Color.FromRgb(236, 200, 74));

            defs[(int)BlockType.Farmland] = new BlockDefinition(BlockType.Farmland, "耕地", true, true, false, false, false, 0.45, ToolCategory.Shovel, 0, ItemType.Dirt, Color.FromRgb(94, 60, 36), Color.FromRgb(64, 38, 22), Color.FromRgb(118, 78, 48));
            defs[(int)BlockType.Wheat0] = new BlockDefinition(BlockType.Wheat0, "小麦苗", false, true, false, false, true, 0.10, ToolCategory.None, 0, ItemType.WheatSeeds, Color.FromRgb(96, 188, 64), Color.FromRgb(68, 146, 44), Color.FromRgb(132, 214, 88));
            defs[(int)BlockType.Wheat1] = new BlockDefinition(BlockType.Wheat1, "生长中小麦", false, true, false, false, true, 0.10, ToolCategory.None, 0, ItemType.WheatSeeds, Color.FromRgb(118, 192, 62), Color.FromRgb(82, 152, 46), Color.FromRgb(156, 214, 82));
            defs[(int)BlockType.Wheat2] = new BlockDefinition(BlockType.Wheat2, "抽穗小麦", false, true, false, false, true, 0.10, ToolCategory.None, 0, ItemType.WheatSeeds, Color.FromRgb(168, 196, 64), Color.FromRgb(120, 158, 46), Color.FromRgb(210, 214, 84));
            defs[(int)BlockType.Wheat3] = new BlockDefinition(BlockType.Wheat3, "成熟小麦", false, true, false, false, true, 0.12, ToolCategory.None, 0, ItemType.Wheat, Color.FromRgb(236, 196, 58), Color.FromRgb(186, 144, 34), Color.FromRgb(252, 228, 118));

            defs[(int)BlockType.RedstoneOre] = new BlockDefinition(BlockType.RedstoneOre, "赤晶矿石", true, true, false, false, false, 2.00, ToolCategory.Pickaxe, 2, ItemType.RedstoneDust, Color.FromRgb(124, 128, 134), Color.FromRgb(218, 34, 34), Color.FromRgb(255, 96, 96));
            defs[(int)BlockType.RedstoneWire] = new BlockDefinition(BlockType.RedstoneWire, "赤晶线", false, true, false, false, true, 0.08, ToolCategory.None, 0, ItemType.RedstoneDust, Color.FromRgb(196, 26, 26), Color.FromRgb(120, 14, 14), Color.FromRgb(255, 76, 76));
            defs[(int)BlockType.RedstoneTorch] = new BlockDefinition(BlockType.RedstoneTorch, "赤晶火把", false, true, true, false, true, 0.10, ToolCategory.None, 0, ItemType.RedstoneTorch, Color.FromRgb(138, 94, 52), Color.FromRgb(255, 42, 42), Color.FromRgb(255, 160, 120));
            defs[(int)BlockType.RedstoneTorchOff] = new BlockDefinition(BlockType.RedstoneTorchOff, "赤晶火把(灭)", false, true, false, false, true, 0.10, ToolCategory.None, 0, ItemType.RedstoneTorch, Color.FromRgb(138, 94, 52), Color.FromRgb(94, 24, 24), Color.FromRgb(120, 40, 40));
            defs[(int)BlockType.LeverOff] = new BlockDefinition(BlockType.LeverOff, "拉杆(关)", false, true, false, false, true, 0.15, ToolCategory.None, 0, ItemType.Lever, Color.FromRgb(118, 122, 128), Color.FromRgb(146, 102, 56), Color.FromRgb(186, 192, 198));
            defs[(int)BlockType.LeverOn] = new BlockDefinition(BlockType.LeverOn, "拉杆(开)", false, true, false, false, true, 0.15, ToolCategory.None, 0, ItemType.Lever, Color.FromRgb(118, 122, 128), Color.FromRgb(242, 58, 58), Color.FromRgb(255, 160, 120));
            defs[(int)BlockType.PressurePlate] = new BlockDefinition(BlockType.PressurePlate, "压力板", false, true, false, false, true, 0.18, ToolCategory.None, 0, ItemType.PressurePlate, Color.FromRgb(178, 136, 86), Color.FromRgb(132, 96, 54), Color.FromRgb(214, 174, 118));
            defs[(int)BlockType.RedstoneLamp] = new BlockDefinition(BlockType.RedstoneLamp, "赤晶灯", true, true, false, false, false, 0.65, ToolCategory.Pickaxe, 0, ItemType.RedstoneLamp, Color.FromRgb(112, 74, 42), Color.FromRgb(255, 224, 124), Color.FromRgb(255, 246, 186));
            defs[(int)BlockType.RepeaterRight] = new BlockDefinition(BlockType.RepeaterRight, "赤晶中继器(右)", false, true, false, false, true, 0.15, ToolCategory.None, 0, ItemType.Repeater, Color.FromRgb(148, 152, 158), Color.FromRgb(220, 40, 40), Color.FromRgb(255, 130, 120));
            defs[(int)BlockType.RepeaterLeft] = new BlockDefinition(BlockType.RepeaterLeft, "赤晶中继器(左)", false, true, false, false, true, 0.15, ToolCategory.None, 0, ItemType.Repeater, Color.FromRgb(148, 152, 158), Color.FromRgb(220, 40, 40), Color.FromRgb(255, 130, 120));
            defs[(int)BlockType.PistonRight] = new BlockDefinition(BlockType.PistonRight, "活塞(右)", true, true, false, false, false, 0.75, ToolCategory.Pickaxe, 0, ItemType.Piston, Color.FromRgb(126, 130, 136), Color.FromRgb(180, 138, 86), Color.FromRgb(92, 96, 102));
            defs[(int)BlockType.PistonLeft] = new BlockDefinition(BlockType.PistonLeft, "活塞(左)", true, true, false, false, false, 0.75, ToolCategory.Pickaxe, 0, ItemType.Piston, Color.FromRgb(126, 130, 136), Color.FromRgb(180, 138, 86), Color.FromRgb(92, 96, 102));
            defs[(int)BlockType.PistonHead] = new BlockDefinition(BlockType.PistonHead, "活塞臂", true, false, false, false, true, 999.0, ToolCategory.None, 99, ItemType.None, Color.FromRgb(180, 138, 86), Color.FromRgb(136, 98, 56), Color.FromRgb(210, 174, 118));
            defs[(int)BlockType.StickyPistonRight] = new BlockDefinition(BlockType.StickyPistonRight, "粘性活塞(右)", true, true, false, false, false, 0.75, ToolCategory.Pickaxe, 0, ItemType.StickyPiston, Color.FromRgb(126, 130, 136), Color.FromRgb(98, 198, 86), Color.FromRgb(180, 138, 86));
            defs[(int)BlockType.StickyPistonLeft] = new BlockDefinition(BlockType.StickyPistonLeft, "粘性活塞(左)", true, true, false, false, false, 0.75, ToolCategory.Pickaxe, 0, ItemType.StickyPiston, Color.FromRgb(126, 130, 136), Color.FromRgb(98, 198, 86), Color.FromRgb(180, 138, 86));
            defs[(int)BlockType.StickyPistonHead] = new BlockDefinition(BlockType.StickyPistonHead, "粘性活塞臂", true, false, false, false, true, 999.0, ToolCategory.None, 99, ItemType.None, Color.FromRgb(98, 198, 86), Color.FromRgb(180, 138, 86), Color.FromRgb(142, 232, 126));
            defs[(int)BlockType.DispenserRight] = new BlockDefinition(BlockType.DispenserRight, "发射器(右)", true, true, false, false, false, 1.10, ToolCategory.Pickaxe, 1, ItemType.Dispenser, Color.FromRgb(118, 122, 128), Color.FromRgb(32, 34, 38), Color.FromRgb(218, 72, 62));
            defs[(int)BlockType.DispenserLeft] = new BlockDefinition(BlockType.DispenserLeft, "发射器(左)", true, true, false, false, false, 1.10, ToolCategory.Pickaxe, 1, ItemType.Dispenser, Color.FromRgb(118, 122, 128), Color.FromRgb(32, 34, 38), Color.FromRgb(218, 72, 62));
            defs[(int)BlockType.DropperRight] = new BlockDefinition(BlockType.DropperRight, "投掷器(右)", true, true, false, false, false, 1.10, ToolCategory.Pickaxe, 1, ItemType.Dropper, Color.FromRgb(128, 132, 138), Color.FromRgb(42, 46, 52), Color.FromRgb(176, 182, 190));
            defs[(int)BlockType.DropperLeft] = new BlockDefinition(BlockType.DropperLeft, "投掷器(左)", true, true, false, false, false, 1.10, ToolCategory.Pickaxe, 1, ItemType.Dropper, Color.FromRgb(128, 132, 138), Color.FromRgb(42, 46, 52), Color.FromRgb(176, 182, 190));
            defs[(int)BlockType.Ladder] = new BlockDefinition(BlockType.Ladder, "梯子", false, true, false, false, true, 0.35, ToolCategory.Axe, 0, ItemType.Ladder, Color.FromRgb(166, 122, 72), Color.FromRgb(122, 86, 46), Color.FromRgb(206, 164, 108));

            return defs;
        }

        public static BlockDefinition Get(BlockType type)
        {
            int index = (int)type;
            if (index < 0 || index >= Definitions.Length)
            {
                return Definitions[(int)BlockType.Air];
            }

            return Definitions[index];
        }

        public static bool IsSolid(BlockType type) { return Get(type).IsSolid; }

        public static bool IsDoor(BlockType type)
        {
            return type == BlockType.DoorClosedTop || type == BlockType.DoorClosedBottom
                || type == BlockType.DoorOpenTop || type == BlockType.DoorOpenBottom;
        }

        public static bool IsDoorTop(BlockType type) { return type == BlockType.DoorClosedTop || type == BlockType.DoorOpenTop; }
        public static bool IsDoorBottom(BlockType type) { return type == BlockType.DoorClosedBottom || type == BlockType.DoorOpenBottom; }
        public static bool IsDoorClosed(BlockType type) { return type == BlockType.DoorClosedTop || type == BlockType.DoorClosedBottom; }
        public static bool IsBed(BlockType type) { return type == BlockType.BedLeft || type == BlockType.BedRight; }
        public static bool IsWheat(BlockType type) { return type == BlockType.Wheat0 || type == BlockType.Wheat1 || type == BlockType.Wheat2 || type == BlockType.Wheat3; }
        public static bool IsRepeater(BlockType type) { return type == BlockType.RepeaterRight || type == BlockType.RepeaterLeft; }

        public static bool IsPiston(BlockType type)
        {
            return type == BlockType.PistonRight || type == BlockType.PistonLeft
                || type == BlockType.StickyPistonRight || type == BlockType.StickyPistonLeft;
        }

        public static bool IsStickyPiston(BlockType type)
        {
            return type == BlockType.StickyPistonRight || type == BlockType.StickyPistonLeft;
        }

        public static bool IsPistonHead(BlockType type)
        {
            return type == BlockType.PistonHead || type == BlockType.StickyPistonHead;
        }

        public static bool IsDispenser(BlockType type)
        {
            return type == BlockType.DispenserRight || type == BlockType.DispenserLeft;
        }

        public static bool IsDropper(BlockType type)
        {
            return type == BlockType.DropperRight || type == BlockType.DropperLeft;
        }

        public static bool IsCircuitContainer(BlockType type)
        {
            return IsDispenser(type) || IsDropper(type);
        }

        public static bool IsPistonMovable(BlockType type)
        {
            if (type == BlockType.Air) return true;
            if (!IsSolid(type)) return false;
            if (type == BlockType.Bedrock || IsPistonHead(type) || IsPiston(type) || IsDoor(type) || IsCircuitContainer(type)) return false;
            return true;
        }

        public static bool IsValidBlockByte(int value)
        {
            return value >= 0 && value < Definitions.Length;
        }
    }
}
