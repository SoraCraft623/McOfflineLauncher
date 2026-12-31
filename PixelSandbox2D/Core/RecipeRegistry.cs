using System;
using System.Collections.Generic;

namespace PixelSandbox2D.Core
{
    internal enum CraftingStationType
    {
        Hand = 0,          // 2x2 背包网格可合成
        CraftingTable = 1  // 需 3x3 工作台网格
    }

    internal enum RecipeCategory
    {
        All = 0,
        Recommended = 1,
        Tools = 2,
        Building = 3,
        Farming = 4,
        Circuit = 5
    }

    internal sealed class RecipeIngredient
    {
        public ItemType Item { get; private set; }
        public int Count { get; private set; }

        public RecipeIngredient(ItemType item, int count)
        {
            Item = item;
            Count = count;
        }
    }

    /// <summary>
    /// 真实 2×2 / 3×3 有序合成配方（支持自动裁剪边距与水平镜像，同时汇总材料表供配方书推荐与自动填入）。
    /// </summary>
    internal sealed class CraftingRecipe
    {
        public string Id { get; private set; }
        public ItemType OutputItem { get; private set; }
        public int OutputCount { get; private set; }
        public CraftingStationType Station { get; private set; }
        public RecipeCategory Category { get; private set; }
        public int Priority { get; private set; }
        public int PatternWidth { get; private set; }
        public int PatternHeight { get; private set; }
        public bool AllowHorizontalMirror { get; private set; }
        public ItemType[,] Pattern { get; private set; } // [row, col]
        public RecipeIngredient[] Ingredients { get; private set; }

        public CraftingRecipe(
            string id,
            ItemType outputItem,
            int outputCount,
            RecipeCategory category,
            int priority,
            bool allowHorizontalMirror,
            ItemType[,] pattern)
        {
            Id = id;
            OutputItem = outputItem;
            OutputCount = outputCount;
            Category = category;
            Priority = priority;
            AllowHorizontalMirror = allowHorizontalMirror;
            Pattern = pattern;
            PatternHeight = pattern.GetLength(0);
            PatternWidth = pattern.GetLength(1);
            Station = (PatternWidth <= 2 && PatternHeight <= 2)
                ? CraftingStationType.Hand
                : CraftingStationType.CraftingTable;
            Ingredients = SummarizeIngredients(pattern);
        }

        private static RecipeIngredient[] SummarizeIngredients(ItemType[,] pattern)
        {
            List<ItemType> order = new List<ItemType>();
            Dictionary<ItemType, int> counts = new Dictionary<ItemType, int>();
            int rows = pattern.GetLength(0);
            int cols = pattern.GetLength(1);

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    ItemType it = pattern[r, c];
                    if (it == ItemType.None) continue;
                    if (!counts.ContainsKey(it))
                    {
                        order.Add(it);
                        counts[it] = 1;
                    }
                    else
                    {
                        counts[it]++;
                    }
                }
            }

            RecipeIngredient[] result = new RecipeIngredient[order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                result[i] = new RecipeIngredient(order[i], counts[order[i]]);
            }
            return result;
        }

        public string GetStationLabel()
        {
            return Station == CraftingStationType.CraftingTable ? "3×3工作台" : "2×2背包";
        }
    }

    internal static class RecipeRegistry
    {
        private static readonly List<CraftingRecipe> AllRecipes = BuildRecipes();

        public static IList<CraftingRecipe> Recipes
        {
            get { return AllRecipes; }
        }

        private static List<CraftingRecipe> BuildRecipes()
        {
            const ItemType _ = ItemType.None;
            const ItemType W = ItemType.Wood;
            const ItemType P = ItemType.Planks;
            const ItemType S = ItemType.Stick;
            const ItemType C = ItemType.Cobblestone;
            const ItemType ST = ItemType.Stone;
            const ItemType I = ItemType.IronIngot;
            const ItemType D = ItemType.Diamond;
            const ItemType R = ItemType.RedstoneDust;
            const ItemType RT = ItemType.RedstoneTorch;
            const ItemType T = ItemType.Torch;
            const ItemType CL = ItemType.Coal;
            const ItemType SL = ItemType.Slimeball;
            const ItemType STR = ItemType.String;
            const ItemType FL = ItemType.Flint;
            const ItemType FE = ItemType.Feather;
            const ItemType BOW = ItemType.Bow;
            const ItemType PIS = ItemType.Piston;
            const ItemType LV = ItemType.Leaves;
            const ItemType WH = ItemType.Wheat;
            const ItemType SA = ItemType.Sand;
            const ItemType SS = ItemType.Sandstone;
            const ItemType DI = ItemType.Dirt;

            return new List<CraftingRecipe>
            {
                // ===== 2×2 背包基础合成 =====
                new CraftingRecipe("planks", ItemType.Planks, 4, RecipeCategory.Building, 100, false,
                    new ItemType[,] { { W } }),
                new CraftingRecipe("sticks", ItemType.Stick, 4, RecipeCategory.Building, 98, false,
                    new ItemType[,] { { P }, { P } }),
                new CraftingRecipe("crafting_table", ItemType.CraftingTable, 1, RecipeCategory.Building, 96, false,
                    new ItemType[,] { { P, P }, { P, P } }),
                new CraftingRecipe("torch", ItemType.Torch, 4, RecipeCategory.Building, 94, false,
                    new ItemType[,] { { CL }, { S } }),
                new CraftingRecipe("sandstone", ItemType.Sandstone, 1, RecipeCategory.Building, 62, false,
                    new ItemType[,] { { SA, SA }, { SA, SA } }),
                new CraftingRecipe("plank_wall", ItemType.PlankWall, 8, RecipeCategory.Building, 70, false,
                    new ItemType[,] { { W, W } }),
                new CraftingRecipe("cobble_wall", ItemType.CobbleWall, 6, RecipeCategory.Building, 68, false,
                    new ItemType[,] { { C, C } }),
                new CraftingRecipe("sandstone_wall", ItemType.SandstoneWall, 6, RecipeCategory.Building, 65, false,
                    new ItemType[,] { { SS, SS } }),
                new CraftingRecipe("dirt_wall", ItemType.DirtWall, 6, RecipeCategory.Building, 60, false,
                    new ItemType[,] { { DI, DI } }),

                // ===== 2×2 赤晶基础 =====
                new CraftingRecipe("circuit_torch", ItemType.RedstoneTorch, 1, RecipeCategory.Circuit, 91, false,
                    new ItemType[,] { { R }, { S } }),
                new CraftingRecipe("lever", ItemType.Lever, 1, RecipeCategory.Circuit, 90, false,
                    new ItemType[,] { { S }, { C } }),
                new CraftingRecipe("pressure_plate", ItemType.PressurePlate, 1, RecipeCategory.Circuit, 89, false,
                    new ItemType[,] { { P, P } }),
                new CraftingRecipe("sticky_piston", ItemType.StickyPiston, 1, RecipeCategory.Circuit, 92, false,
                    new ItemType[,] { { SL }, { PIS } }),

                // ===== 3×3 建筑与家居 =====
                new CraftingRecipe("furnace", ItemType.Furnace, 1, RecipeCategory.Building, 92, false,
                    new ItemType[,] { { C, C, C }, { C, _, C }, { C, C, C } }),
                new CraftingRecipe("chest", ItemType.Chest, 1, RecipeCategory.Building, 85, false,
                    new ItemType[,] { { P, P, P }, { P, _, P }, { P, P, P } }),
                new CraftingRecipe("wood_door", ItemType.WoodDoor, 3, RecipeCategory.Building, 86, false,
                    new ItemType[,] { { P, P }, { P, P }, { P, P } }),
                new CraftingRecipe("ladder", ItemType.Ladder, 3, RecipeCategory.Building, 87, false,
                    new ItemType[,] { { S, _, S }, { S, S, S }, { S, _, S } }),
                new CraftingRecipe("bed", ItemType.Bed, 1, RecipeCategory.Building, 85, false,
                    new ItemType[,] { { LV, LV, LV }, { P, P, P } }),

                // ===== 3×3 农业与食物 =====
                new CraftingRecipe("bread", ItemType.Bread, 1, RecipeCategory.Farming, 93, false,
                    new ItemType[,] { { WH, WH, WH } }),
                new CraftingRecipe("wood_hoe", ItemType.WoodHoe, 1, RecipeCategory.Farming, 82, true,
                    new ItemType[,] { { P, P }, { _, S }, { _, S } }),
                new CraftingRecipe("stone_hoe", ItemType.StoneHoe, 1, RecipeCategory.Farming, 80, true,
                    new ItemType[,] { { C, C }, { _, S }, { _, S } }),

                // ===== 3×3 工具、近战武器与远程弓箭 =====
                new CraftingRecipe("bow", ItemType.Bow, 1, RecipeCategory.Tools, 95, true,
                    new ItemType[,] { { _, S, STR }, { S, _, STR }, { _, S, STR } }),
                new CraftingRecipe("arrow", ItemType.Arrow, 4, RecipeCategory.Tools, 94, false,
                    new ItemType[,] { { FL }, { S }, { FE } }),

                new CraftingRecipe("wood_pickaxe", ItemType.WoodPickaxe, 1, RecipeCategory.Tools, 95, false,
                    new ItemType[,] { { P, P, P }, { _, S, _ }, { _, S, _ } }),
                new CraftingRecipe("wood_axe", ItemType.WoodAxe, 1, RecipeCategory.Tools, 88, true,
                    new ItemType[,] { { P, P }, { P, S }, { _, S } }),
                new CraftingRecipe("wood_shovel", ItemType.WoodShovel, 1, RecipeCategory.Tools, 78, false,
                    new ItemType[,] { { P }, { S }, { S } }),
                new CraftingRecipe("wood_sword", ItemType.WoodSword, 1, RecipeCategory.Tools, 91, false,
                    new ItemType[,] { { P }, { P }, { S } }),
                new CraftingRecipe("wood_hammer", ItemType.WoodHammer, 1, RecipeCategory.Tools, 87, false,
                    new ItemType[,] { { P, P, P }, { P, S, P }, { _, S, _ } }),

                new CraftingRecipe("stone_pickaxe", ItemType.StonePickaxe, 1, RecipeCategory.Tools, 94, false,
                    new ItemType[,] { { C, C, C }, { _, S, _ }, { _, S, _ } }),
                new CraftingRecipe("stone_axe", ItemType.StoneAxe, 1, RecipeCategory.Tools, 86, true,
                    new ItemType[,] { { C, C }, { C, S }, { _, S } }),
                new CraftingRecipe("stone_shovel", ItemType.StoneShovel, 1, RecipeCategory.Tools, 76, false,
                    new ItemType[,] { { C }, { S }, { S } }),
                new CraftingRecipe("stone_sword", ItemType.StoneSword, 1, RecipeCategory.Tools, 90, false,
                    new ItemType[,] { { C }, { C }, { S } }),
                new CraftingRecipe("stone_hammer", ItemType.StoneHammer, 1, RecipeCategory.Tools, 84, false,
                    new ItemType[,] { { C, C, C }, { C, S, C }, { _, S, _ } }),

                new CraftingRecipe("iron_pickaxe", ItemType.IronPickaxe, 1, RecipeCategory.Tools, 97, false,
                    new ItemType[,] { { I, I, I }, { _, S, _ }, { _, S, _ } }),
                new CraftingRecipe("iron_axe", ItemType.IronAxe, 1, RecipeCategory.Tools, 89, true,
                    new ItemType[,] { { I, I }, { I, S }, { _, S } }),
                new CraftingRecipe("iron_sword", ItemType.IronSword, 1, RecipeCategory.Tools, 93, false,
                    new ItemType[,] { { I }, { I }, { S } }),

                new CraftingRecipe("diamond_pickaxe", ItemType.DiamondPickaxe, 1, RecipeCategory.Tools, 99, false,
                    new ItemType[,] { { D, D, D }, { _, S, _ }, { _, S, _ } }),
                new CraftingRecipe("diamond_sword", ItemType.DiamondSword, 1, RecipeCategory.Tools, 96, false,
                    new ItemType[,] { { D }, { D }, { S } }),

                // ===== 3×3 赤晶器件 =====
                new CraftingRecipe("repeater", ItemType.Repeater, 1, RecipeCategory.Circuit, 88, false,
                    new ItemType[,] { { RT, R, RT }, { ST, ST, ST } }),
                new CraftingRecipe("circuit_lamp", ItemType.RedstoneLamp, 1, RecipeCategory.Circuit, 87, false,
                    new ItemType[,] { { _, R, _ }, { R, T, R }, { _, R, _ } }),
                new CraftingRecipe("piston", ItemType.Piston, 1, RecipeCategory.Circuit, 91, false,
                    new ItemType[,] { { P, P, P }, { C, I, C }, { C, R, C } }),
                new CraftingRecipe("dispenser", ItemType.Dispenser, 1, RecipeCategory.Circuit, 93, false,
                    new ItemType[,] { { C, C, C }, { C, BOW, C }, { C, R, C } }),
                new CraftingRecipe("dropper", ItemType.Dropper, 1, RecipeCategory.Circuit, 92, false,
                    new ItemType[,] { { C, C, C }, { C, _, C }, { C, R, C } })
            };
        }
    }
}
