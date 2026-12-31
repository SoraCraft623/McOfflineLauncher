using System;
using PixelSandbox2D.Core;

namespace PixelSandbox2D.World
{
    /// <summary>
    /// 双层生存世界生成器：
    /// 前景层（地形/矿脉/建筑/木门） + 背景墙层（地下自然岩土墙、可穿行背景树木与室内装饰安全墙）。
    /// </summary>
    internal static class WorldGenerator
    {
        public static WorldMap Generate(int width, int height, int seed)
        {
            WorldMap map = new WorldMap(width, height, seed);
            Random rng = new Random(seed);

            AssignBiomes(map, rng);

            double phase1 = rng.NextDouble() * Math.PI * 2.0;
            double phase2 = rng.NextDouble() * Math.PI * 2.0;
            double phase3 = rng.NextDouble() * Math.PI * 2.0;

            int baseSurface = (int)(height * 0.42);
            double[] rawHeights = new double[width];
            for (int x = 0; x < width; x++)
            {
                BiomeType biome = map.GetBiome(x);
                double amp = GetBiomeHeightAmplitude(biome);
                double offset = GetBiomeHeightOffset(biome);

                rawHeights[x] = baseSurface + offset
                    + Math.Sin(x * 0.042 + phase1) * (4.5 * amp)
                    + Math.Sin(x * 0.105 + phase2) * (2.4 * amp)
                    + Math.Sin(x * 0.23 + phase3) * (1.0 * amp);
            }

            int[] surfaceHeights = new int[width];
            for (int x = 0; x < width; x++)
            {
                double sum = 0.0;
                int cnt = 0;
                for (int dx = -4; dx <= 4; dx++)
                {
                    int sx = Clamp(x + dx, 0, width - 1);
                    sum += rawHeights[sx];
                    cnt++;
                }

                surfaceHeights[x] = Clamp((int)Math.Round(sum / cnt), 16, height - 26);
            }

            for (int x = 0; x < width; x++)
            {
                BiomeType biome = map.GetBiome(x);
                int sy = surfaceHeights[x];
                int soilDepth = 3 + (int)(Math.Abs(Math.Sin(x * 0.16 + phase2)) * 3.0);

                for (int y = 0; y < height; y++)
                {
                    if (y < sy)
                    {
                        map.SetBlock(x, y, BlockType.Air);
                        map.SetWall(x, y, WallType.None);
                    }
                    else if (y == height - 1)
                    {
                        map.SetBlock(x, y, BlockType.Bedrock);
                        map.SetWall(x, y, WallType.StoneWall);
                    }
                    else if (y == sy)
                    {
                        map.SetBlock(x, y, GetSurfaceBlock(biome));
                        map.SetWall(x, y, WallType.None);
                    }
                    else if (y <= sy + soilDepth)
                    {
                        map.SetBlock(x, y, GetSubSurfaceBlock(biome, y - sy));
                        map.SetWall(x, y, GetSubSurfaceWall(biome));
                    }
                    else
                    {
                        map.SetBlock(x, y, BlockType.Stone);
                        map.SetWall(x, y, WallType.StoneWall);
                    }
                }
            }

            CarveUndergroundCaves(map, surfaceHeights, rng);
            GenerateOres(map, surfaceHeights, rng);
            PlaceNaturalStructures(map, surfaceHeights, rng);
            PlaceVegetation(map, surfaceHeights, rng);

            for (int x = 0; x < width; x++)
            {
                map.SetBlock(x, height - 1, BlockType.Bedrock);
            }

            return map;
        }

        private static void AssignBiomes(WorldMap map, Random rng)
        {
            int width = map.Width;
            int center = width / 2;

            BiomeType[] pool = new BiomeType[]
            {
                BiomeType.Forest,
                BiomeType.Desert,
                BiomeType.Snow,
                BiomeType.Mountains
            };

            for (int i = pool.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                BiomeType tmp = pool[i];
                pool[i] = pool[j];
                pool[j] = tmp;
            }

            int seg = width / 5;
            for (int x = 0; x < width; x++)
            {
                BiomeType b;
                if (x < seg) b = pool[0];
                else if (x < seg * 2) b = pool[1];
                else if (x < seg * 3) b = BiomeType.Plains;
                else if (x < seg * 4) b = pool[2];
                else b = pool[3];

                if (Math.Abs(x - center) <= 22)
                {
                    b = BiomeType.Plains;
                }

                map.SetBiome(x, b);
            }
        }

        private static double GetBiomeHeightAmplitude(BiomeType biome)
        {
            switch (biome)
            {
                case BiomeType.Mountains: return 2.0;
                case BiomeType.Forest: return 1.05;
                case BiomeType.Snow: return 1.15;
                case BiomeType.Desert: return 0.75;
                default: return 0.85;
            }
        }

        private static double GetBiomeHeightOffset(BiomeType biome)
        {
            switch (biome)
            {
                case BiomeType.Mountains: return -7.5;
                case BiomeType.Desert: return 2.0;
                case BiomeType.Snow: return -1.5;
                default: return 0.0;
            }
        }

        private static BlockType GetSurfaceBlock(BiomeType biome)
        {
            switch (biome)
            {
                case BiomeType.Desert: return BlockType.Sand;
                case BiomeType.Snow: return BlockType.SnowGrass;
                case BiomeType.Mountains: return BlockType.Stone;
                default: return BlockType.Grass;
            }
        }

        private static BlockType GetSubSurfaceBlock(BiomeType biome, int depth)
        {
            switch (biome)
            {
                case BiomeType.Desert: return depth <= 2 ? BlockType.Sand : BlockType.Sandstone;
                case BiomeType.Mountains: return BlockType.Stone;
                default: return BlockType.Dirt;
            }
        }

        private static WallType GetSubSurfaceWall(BiomeType biome)
        {
            switch (biome)
            {
                case BiomeType.Desert: return WallType.SandstoneWall;
                case BiomeType.Mountains: return WallType.StoneWall;
                default: return WallType.DirtWall;
            }
        }

        private static void CarveUndergroundCaves(WorldMap map, int[] surfaceHeights, Random rng)
        {
            double ox = rng.NextDouble() * 120.0;
            double oy = rng.NextDouble() * 120.0;

            for (int x = 3; x < map.Width - 3; x++)
            {
                int minY = surfaceHeights[x] + 6;
                int maxY = map.Height - 5;

                for (int y = minY; y < maxY; y++)
                {
                    double n1 = Math.Sin((x + ox) * 0.16) * Math.Cos((y + oy) * 0.21);
                    double n2 = Math.Sin((x * 0.08 - y * 0.14) + ox);
                    double combined = (n1 + n2) * 0.5;

                    if (combined > 0.60)
                    {
                        map.SetBlock(x, y, BlockType.Air);
                    }
                }
            }
        }

        private static void GenerateOres(WorldMap map, int[] surfaceHeights, Random rng)
        {
            SpawnOreVeins(map, surfaceHeights, rng, BlockType.CoalOre, 3, map.Height - 4, 85, 3, 6);
            SpawnOreVeins(map, surfaceHeights, rng, BlockType.IronOre, 8, map.Height - 4, 62, 2, 5);
            SpawnOreVeins(map, surfaceHeights, rng, BlockType.RedstoneOre, 14, map.Height - 3, 45, 2, 5);
            SpawnOreVeins(map, surfaceHeights, rng, BlockType.GoldOre, 20, map.Height - 3, 30, 2, 4);
            SpawnOreVeins(map, surfaceHeights, rng, BlockType.DiamondOre, 32, map.Height - 2, 18, 1, 3);
        }

        private static void SpawnOreVeins(
            WorldMap map,
            int[] surfaceHeights,
            Random rng,
            BlockType oreType,
            int minDepthBelowSurface,
            int maxAbsY,
            int veinCount,
            int minVeinSize,
            int maxVeinSize)
        {
            for (int i = 0; i < veinCount; i++)
            {
                int cx = rng.Next(4, map.Width - 4);
                int minY = Math.Min(map.Height - 3, surfaceHeights[cx] + minDepthBelowSurface);
                int upperY = Math.Min(map.Height - 2, maxAbsY);
                if (minY >= upperY) continue;

                int cy = rng.Next(minY, upperY);
                int size = rng.Next(minVeinSize, maxVeinSize + 1);

                int x = cx;
                int y = cy;
                for (int s = 0; s < size; s++)
                {
                    if (map.IsInBounds(x, y) && map.GetBlock(x, y) == BlockType.Stone)
                    {
                        map.SetBlock(x, y, oreType);
                    }

                    x = Clamp(x + rng.Next(-1, 2), 2, map.Width - 3);
                    y = Clamp(y + rng.Next(-1, 2), minY, map.Height - 2);
                }
            }
        }

        private static void PlaceNaturalStructures(WorldMap map, int[] surfaceHeights, Random rng)
        {
            int center = map.Width / 2;

            int cabinX = Clamp(center + 11, 15, map.Width - 20);
            BuildWoodenCabin(map, surfaceHeights, cabinX, true, rng);

            bool builtPyramid = false;
            bool builtTower = false;
            bool builtSnowOutpost = false;
            bool builtForestCamp = false;

            for (int x = 16; x < map.Width - 20; x += 18)
            {
                if (Math.Abs(x - center) < 24) continue;

                BiomeType biome = map.GetBiome(x);
                if (biome == BiomeType.Desert && !builtPyramid)
                {
                    BuildDesertPyramid(map, surfaceHeights, x, rng);
                    builtPyramid = true;
                }
                else if (biome == BiomeType.Mountains && !builtTower)
                {
                    BuildStoneWatchtower(map, surfaceHeights, x, rng);
                    builtTower = true;
                }
                else if (biome == BiomeType.Snow && !builtSnowOutpost)
                {
                    BuildSnowShelter(map, surfaceHeights, x, rng);
                    builtSnowOutpost = true;
                }
                else if (biome == BiomeType.Forest && !builtForestCamp)
                {
                    BuildWoodenCabin(map, surfaceHeights, x, false, rng);
                    builtForestCamp = true;
                }
            }
        }

        private static void BuildWoodenCabin(WorldMap map, int[] surfaceHeights, int startX, bool isStarterCabin, Random rng)
        {
            const int w = 11;
            const int h = 5;
            startX = Clamp(startX, 2, map.Width - w - 3);
            int floorY = surfaceHeights[startX + w / 2];

            for (int x = startX; x < startX + w; x++)
            {
                for (int y = floorY - h - 2; y < floorY; y++)
                {
                    map.SetBlock(x, y, BlockType.Air);
                    map.SetWall(x, y, WallType.None);
                }

                map.SetBlock(x, floorY, BlockType.Planks);
                for (int fy = floorY + 1; fy <= floorY + 4 && fy < map.Height - 1; fy++)
                {
                    if (!BlockRegistry.IsSolid(map.GetBlock(x, fy)))
                    {
                        map.SetBlock(x, fy, BlockType.Cobblestone);
                    }
                    map.SetWall(x, fy, WallType.DirtWall);
                }
                surfaceHeights[x] = floorY;
            }

            for (int x = startX; x <= startX + w - 1; x++)
            {
                for (int y = floorY - h + 1; y <= floorY - 1; y++)
                {
                    map.SetWall(x, y, WallType.PlankWall);
                }
            }

            for (int y = floorY - h; y < floorY; y++)
            {
                if (y < floorY - 2)
                {
                    map.SetBlock(startX, y, BlockType.Wood);
                    map.SetBlock(startX + w - 1, y, BlockType.Wood);
                }
            }
            map.PlaceDoor(startX, floorY - 1);
            map.PlaceDoor(startX + w - 1, floorY - 1);

            for (int x = startX - 1; x <= startX + w; x++)
            {
                map.SetBlock(x, floorY - h, BlockType.Planks);
            }
            for (int x = startX + 1; x <= startX + w - 2; x++)
            {
                map.SetBlock(x, floorY - h - 1, BlockType.Wood);
            }

            map.SetBlock(startX + 2, floorY - 1, BlockType.CraftingTable);
            map.PlaceBed(startX + 4, floorY - 1);
            map.SetBlock(startX + 7, floorY - 1, BlockType.Chest);
            map.SetBlock(startX + 9, floorY - 1, BlockType.Furnace);
            map.GetOrCreateFurnace(startX + 9, floorY - 1);
            map.SetBlock(startX + 5, floorY - 3, BlockType.Torch);

            ChestContainer chest = map.GetOrCreateChest(startX + 7, floorY - 1, isStarterCabin ? "木屋补给箱" : "林间冒险箱");
            if (isStarterCabin)
            {
                chest.AddItem(ItemType.WoodPickaxe, 1);
                chest.AddItem(ItemType.WoodSword, 1);
                chest.AddItem(ItemType.WoodHammer, 1);
                chest.AddItem(ItemType.WoodHoe, 1);
                chest.AddItem(ItemType.Bow, 1);
                chest.AddItem(ItemType.Arrow, 12);
                chest.AddItem(ItemType.WheatSeeds, rng.Next(4, 8));
                chest.AddItem(ItemType.Torch, 6);
                chest.AddItem(ItemType.Apple, rng.Next(2, 5));
                chest.AddItem(ItemType.Planks, rng.Next(6, 12));
                chest.AddItem(ItemType.Coal, rng.Next(4, 7));
                chest.AddItem(ItemType.RawIron, rng.Next(2, 4));
                chest.AddItem(ItemType.RedstoneDust, rng.Next(8, 14));
                chest.AddItem(ItemType.Slimeball, 2);
                chest.AddItem(ItemType.Lever, 1);
                chest.AddItem(ItemType.PressurePlate, 2);
                chest.AddItem(ItemType.Dirt, rng.Next(3, 7));
            }
            else
            {
                chest.AddItem(ItemType.StoneAxe, 1);
                chest.AddItem(ItemType.String, rng.Next(3, 6));
                chest.AddItem(ItemType.Feather, rng.Next(3, 6));
                chest.AddItem(ItemType.Flint, rng.Next(3, 6));
                chest.AddItem(ItemType.Apple, rng.Next(3, 6));
                chest.AddItem(ItemType.WheatSeeds, rng.Next(4, 8));
                chest.AddItem(ItemType.PlankWall, 12);
                chest.AddItem(ItemType.RawIron, rng.Next(2, 5));
                chest.AddItem(ItemType.RedstoneDust, rng.Next(6, 12));
            }
        }

        private static void BuildDesertPyramid(WorldMap map, int[] surfaceHeights, int startX, Random rng)
        {
            const int baseWidth = 13;
            startX = Clamp(startX, 2, map.Width - baseWidth - 3);
            int floorY = surfaceHeights[startX + baseWidth / 2];

            for (int x = startX; x < startX + baseWidth; x++)
            {
                for (int fy = floorY; fy <= floorY + 4 && fy < map.Height - 1; fy++)
                {
                    map.SetBlock(x, fy, BlockType.Sandstone);
                    map.SetWall(x, fy, WallType.SandstoneWall);
                }
                surfaceHeights[x] = floorY;
            }

            for (int level = 0; level < 6; level++)
            {
                int left = startX + level;
                int right = startX + baseWidth - 1 - level;
                int y = floorY - 1 - level;
                for (int x = left; x <= right; x++)
                {
                    map.SetBlock(x, y, BlockType.Sandstone);
                    map.SetWall(x, y, WallType.SandstoneWall);
                }
            }

            for (int x = startX + 3; x <= startX + baseWidth - 4; x++)
            {
                for (int y = floorY - 3; y <= floorY - 1; y++)
                {
                    map.SetBlock(x, y, BlockType.Air);
                    map.SetWall(x, y, WallType.SandstoneWall);
                }
            }

            map.SetBlock(startX + 1, floorY - 1, BlockType.Air);
            map.SetBlock(startX + 1, floorY - 2, BlockType.Air);
            map.PlaceDoor(startX + 2, floorY - 1);

            int midX = startX + baseWidth / 2;
            map.SetBlock(midX, floorY - 3, BlockType.Torch);
            map.SetBlock(midX, floorY - 1, BlockType.Chest);
            map.SetBlock(midX - 1, floorY, BlockType.GoldOre);
            map.SetBlock(midX, floorY, BlockType.DiamondOre);
            map.SetBlock(midX + 1, floorY, BlockType.GoldOre);

            ChestContainer pyramidChest = map.GetOrCreateChest(midX, floorY - 1, "法老宝藏箱");
            pyramidChest.AddItem(ItemType.IronSword, 1);
            pyramidChest.AddItem(ItemType.GoldIngot, rng.Next(3, 7));
            pyramidChest.AddItem(ItemType.Diamond, rng.Next(2, 4));
            pyramidChest.AddItem(ItemType.CookedMeat, rng.Next(3, 6));
            pyramidChest.AddItem(ItemType.Torch, 8);
            pyramidChest.AddItem(ItemType.Sand, rng.Next(4, 10));
        }

        private static void BuildStoneWatchtower(WorldMap map, int[] surfaceHeights, int startX, Random rng)
        {
            const int w = 7;
            const int h = 9;
            startX = Clamp(startX, 2, map.Width - w - 3);
            int floorY = surfaceHeights[startX + w / 2];

            for (int x = startX; x < startX + w; x++)
            {
                for (int y = floorY - h - 1; y < floorY; y++)
                {
                    map.SetBlock(x, y, BlockType.Air);
                    map.SetWall(x, y, WallType.None);
                }
                for (int fy = floorY; fy <= floorY + 5 && fy < map.Height - 1; fy++)
                {
                    map.SetBlock(x, fy, BlockType.Cobblestone);
                    map.SetWall(x, fy, WallType.StoneWall);
                }
                surfaceHeights[x] = floorY;
            }

            for (int x = startX; x <= startX + w - 1; x++)
            {
                for (int y = floorY - h + 1; y <= floorY - 1; y++)
                {
                    map.SetWall(x, y, WallType.CobbleWall);
                }
            }

            for (int y = floorY - h; y < floorY - 2; y++)
            {
                map.SetBlock(startX, y, BlockType.Cobblestone);
                map.SetBlock(startX + w - 1, y, BlockType.Cobblestone);
            }
            map.PlaceDoor(startX, floorY - 1);
            map.PlaceDoor(startX + w - 1, floorY - 1);

            for (int x = startX + 1; x <= startX + w - 2; x++)
            {
                map.SetBlock(x, floorY - 4, BlockType.Planks);
                map.SetBlock(x, floorY - h, BlockType.Cobblestone);
            }
            map.SetBlock(startX, floorY - h - 1, BlockType.Cobblestone);
            map.SetBlock(startX + 3, floorY - h - 1, BlockType.Cobblestone);
            map.SetBlock(startX + w - 1, floorY - h - 1, BlockType.Cobblestone);

            map.SetBlock(startX + 2, floorY - 1, BlockType.Furnace);
            map.GetOrCreateFurnace(startX + 2, floorY - 1);
            map.SetBlock(startX + 4, floorY - 1, BlockType.Chest);
            map.SetBlock(startX + 3, floorY - 3, BlockType.Torch);
            map.SetBlock(startX + 3, floorY - 6, BlockType.Torch);

            // 山地哨塔矿工奖励箱（附赠全套赤晶器件与材料）
            ChestContainer towerChest = map.GetOrCreateChest(startX + 4, floorY - 1, "石塔赤晶箱");
            towerChest.AddItem(ItemType.IronPickaxe, 1);
            towerChest.AddItem(ItemType.IronIngot, rng.Next(3, 6));
            towerChest.AddItem(ItemType.Coal, rng.Next(6, 12));
            towerChest.AddItem(ItemType.RedstoneDust, rng.Next(12, 20));
            towerChest.AddItem(ItemType.Slimeball, rng.Next(2, 5));
            towerChest.AddItem(ItemType.Repeater, 2);
            towerChest.AddItem(ItemType.RedstoneLamp, 2);
            towerChest.AddItem(ItemType.StickyPiston, 1);
            towerChest.AddItem(ItemType.Dispenser, 1);
            towerChest.AddItem(ItemType.Dropper, 1);
            towerChest.AddItem(ItemType.Arrow, 16);
            towerChest.AddItem(ItemType.CookedMeat, rng.Next(2, 5));
        }

        private static void BuildSnowShelter(WorldMap map, int[] surfaceHeights, int startX, Random rng)
        {
            const int w = 7;
            const int h = 4;
            startX = Clamp(startX, 2, map.Width - w - 3);
            int floorY = surfaceHeights[startX + w / 2];

            for (int x = startX; x < startX + w; x++)
            {
                for (int y = floorY - h - 1; y < floorY; y++)
                {
                    map.SetBlock(x, y, BlockType.Air);
                    map.SetWall(x, y, WallType.None);
                }
                map.SetBlock(x, floorY, BlockType.Cobblestone);
                for (int fy = floorY + 1; fy <= floorY + 4 && fy < map.Height - 1; fy++)
                {
                    if (!BlockRegistry.IsSolid(map.GetBlock(x, fy)))
                    {
                        map.SetBlock(x, fy, BlockType.Stone);
                    }
                    map.SetWall(x, fy, WallType.StoneWall);
                }
                surfaceHeights[x] = floorY;
            }

            for (int x = startX; x <= startX + w - 1; x++)
            {
                for (int y = floorY - h + 1; y <= floorY - 1; y++)
                {
                    map.SetWall(x, y, WallType.PlankWall);
                }
            }

            for (int y = floorY - h; y < floorY - 2; y++)
            {
                map.SetBlock(startX, y, BlockType.SnowGrass);
                map.SetBlock(startX + w - 1, y, BlockType.SnowGrass);
            }
            map.PlaceDoor(startX, floorY - 1);
            map.PlaceDoor(startX + w - 1, floorY - 1);

            for (int x = startX; x < startX + w; x++)
            {
                map.SetBlock(x, floorY - h, BlockType.SnowGrass);
            }
            map.SetBlock(startX + 3, floorY - 2, BlockType.Torch);
            map.SetBlock(startX + 2, floorY - 1, BlockType.CraftingTable);
            map.SetBlock(startX + 4, floorY - 1, BlockType.Chest);

            ChestContainer snowChest = map.GetOrCreateChest(startX + 4, floorY - 1, "雪原补给箱");
            snowChest.AddItem(ItemType.StonePickaxe, 1);
            snowChest.AddItem(ItemType.StoneHammer, 1);
            snowChest.AddItem(ItemType.CookedMeat, rng.Next(3, 6));
            snowChest.AddItem(ItemType.WoodDoor, 2);
            snowChest.AddItem(ItemType.Bed, 1);
            snowChest.AddItem(ItemType.Coal, rng.Next(4, 9));
        }

        private static void PlaceVegetation(WorldMap map, int[] surfaceHeights, Random rng)
        {
            int center = map.Width / 2;
            int lastFeatureX = -10;

            for (int x = 5; x < map.Width - 5; x++)
            {
                if (Math.Abs(x - center) < 4) continue;

                BiomeType biome = map.GetBiome(x);
                int sy = surfaceHeights[x];
                BlockType surface = map.GetBlock(x, sy);

                if (biome == BiomeType.Desert)
                {
                    if (x - lastFeatureX >= 6 && surface == BlockType.Sand && map.GetBlock(x, sy - 1) == BlockType.Air && rng.NextDouble() < 0.24)
                    {
                        int cactusH = rng.Next(2, 5);
                        for (int h = 1; h <= cactusH; h++)
                        {
                            map.SetBlock(x, sy - h, BlockType.Cactus);
                        }
                        lastFeatureX = x;
                    }
                }
                else if (biome == BiomeType.Plains || biome == BiomeType.Forest || biome == BiomeType.Snow)
                {
                    int minGap = (biome == BiomeType.Forest) ? 5 : 8;
                    double chance = (biome == BiomeType.Forest) ? 0.55 : 0.24;

                    if (x - lastFeatureX >= minGap
                        && (surface == BlockType.Grass || surface == BlockType.SnowGrass)
                        && map.GetBlock(x, sy - 1) == BlockType.Air
                        && map.GetBlock(x - 1, sy - 1) == BlockType.Air
                        && map.GetBlock(x + 1, sy - 1) == BlockType.Air
                        && rng.NextDouble() < chance)
                    {
                        if (biome == BiomeType.Snow) GrowPineTree(map, x, sy, rng);
                        else GrowOakTree(map, x, sy, rng);
                        lastFeatureX = x;
                    }
                }
            }
        }

        private static void GrowOakTree(WorldMap map, int x, int sy, Random rng)
        {
            int trunkH = rng.Next(4, 7);
            if (sy - trunkH - 3 < 2) return;

            for (int h = 1; h <= trunkH; h++)
            {
                if (map.GetWall(x, sy - h) == WallType.None)
                {
                    map.SetWall(x, sy - h, WallType.TreeTrunk);
                }
            }

            int topY = sy - trunkH;
            for (int dy = -2; dy <= 0; dy++)
            {
                int radius = (dy == -2) ? 1 : 2;
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int lx = x + dx;
                    int ly = topY + dy;
                    if (map.IsInBounds(lx, ly) && map.GetWall(lx, ly) == WallType.None && map.GetBlock(lx, ly) == BlockType.Air)
                    {
                        map.SetWall(lx, ly, WallType.TreeLeaves);
                    }
                }
            }
        }

        private static void GrowPineTree(WorldMap map, int x, int sy, Random rng)
        {
            int trunkH = rng.Next(5, 8);
            if (sy - trunkH - 2 < 2) return;

            for (int h = 1; h <= trunkH; h++)
            {
                if (map.GetWall(x, sy - h) == WallType.None)
                {
                    map.SetWall(x, sy - h, WallType.TreeTrunk);
                }
            }

            int topY = sy - trunkH;
            for (int dy = -2; dy <= 1; dy++)
            {
                int radius = (dy == -2) ? 0 : (dy == -1 ? 1 : 2);
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int lx = x + dx;
                    int ly = topY + dy;
                    if (map.IsInBounds(lx, ly) && map.GetWall(lx, ly) == WallType.None && map.GetBlock(lx, ly) == BlockType.Air)
                    {
                        map.SetWall(lx, ly, WallType.TreeLeaves);
                    }
                }
            }
        }

        public static void FindSafeSpawn(WorldMap map, double playerWidth, double playerHeight, out double spawnX, out double spawnY)
        {
            int centerX = map.Width / 2;

            for (int offset = 0; offset < map.Width / 2 - 4; offset++)
            {
                int[] candidates = offset == 0
                    ? new int[] { centerX }
                    : new int[] { centerX + offset, centerX - offset };

                for (int i = 0; i < candidates.Length; i++)
                {
                    int col = candidates[i];
                    if (col < 3 || col >= map.Width - 3) continue;

                    int groundY = map.GetGroundSurfaceY(col);
                    if (groundY >= 5 && groundY < map.Height - 1)
                    {
                        if (map.GetBlock(col, groundY - 1) == BlockType.Air
                            && map.GetBlock(col, groundY - 2) == BlockType.Air
                            && map.GetBlock(col, groundY - 3) == BlockType.Air)
                        {
                            spawnX = col + (1.0 - playerWidth) * 0.5;
                            spawnY = groundY - playerHeight - 0.01;
                            return;
                        }
                    }
                }
            }

            spawnX = centerX;
            spawnY = 4.0;
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
