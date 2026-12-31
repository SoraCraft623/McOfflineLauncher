using System;
using System.Collections.Generic;
using System.Text;

namespace PixelSandbox2D.Core
{
    /// <summary>
    /// 真实 2×2 / 3×3 网格有序配方匹配器 + 智能配方书自动填入引擎。
    /// </summary>
    internal static class CraftingSystem
    {
        public static bool IsStationAvailable(CraftingStationType required, bool nearCraftingTable)
        {
            return required == CraftingStationType.Hand || nearCraftingTable;
        }

        public static bool HasIngredients(CraftingRecipe recipe, InventorySystem inventory)
        {
            if (recipe == null || inventory == null) return false;
            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                if (inventory.GetTotalCount(recipe.Ingredients[i].Item) < recipe.Ingredients[i].Count)
                {
                    return false;
                }
            }
            return true;
        }

        public static double GetIngredientCompletionRatio(CraftingRecipe recipe, InventorySystem inventory)
        {
            if (recipe == null || recipe.Ingredients.Length == 0) return 1.0;
            double sum = 0.0;
            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                RecipeIngredient ing = recipe.Ingredients[i];
                sum += Math.Min(1.0, inventory.GetTotalCount(ing.Item) / (double)Math.Max(1, ing.Count));
            }
            return sum / recipe.Ingredients.Length;
        }

        public static bool CanCraft(CraftingRecipe recipe, InventorySystem inventory, bool nearCraftingTable)
        {
            return IsStationAvailable(recipe.Station, nearCraftingTable)
                && HasIngredients(recipe, inventory)
                && inventory.CanAddItem(recipe.OutputItem, recipe.OutputCount);
        }

        /// <summary>
        /// 精确匹配 2×2 或 3×3 合成网格（自动裁剪空白边距，支持水平镜像）。
        /// </summary>
        public static CraftingRecipe MatchGrid(InventorySlot[] grid, int gridSize)
        {
            if (grid == null || grid.Length < gridSize * gridSize)
            {
                return null;
            }

            int minR = gridSize, maxR = -1, minC = gridSize, maxC = -1;
            for (int r = 0; r < gridSize; r++)
            {
                for (int c = 0; c < gridSize; c++)
                {
                    InventorySlot s = grid[r * gridSize + c];
                    if (s != null && !s.IsEmpty)
                    {
                        if (r < minR) minR = r;
                        if (r > maxR) maxR = r;
                        if (c < minC) minC = c;
                        if (c > maxC) maxC = c;
                    }
                }
            }

            if (maxR < minR)
            {
                return null;
            }

            int boxH = maxR - minR + 1;
            int boxW = maxC - minC + 1;

            IList<CraftingRecipe> all = RecipeRegistry.Recipes;
            for (int i = 0; i < all.Count; i++)
            {
                CraftingRecipe recipe = all[i];
                if (recipe.PatternWidth != boxW || recipe.PatternHeight != boxH)
                {
                    continue;
                }

                if (MatchesPattern(grid, gridSize, minR, minC, recipe.Pattern, false))
                {
                    return recipe;
                }

                if (recipe.AllowHorizontalMirror && MatchesPattern(grid, gridSize, minR, minC, recipe.Pattern, true))
                {
                    return recipe;
                }
            }

            return null;
        }

        private static bool MatchesPattern(InventorySlot[] grid, int gridSize, int startR, int startC, ItemType[,] pattern, bool mirror)
        {
            int rows = pattern.GetLength(0);
            int cols = pattern.GetLength(1);

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int pc = mirror ? (cols - 1 - c) : c;
                    ItemType expected = pattern[r, pc];
                    InventorySlot actualSlot = grid[(startR + r) * gridSize + (startC + c)];
                    ItemType actual = (actualSlot != null && !actualSlot.IsEmpty) ? actualSlot.ItemType : ItemType.None;
                    if (actual != expected)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// 从合成网格执行一次合成：扣除每个非空格 1 个物品，将成品放入背包。
        /// </summary>
        public static bool TryCraftFromGrid(InventorySlot[] grid, int gridSize, InventorySystem inventory, out string message)
        {
            CraftingRecipe matched = MatchGrid(grid, gridSize);
            if (matched == null)
            {
                message = "当前网格摆放未匹配任何配方";
                return false;
            }

            if (!inventory.CanAddItem(matched.OutputItem, matched.OutputCount))
            {
                message = "背包空间已满";
                return false;
            }

            for (int i = 0; i < gridSize * gridSize; i++)
            {
                if (grid[i] != null && !grid[i].IsEmpty)
                {
                    grid[i].Count--;
                    if (grid[i].Count <= 0)
                    {
                        grid[i].Clear();
                    }
                }
            }

            inventory.AddItem(matched.OutputItem, matched.OutputCount);
            ItemDefinition outDef = ItemRegistry.Get(matched.OutputItem);
            message = string.Format("合成成功：{0} ×{1}", outDef.DisplayName, matched.OutputCount);
            return true;
        }

        /// <summary>
        /// 配方书一键填入网格：先将网格旧物退回背包，再按精确形状摆入 2×2 或 3×3 网格。
        /// </summary>
        public static bool TryAutoFillGrid(CraftingRecipe recipe, InventorySlot[] grid, int gridSize, InventorySystem inventory, out string message)
        {
            ReturnGridToInventory(grid, gridSize, inventory);

            if (recipe.PatternWidth > gridSize || recipe.PatternHeight > gridSize)
            {
                message = "该配方需要 3×3 工作台才能摆放，请右键工作台或靠近工作台！";
                return false;
            }

            if (!HasIngredients(recipe, inventory))
            {
                message = "材料不足，无法自动填入配方网格";
                return false;
            }

            for (int r = 0; r < recipe.PatternHeight; r++)
            {
                for (int c = 0; c < recipe.PatternWidth; c++)
                {
                    ItemType need = recipe.Pattern[r, c];
                    if (need == ItemType.None) continue;
                    inventory.TryRemoveItem(need, 1);
                    grid[r * gridSize + c].Set(need, 1, ItemRegistry.Get(need).MaxDurability);
                }
            }

            message = string.Format("已按配方摆入 {0}，点击右侧成品格即可取出！", ItemRegistry.Get(recipe.OutputItem).DisplayName);
            return true;
        }

        public static void ReturnGridToInventory(InventorySlot[] grid, int gridSize, InventorySystem inventory)
        {
            if (grid == null || inventory == null) return;
            for (int i = 0; i < gridSize * gridSize && i < grid.Length; i++)
            {
                InventorySlot s = grid[i];
                if (s != null && !s.IsEmpty)
                {
                    int added = inventory.AddItemWithDurability(s.ItemType, s.Count, s.Durability);
                    s.Count -= added;
                    if (s.Count <= 0) s.Clear();
                }
            }
        }

        public static bool TryCraft(CraftingRecipe recipe, InventorySystem inventory, bool nearCraftingTable, out string resultMessage)
        {
            if (!IsStationAvailable(recipe.Station, nearCraftingTable))
            {
                resultMessage = "需要 3×3 工作台才能制作该配方";
                return false;
            }

            if (!HasIngredients(recipe, inventory))
            {
                resultMessage = "材料不足";
                return false;
            }

            if (!inventory.CanAddItem(recipe.OutputItem, recipe.OutputCount))
            {
                resultMessage = "背包空间已满";
                return false;
            }

            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                inventory.TryRemoveItem(recipe.Ingredients[i].Item, recipe.Ingredients[i].Count);
            }

            inventory.AddItem(recipe.OutputItem, recipe.OutputCount);
            resultMessage = string.Format("合成成功：{0} ×{1}", ItemRegistry.Get(recipe.OutputItem).DisplayName, recipe.OutputCount);
            return true;
        }

        public static List<CraftingRecipe> GetSortedRecipes(InventorySystem inventory, bool nearCraftingTable, RecipeCategory category, bool onlyCraftable)
        {
            IList<CraftingRecipe> all = RecipeRegistry.Recipes;
            List<CraftingRecipe> list = new List<CraftingRecipe>(all.Count);

            for (int i = 0; i < all.Count; i++)
            {
                CraftingRecipe r = all[i];
                bool canNow = CanCraft(r, inventory, nearCraftingTable);
                double ratio = GetIngredientCompletionRatio(r, inventory);

                if (onlyCraftable && !canNow) continue;

                if (category == RecipeCategory.Recommended)
                {
                    if (!canNow && ratio < 0.34 && r.Priority < 91) continue;
                }
                else if (category != RecipeCategory.All && r.Category != category)
                {
                    continue;
                }

                list.Add(r);
            }

            list.Sort(delegate(CraftingRecipe a, CraftingRecipe b)
            {
                int scoreA = ComputeScore(a, inventory, nearCraftingTable);
                int scoreB = ComputeScore(b, inventory, nearCraftingTable);
                if (scoreA != scoreB) return scoreB.CompareTo(scoreA);
                return b.Priority.CompareTo(a.Priority);
            });

            return list;
        }

        private static int ComputeScore(CraftingRecipe r, InventorySystem inv, bool nearTable)
        {
            if (CanCraft(r, inv, nearTable)) return 3000 + r.Priority;
            if (HasIngredients(r, inv)) return 2000 + r.Priority;
            double ratio = GetIngredientCompletionRatio(r, inv);
            if (ratio > 0.0) return 1000 + (int)(ratio * 500) + r.Priority;
            return r.Priority;
        }

        public static string BuildNextStepAdvice(InventorySystem inv, bool nearTable)
        {
            if (inv.GetTotalCount(ItemType.Bow) > 0 && inv.GetTotalCount(ItemType.Arrow) > 0)
            {
                return "提示：已装备【弓】与【箭】！手持弓瞄准目标右键即可射箭，也可装入【发射器】造自动箭塔！";
            }
            if (inv.GetTotalCount(ItemType.Slimeball) > 0 && inv.GetTotalCount(ItemType.Piston) > 0)
            {
                return "推荐：背包有【粘液球 + 活塞】，可在 2×2 网格竖排合成【粘性活塞】！";
            }
            if (inv.GetTotalCount(ItemType.RawIron) > 0 || inv.GetTotalCount(ItemType.RawMeat) > 0)
            {
                return "提示：右键点击【熔炉】放入粗铁/生肉与煤炭即可点火烧制！";
            }
            if (inv.GetTotalCount(ItemType.Wood) > 0 && inv.GetTotalCount(ItemType.Planks) < 4)
            {
                return "推荐：将【原木】放入 2×2 合成格（或点右侧配方书自动填入）合成【木板】！";
            }
            return "提示：背包为 2×2 合成格，右键/靠近工作台解锁 3×3 合成格；点击右侧配方书可一键摆入网格！";
        }

        public static string FormatIngredientsSummary(CraftingRecipe recipe, InventorySystem inventory)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                if (i > 0) sb.Append(" + ");
                RecipeIngredient ing = recipe.Ingredients[i];
                sb.Append(ItemRegistry.Get(ing.Item).DisplayName);
                sb.Append(" ");
                sb.Append(inventory.GetTotalCount(ing.Item));
                sb.Append("/");
                sb.Append(ing.Count);
            }
            return sb.ToString();
        }
    }
}
