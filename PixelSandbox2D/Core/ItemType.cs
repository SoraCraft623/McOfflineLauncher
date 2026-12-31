using System.Windows.Media;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Core
{
    /// <summary>
    /// 全游戏物品类型（前景方块、背景墙、家具、农业种子食物、赤晶电路组件、矿物材料与全阶工具武器）。
    /// </summary>
    internal enum ItemType : byte
    {
        None = 0,

        // 前景方块与家具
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
        CraftingTable = 11,
        Furnace = 12,
        Torch = 13,
        Cactus = 14,
        WoodDoor = 15,
        Bed = 16,
        Chest = 17,

        // 矿物与材料
        Stick = 20,
        Coal = 21,
        RawIron = 22,
        IronIngot = 23,
        RawGold = 24,
        GoldIngot = 25,
        Diamond = 26,
        RedstoneDust = 27,

        // 食物与农业
        Apple = 30,
        RawMeat = 31,
        CookedMeat = 32,
        WheatSeeds = 33,
        Wheat = 34,
        Bread = 35,

        // 工具与武器
        WoodPickaxe = 40,
        StonePickaxe = 41,
        IronPickaxe = 42,
        DiamondPickaxe = 43,

        WoodAxe = 44,
        StoneAxe = 45,
        IronAxe = 46,

        WoodShovel = 47,
        StoneShovel = 48,

        WoodSword = 49,
        StoneSword = 50,
        IronSword = 51,
        DiamondSword = 52,

        WoodHammer = 53,
        StoneHammer = 54,

        WoodHoe = 55,
        StoneHoe = 61,

        // 背景墙物品（第二层）
        DirtWall = 56,
        StoneWall = 57,
        PlankWall = 58,
        CobbleWall = 59,
        SandstoneWall = 60,

        // 赤晶电路组件
        RedstoneTorch = 62,
        Lever = 63,
        PressurePlate = 64,
        RedstoneLamp = 65,
        Repeater = 66,
        Piston = 67,
        StickyPiston = 68,
        Dispenser = 69,
        Dropper = 70,

        // 进阶器件材料与弓箭装备
        Slimeball = 71,
        String = 72,
        Flint = 73,
        Feather = 74,
        Bow = 75,
        Arrow = 76,
        Ladder = 77
    }

    internal sealed class ItemDefinition
    {
        public ItemType Type { get; private set; }
        public string DisplayName { get; private set; }
        public BlockType PlacesBlock { get; private set; }
        public WallType PlacesWall { get; private set; }
        public bool PlacesDoor { get; private set; }
        public bool PlacesBed { get; private set; }
        public int MaxStack { get; private set; }
        public ToolCategory ToolCategory { get; private set; }
        public int HarvestTier { get; private set; }
        public double MiningSpeedMultiplier { get; private set; }
        public int AttackDamage { get; private set; }
        public int MaxDurability { get; private set; }
        public int RestoreHunger { get; private set; }
        public int RestoreHealth { get; private set; }
        public Color PrimaryColor { get; private set; }
        public Color SecondaryColor { get; private set; }

        public bool IsToolOrWeapon { get { return ToolCategory != ToolCategory.None; } }
        public bool IsFood { get { return RestoreHunger > 0 || RestoreHealth > 0; } }
        public bool IsPlaceableBlock { get { return PlacesBlock != BlockType.Air; } }
        public bool IsPlaceableWall { get { return PlacesWall != WallType.None; } }

        public ItemDefinition(
            ItemType type,
            string displayName,
            BlockType placesBlock,
            WallType placesWall,
            bool placesDoor,
            int maxStack,
            ToolCategory toolCategory,
            int harvestTier,
            double miningSpeedMultiplier,
            int attackDamage,
            int maxDurability,
            int restoreHunger,
            int restoreHealth,
            Color primaryColor,
            Color secondaryColor,
            bool placesBed = false)
        {
            Type = type;
            DisplayName = displayName;
            PlacesBlock = placesBlock;
            PlacesWall = placesWall;
            PlacesDoor = placesDoor;
            PlacesBed = placesBed;
            MaxStack = maxStack;
            ToolCategory = toolCategory;
            HarvestTier = harvestTier;
            MiningSpeedMultiplier = miningSpeedMultiplier;
            AttackDamage = attackDamage;
            MaxDurability = maxDurability;
            RestoreHunger = restoreHunger;
            RestoreHealth = restoreHealth;
            PrimaryColor = primaryColor;
            SecondaryColor = secondaryColor;
        }
    }

    internal static class ItemRegistry
    {
        private static readonly ItemDefinition[] Definitions = CreateDefinitions();

        private static ItemDefinition[] CreateDefinitions()
        {
            ItemDefinition[] defs = new ItemDefinition[80];

            Register(defs, new ItemDefinition(ItemType.None, "空", BlockType.Air, WallType.None, false, 0, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Colors.Transparent, Colors.Transparent));

            RegisterBlockItem(defs, ItemType.Dirt, BlockType.Dirt);
            RegisterBlockItem(defs, ItemType.Grass, BlockType.Grass);
            RegisterBlockItem(defs, ItemType.Stone, BlockType.Stone);
            RegisterBlockItem(defs, ItemType.Wood, BlockType.Wood);
            RegisterBlockItem(defs, ItemType.Leaves, BlockType.Leaves);
            RegisterBlockItem(defs, ItemType.Sand, BlockType.Sand);
            RegisterBlockItem(defs, ItemType.Sandstone, BlockType.Sandstone);
            RegisterBlockItem(defs, ItemType.SnowGrass, BlockType.SnowGrass);
            RegisterBlockItem(defs, ItemType.Cobblestone, BlockType.Cobblestone);
            RegisterBlockItem(defs, ItemType.Planks, BlockType.Planks);
            RegisterBlockItem(defs, ItemType.CraftingTable, BlockType.CraftingTable);
            RegisterBlockItem(defs, ItemType.Furnace, BlockType.Furnace);
            RegisterBlockItem(defs, ItemType.Torch, BlockType.Torch);
            RegisterBlockItem(defs, ItemType.Ladder, BlockType.Ladder);
            RegisterBlockItem(defs, ItemType.Cactus, BlockType.Cactus);
            RegisterBlockItem(defs, ItemType.Chest, BlockType.Chest);

            Register(defs, new ItemDefinition(ItemType.WoodDoor, "木门", BlockType.Air, WallType.None, true, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(164, 114, 66), Color.FromRgb(110, 72, 36)));
            Register(defs, new ItemDefinition(ItemType.Bed, "床", BlockType.Air, WallType.None, false, 16, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(198, 46, 52), Color.FromRgb(240, 244, 248), true));

            RegisterWallItem(defs, ItemType.DirtWall, WallType.DirtWall);
            RegisterWallItem(defs, ItemType.StoneWall, WallType.StoneWall);
            RegisterWallItem(defs, ItemType.PlankWall, WallType.PlankWall);
            RegisterWallItem(defs, ItemType.CobbleWall, WallType.CobbleWall);
            RegisterWallItem(defs, ItemType.SandstoneWall, WallType.SandstoneWall);

            // 矿物与材料
            Register(defs, new ItemDefinition(ItemType.Stick, "木棍", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 5, 0, 0, 0, Color.FromRgb(166, 122, 72), Color.FromRgb(118, 82, 44)));
            Register(defs, new ItemDefinition(ItemType.Coal, "煤炭", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(42, 44, 50), Color.FromRgb(78, 82, 92)));
            Register(defs, new ItemDefinition(ItemType.RawIron, "粗铁", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(206, 166, 136), Color.FromRgb(138, 114, 98)));
            Register(defs, new ItemDefinition(ItemType.IronIngot, "铁锭", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 5, 0, 0, 0, Color.FromRgb(222, 228, 236), Color.FromRgb(162, 170, 182)));
            Register(defs, new ItemDefinition(ItemType.RawGold, "粗金", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(238, 198, 52), Color.FromRgb(186, 142, 34)));
            Register(defs, new ItemDefinition(ItemType.GoldIngot, "金锭", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 5, 0, 0, 0, Color.FromRgb(252, 218, 68), Color.FromRgb(210, 164, 34)));
            Register(defs, new ItemDefinition(ItemType.Diamond, "钻石", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 6, 0, 0, 0, Color.FromRgb(76, 226, 238), Color.FromRgb(172, 250, 255)));

            // 赤晶粉可直接放置为赤晶线
            Register(defs, new ItemDefinition(ItemType.RedstoneDust, "赤晶粉", BlockType.RedstoneWire, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(228, 36, 36), Color.FromRgb(152, 18, 18)));
            RegisterBlockItem(defs, ItemType.RedstoneTorch, BlockType.RedstoneTorch);
            Register(defs, new ItemDefinition(ItemType.Lever, "拉杆", BlockType.LeverOff, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(118, 122, 128), Color.FromRgb(146, 102, 56)));
            RegisterBlockItem(defs, ItemType.PressurePlate, BlockType.PressurePlate);
            RegisterBlockItem(defs, ItemType.RedstoneLamp, BlockType.RedstoneLamp);
            Register(defs, new ItemDefinition(ItemType.Repeater, "赤晶中继器", BlockType.RepeaterRight, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(148, 152, 158), Color.FromRgb(220, 40, 40)));
            Register(defs, new ItemDefinition(ItemType.Piston, "活塞", BlockType.PistonRight, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(126, 130, 136), Color.FromRgb(180, 138, 86)));
            Register(defs, new ItemDefinition(ItemType.StickyPiston, "粘性活塞", BlockType.StickyPistonRight, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(126, 130, 136), Color.FromRgb(98, 198, 86)));
            Register(defs, new ItemDefinition(ItemType.Dispenser, "发射器", BlockType.DispenserRight, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(118, 122, 128), Color.FromRgb(32, 34, 38)));
            Register(defs, new ItemDefinition(ItemType.Dropper, "投掷器", BlockType.DropperRight, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(128, 132, 138), Color.FromRgb(42, 46, 52)));

            // 进阶器件材料与远程弓箭
            Register(defs, new ItemDefinition(ItemType.Slimeball, "粘液球", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(106, 214, 96), Color.FromRgb(64, 158, 56)));
            Register(defs, new ItemDefinition(ItemType.String, "线", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(236, 240, 244), Color.FromRgb(176, 184, 194)));
            Register(defs, new ItemDefinition(ItemType.Flint, "燧石", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 5, 0, 0, 0, Color.FromRgb(62, 66, 74), Color.FromRgb(32, 34, 40)));
            Register(defs, new ItemDefinition(ItemType.Feather, "羽毛", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(248, 248, 252), Color.FromRgb(202, 206, 214)));
            Register(defs, new ItemDefinition(ItemType.Bow, "弓", BlockType.Air, WallType.None, false, 1, ToolCategory.Bow, 1, 1.0, 6, 180, 0, 0, Color.FromRgb(158, 112, 62), Color.FromRgb(226, 230, 236)));
            Register(defs, new ItemDefinition(ItemType.Arrow, "箭", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 5, 0, 0, 0, Color.FromRgb(172, 132, 82), Color.FromRgb(236, 240, 246)));

            // 食物与农业
            Register(defs, new ItemDefinition(ItemType.Apple, "苹果", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 22, 12, Color.FromRgb(218, 46, 52), Color.FromRgb(102, 186, 62)));
            Register(defs, new ItemDefinition(ItemType.RawMeat, "生肉", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 18, 6, Color.FromRgb(216, 108, 108), Color.FromRgb(242, 196, 196)));
            Register(defs, new ItemDefinition(ItemType.CookedMeat, "熟肉", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 45, 28, Color.FromRgb(152, 78, 44), Color.FromRgb(208, 144, 96)));
            Register(defs, new ItemDefinition(ItemType.WheatSeeds, "小麦种子", BlockType.Wheat0, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(112, 194, 68), Color.FromRgb(64, 128, 42)));
            Register(defs, new ItemDefinition(ItemType.Wheat, "小麦", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, Color.FromRgb(236, 198, 64), Color.FromRgb(176, 134, 34)));
            Register(defs, new ItemDefinition(ItemType.Bread, "面包", BlockType.Air, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 38, 22, Color.FromRgb(206, 152, 78), Color.FromRgb(142, 92, 40)));

            // 工具与武器
            Register(defs, new ItemDefinition(ItemType.WoodPickaxe, "木镐", BlockType.Air, WallType.None, false, 1, ToolCategory.Pickaxe, 1, 2.2, 8, 60, 0, 0, Color.FromRgb(182, 138, 86), Color.FromRgb(126, 88, 48)));
            Register(defs, new ItemDefinition(ItemType.StonePickaxe, "石镐", BlockType.Air, WallType.None, false, 1, ToolCategory.Pickaxe, 2, 3.4, 10, 130, 0, 0, Color.FromRgb(142, 146, 154), Color.FromRgb(94, 98, 106)));
            Register(defs, new ItemDefinition(ItemType.IronPickaxe, "铁镐", BlockType.Air, WallType.None, false, 1, ToolCategory.Pickaxe, 3, 4.8, 12, 250, 0, 0, Color.FromRgb(224, 230, 238), Color.FromRgb(158, 166, 178)));
            Register(defs, new ItemDefinition(ItemType.DiamondPickaxe, "钻石镐", BlockType.Air, WallType.None, false, 1, ToolCategory.Pickaxe, 4, 6.8, 14, 600, 0, 0, Color.FromRgb(76, 226, 238), Color.FromRgb(42, 168, 188)));

            Register(defs, new ItemDefinition(ItemType.WoodAxe, "木斧", BlockType.Air, WallType.None, false, 1, ToolCategory.Axe, 1, 2.4, 12, 60, 0, 0, Color.FromRgb(182, 138, 86), Color.FromRgb(126, 88, 48)));
            Register(defs, new ItemDefinition(ItemType.StoneAxe, "石斧", BlockType.Air, WallType.None, false, 1, ToolCategory.Axe, 2, 3.6, 16, 130, 0, 0, Color.FromRgb(142, 146, 154), Color.FromRgb(94, 98, 106)));
            Register(defs, new ItemDefinition(ItemType.IronAxe, "铁斧", BlockType.Air, WallType.None, false, 1, ToolCategory.Axe, 3, 5.0, 20, 250, 0, 0, Color.FromRgb(224, 230, 238), Color.FromRgb(158, 166, 178)));

            Register(defs, new ItemDefinition(ItemType.WoodShovel, "木铲", BlockType.Air, WallType.None, false, 1, ToolCategory.Shovel, 1, 2.6, 7, 60, 0, 0, Color.FromRgb(182, 138, 86), Color.FromRgb(126, 88, 48)));
            Register(defs, new ItemDefinition(ItemType.StoneShovel, "石铲", BlockType.Air, WallType.None, false, 1, ToolCategory.Shovel, 2, 4.0, 9, 130, 0, 0, Color.FromRgb(142, 146, 154), Color.FromRgb(94, 98, 106)));

            Register(defs, new ItemDefinition(ItemType.WoodSword, "木剑", BlockType.Air, WallType.None, false, 1, ToolCategory.Sword, 1, 1.2, 16, 60, 0, 0, Color.FromRgb(182, 138, 86), Color.FromRgb(126, 88, 48)));
            Register(defs, new ItemDefinition(ItemType.StoneSword, "石剑", BlockType.Air, WallType.None, false, 1, ToolCategory.Sword, 2, 1.2, 22, 130, 0, 0, Color.FromRgb(142, 146, 154), Color.FromRgb(94, 98, 106)));
            Register(defs, new ItemDefinition(ItemType.IronSword, "铁剑", BlockType.Air, WallType.None, false, 1, ToolCategory.Sword, 3, 1.2, 30, 250, 0, 0, Color.FromRgb(224, 230, 238), Color.FromRgb(158, 166, 178)));
            Register(defs, new ItemDefinition(ItemType.DiamondSword, "钻石剑", BlockType.Air, WallType.None, false, 1, ToolCategory.Sword, 4, 1.2, 42, 600, 0, 0, Color.FromRgb(76, 226, 238), Color.FromRgb(42, 168, 188)));

            Register(defs, new ItemDefinition(ItemType.WoodHammer, "木锤", BlockType.Air, WallType.None, false, 1, ToolCategory.Hammer, 1, 2.8, 10, 80, 0, 0, Color.FromRgb(186, 140, 86), Color.FromRgb(126, 88, 48)));
            Register(defs, new ItemDefinition(ItemType.StoneHammer, "石锤", BlockType.Air, WallType.None, false, 1, ToolCategory.Hammer, 2, 4.4, 14, 160, 0, 0, Color.FromRgb(146, 152, 160), Color.FromRgb(94, 98, 106)));

            Register(defs, new ItemDefinition(ItemType.WoodHoe, "木锄", BlockType.Air, WallType.None, false, 1, ToolCategory.Hoe, 1, 1.4, 7, 60, 0, 0, Color.FromRgb(186, 140, 86), Color.FromRgb(126, 88, 48)));
            Register(defs, new ItemDefinition(ItemType.StoneHoe, "石锄", BlockType.Air, WallType.None, false, 1, ToolCategory.Hoe, 2, 1.6, 9, 130, 0, 0, Color.FromRgb(146, 152, 160), Color.FromRgb(94, 98, 106)));

            return defs;
        }

        private static void RegisterBlockItem(ItemDefinition[] defs, ItemType itemType, BlockType blockType)
        {
            BlockDefinition b = BlockRegistry.Get(blockType);
            Register(defs, new ItemDefinition(itemType, b.DisplayName, blockType, WallType.None, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, b.PrimaryColor, b.SecondaryColor));
        }

        private static void RegisterWallItem(ItemDefinition[] defs, ItemType itemType, WallType wallType)
        {
            WallDefinition w = WallRegistry.Get(wallType);
            Register(defs, new ItemDefinition(itemType, w.DisplayName, BlockType.Air, wallType, false, 64, ToolCategory.None, 0, 1.0, 4, 0, 0, 0, w.PrimaryColor, w.SecondaryColor));
        }

        private static void Register(ItemDefinition[] defs, ItemDefinition def)
        {
            defs[(int)def.Type] = def;
        }

        public static ItemDefinition Get(ItemType type)
        {
            int idx = (int)type;
            if (idx < 0 || idx >= Definitions.Length || Definitions[idx] == null)
            {
                return Definitions[(int)ItemType.None];
            }

            return Definitions[idx];
        }

        public static bool IsValidItemByte(int value)
        {
            return value >= 0 && value < Definitions.Length && Definitions[value] != null;
        }
    }
}
