using System.Windows.Media;
using PixelSandbox2D.Core;

namespace PixelSandbox2D.World
{
    /// <summary>
    /// 双层世界背景层（第二层）：不参与碰撞，包含室内外背景墙与可穿行的背景树木（树干/树叶）。
    /// </summary>
    internal enum WallType : byte
    {
        None = 0,
        DirtWall = 1,
        StoneWall = 2,
        PlankWall = 3,
        CobbleWall = 4,
        SandstoneWall = 5,
        TreeTrunk = 6,
        TreeLeaves = 7
    }

    internal sealed class WallDefinition
    {
        public WallType Type { get; private set; }
        public string DisplayName { get; private set; }
        public bool IsPlayerSafeWall { get; private set; }
        public bool IsNaturalTree { get; private set; }
        public double HardnessSeconds { get; private set; }
        public ItemType DropItem { get; private set; }
        public Color PrimaryColor { get; private set; }
        public Color SecondaryColor { get; private set; }

        public WallDefinition(
            WallType type,
            string displayName,
            bool isPlayerSafeWall,
            bool isNaturalTree,
            double hardnessSeconds,
            ItemType dropItem,
            Color primaryColor,
            Color secondaryColor)
        {
            Type = type;
            DisplayName = displayName;
            IsPlayerSafeWall = isPlayerSafeWall;
            IsNaturalTree = isNaturalTree;
            HardnessSeconds = hardnessSeconds;
            DropItem = dropItem;
            PrimaryColor = primaryColor;
            SecondaryColor = secondaryColor;
        }
    }

    internal static class WallRegistry
    {
        private static readonly WallDefinition[] Definitions = CreateDefinitions();

        private static WallDefinition[] CreateDefinitions()
        {
            WallDefinition[] defs = new WallDefinition[8];

            defs[(int)WallType.None] = new WallDefinition(
                WallType.None, "无背景", false, false, 0.0, ItemType.None,
                Colors.Transparent, Colors.Transparent);

            defs[(int)WallType.DirtWall] = new WallDefinition(
                WallType.DirtWall, "土墙", false, false, 0.45, ItemType.DirtWall,
                Color.FromRgb(82, 58, 40), Color.FromRgb(64, 44, 30));

            defs[(int)WallType.StoneWall] = new WallDefinition(
                WallType.StoneWall, "石墙", false, false, 0.70, ItemType.StoneWall,
                Color.FromRgb(74, 78, 84), Color.FromRgb(56, 60, 66));

            defs[(int)WallType.PlankWall] = new WallDefinition(
                WallType.PlankWall, "木板墙", true, false, 0.45, ItemType.PlankWall,
                Color.FromRgb(118, 88, 56), Color.FromRgb(90, 64, 38));

            defs[(int)WallType.CobbleWall] = new WallDefinition(
                WallType.CobbleWall, "圆石墙", true, false, 0.65, ItemType.CobbleWall,
                Color.FromRgb(78, 82, 88), Color.FromRgb(54, 58, 64));

            defs[(int)WallType.SandstoneWall] = new WallDefinition(
                WallType.SandstoneWall, "砂岩墙", true, false, 0.60, ItemType.SandstoneWall,
                Color.FromRgb(138, 120, 82), Color.FromRgb(110, 94, 62));

            defs[(int)WallType.TreeTrunk] = new WallDefinition(
                WallType.TreeTrunk, "树干(背景)", false, true, 0.75, ItemType.Wood,
                Color.FromRgb(112, 76, 44), Color.FromRgb(78, 50, 28));

            defs[(int)WallType.TreeLeaves] = new WallDefinition(
                WallType.TreeLeaves, "树叶(背景)", false, true, 0.22, ItemType.Leaves,
                Color.FromRgb(58, 134, 48), Color.FromRgb(38, 96, 32));

            return defs;
        }

        public static WallDefinition Get(WallType type)
        {
            int idx = (int)type;
            if (idx < 0 || idx >= Definitions.Length)
            {
                return Definitions[(int)WallType.None];
            }

            return Definitions[idx];
        }

        public static bool IsTree(WallType type)
        {
            return type == WallType.TreeTrunk || type == WallType.TreeLeaves;
        }

        public static bool IsValidWallByte(int value)
        {
            return value >= 0 && value < Definitions.Length;
        }
    }
}
