using System;
using System.Collections.Generic;
using System.Text;
using PixelSandbox2D.Circuit;
using PixelSandbox2D.Core;

namespace PixelSandbox2D.World
{
    /// <summary>
    /// 双层二维地图（默认 360×96）：
    /// 1) 前景方块层 (_blocks)：实体方块、矿物、功能设施、火把、赤晶器件与两格木门；
    /// 2) 背景墙层 (_walls)：地下自然岩土墙、可穿行背景树木与室内安全背景墙。
    /// </summary>
    internal sealed class WorldMap
    {
        public const int DefaultWidth = 360;
        public const int DefaultHeight = 96;
        public const double TileSize = 32.0;

        private readonly BlockType[,] _blocks;
        private readonly WallType[,] _walls;
        private readonly byte[,] _power;
        private readonly BiomeType[] _biomes;
        private readonly Dictionary<long, ChestContainer> _chests = new Dictionary<long, ChestContainer>();
        private readonly Dictionary<long, FurnaceContainer> _furnaces = new Dictionary<long, FurnaceContainer>();
        private readonly Dictionary<long, RepeaterState> _repeaters = new Dictionary<long, RepeaterState>();

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int Seed { get; set; }

        public IEnumerable<ChestContainer> AllChests
        {
            get { return _chests.Values; }
        }

        public IEnumerable<FurnaceContainer> AllFurnaces
        {
            get { return _furnaces.Values; }
        }

        public WorldMap(int width, int height, int seed)
        {
            if (width < 32)
            {
                throw new ArgumentOutOfRangeException("width", "地图宽度不能小于 32。");
            }

            if (height < 24)
            {
                throw new ArgumentOutOfRangeException("height", "地图高度不能小于 24。");
            }

            Width = width;
            Height = height;
            Seed = seed;
            _blocks = new BlockType[width, height];
            _walls = new WallType[width, height];
            _power = new byte[width, height];
            _biomes = new BiomeType[width];
        }

        public bool IsInBounds(int x, int y)
        {
            return x >= 0 && x < Width && y >= 0 && y < Height;
        }

        public BlockType GetBlock(int x, int y)
        {
            if (!IsInBounds(x, y))
            {
                return BlockType.Air;
            }

            return _blocks[x, y];
        }

        public void SetBlock(int x, int y, BlockType type)
        {
            if (!IsInBounds(x, y))
            {
                return;
            }

            _blocks[x, y] = type;
        }

        public WallType GetWall(int x, int y)
        {
            if (!IsInBounds(x, y))
            {
                return WallType.None;
            }

            return _walls[x, y];
        }

        public void SetWall(int x, int y, WallType wallType)
        {
            if (!IsInBounds(x, y))
            {
                return;
            }

            _walls[x, y] = wallType;
        }

        public byte GetPower(int x, int y)
        {
            if (!IsInBounds(x, y)) return 0;
            return _power[x, y];
        }

        public void SetPower(int x, int y, byte power)
        {
            if (!IsInBounds(x, y)) return;
            _power[x, y] = power;
        }

        public BiomeType GetBiome(int x)
        {
            if (x < 0)
            {
                return _biomes[0];
            }

            if (x >= Width)
            {
                return _biomes[Width - 1];
            }

            return _biomes[x];
        }

        public void SetBiome(int x, BiomeType biome)
        {
            if (x >= 0 && x < Width)
            {
                _biomes[x] = biome;
            }
        }

        /// <summary>
        /// 左右空气墙与底部边界均视为实体不可穿越，彻底杜绝越界索引异常。
        /// </summary>
        public bool IsSolid(int x, int y)
        {
            if (x < 0 || x >= Width || y >= Height)
            {
                return true;
            }

            if (y < 0)
            {
                return false;
            }

            return BlockRegistry.IsSolid(_blocks[x, y]);
        }

        public bool IsBedrockBoundary(int y)
        {
            return y >= Height - 1;
        }

        public bool HasSolidNeighbor(int x, int y)
        {
            return (IsInBounds(x - 1, y) && BlockRegistry.IsSolid(_blocks[x - 1, y]))
                || (IsInBounds(x + 1, y) && BlockRegistry.IsSolid(_blocks[x + 1, y]))
                || (IsInBounds(x, y - 1) && BlockRegistry.IsSolid(_blocks[x, y - 1]))
                || (IsInBounds(x, y + 1) && BlockRegistry.IsSolid(_blocks[x, y + 1]));
        }

        public bool HasWallOrSolidSupport(int x, int y)
        {
            if (HasSolidNeighbor(x, y))
            {
                return true;
            }

            return (IsInBounds(x, y) && _walls[x, y] != WallType.None)
                || (IsInBounds(x - 1, y) && _walls[x - 1, y] != WallType.None)
                || (IsInBounds(x + 1, y) && _walls[x + 1, y] != WallType.None)
                || (IsInBounds(x, y - 1) && _walls[x, y - 1] != WallType.None)
                || (IsInBounds(x, y + 1) && _walls[x, y + 1] != WallType.None);
        }

        public bool PlaceDoor(int x, int bottomY)
        {
            if (!IsInBounds(x, bottomY) || !IsInBounds(x, bottomY - 1))
            {
                return false;
            }

            _blocks[x, bottomY] = BlockType.DoorClosedBottom;
            _blocks[x, bottomY - 1] = BlockType.DoorClosedTop;
            return true;
        }

        public void GetDoorVerticalBounds(int x, int y, out int topY, out int bottomY)
        {
            BlockType b = GetBlock(x, y);
            if (BlockRegistry.IsDoorTop(b))
            {
                topY = y;
                bottomY = y + 1;
            }
            else
            {
                topY = y - 1;
                bottomY = y;
            }
        }

        public bool BreakDoorAt(int x, int y)
        {
            BlockType b = GetBlock(x, y);
            if (!BlockRegistry.IsDoor(b))
            {
                return false;
            }

            int topY;
            int bottomY;
            GetDoorVerticalBounds(x, y, out topY, out bottomY);

            if (IsInBounds(x, topY) && BlockRegistry.IsDoor(GetBlock(x, topY)))
            {
                _blocks[x, topY] = BlockType.Air;
            }

            if (IsInBounds(x, bottomY) && BlockRegistry.IsDoor(GetBlock(x, bottomY)))
            {
                _blocks[x, bottomY] = BlockType.Air;
            }

            return true;
        }

        public bool PlaceBed(int leftX, int y)
        {
            if (!IsInBounds(leftX, y) || !IsInBounds(leftX + 1, y))
            {
                return false;
            }

            _blocks[leftX, y] = BlockType.BedLeft;
            _blocks[leftX + 1, y] = BlockType.BedRight;
            return true;
        }

        public void GetBedHorizontalBounds(int x, int y, out int leftX, out int rightX)
        {
            if (GetBlock(x, y) == BlockType.BedLeft)
            {
                leftX = x;
                rightX = x + 1;
            }
            else
            {
                leftX = x - 1;
                rightX = x;
            }
        }

        public bool BreakBedAt(int x, int y)
        {
            BlockType b = GetBlock(x, y);
            if (!BlockRegistry.IsBed(b))
            {
                return false;
            }

            int leftX;
            int rightX;
            GetBedHorizontalBounds(x, y, out leftX, out rightX);

            if (IsInBounds(leftX, y) && BlockRegistry.IsBed(GetBlock(leftX, y)))
            {
                _blocks[leftX, y] = BlockType.Air;
            }

            if (IsInBounds(rightX, y) && BlockRegistry.IsBed(GetBlock(rightX, y)))
            {
                _blocks[rightX, y] = BlockType.Air;
            }

            return true;
        }

        private static long MakeChestKey(int x, int y)
        {
            return (((long)x) << 32) ^ (uint)y;
        }

        public ChestContainer GetOrCreateChest(int x, int y, string title = "储物箱")
        {
            long key = MakeChestKey(x, y);
            ChestContainer chest;
            if (!_chests.TryGetValue(key, out chest))
            {
                chest = new ChestContainer(x, y, title);
                _chests[key] = chest;
            }

            return chest;
        }

        public ChestContainer GetChest(int x, int y)
        {
            ChestContainer chest;
            _chests.TryGetValue(MakeChestKey(x, y), out chest);
            return chest;
        }

        public ChestContainer RemoveChest(int x, int y)
        {
            long key = MakeChestKey(x, y);
            ChestContainer chest;
            if (_chests.TryGetValue(key, out chest))
            {
                _chests.Remove(key);
                return chest;
            }

            return null;
        }

        public void SetChest(ChestContainer chest)
        {
            if (chest != null)
            {
                _chests[MakeChestKey(chest.TileX, chest.TileY)] = chest;
            }
        }

        public FurnaceContainer GetOrCreateFurnace(int x, int y)
        {
            long key = MakeChestKey(x, y);
            FurnaceContainer f;
            if (!_furnaces.TryGetValue(key, out f))
            {
                f = new FurnaceContainer(x, y);
                _furnaces[key] = f;
            }
            return f;
        }

        public FurnaceContainer GetFurnace(int x, int y)
        {
            FurnaceContainer f;
            _furnaces.TryGetValue(MakeChestKey(x, y), out f);
            return f;
        }

        public FurnaceContainer RemoveFurnace(int x, int y)
        {
            long key = MakeChestKey(x, y);
            FurnaceContainer f;
            if (_furnaces.TryGetValue(key, out f))
            {
                _furnaces.Remove(key);
                return f;
            }
            return null;
        }

        public void SetFurnace(FurnaceContainer furnace)
        {
            if (furnace != null)
            {
                _furnaces[MakeChestKey(furnace.TileX, furnace.TileY)] = furnace;
            }
        }

        public bool IsFurnaceBurning(int x, int y)
        {
            FurnaceContainer f = GetFurnace(x, y);
            return f != null && f.IsBurning;
        }

        public RepeaterState GetOrCreateRepeater(int x, int y)
        {
            long key = MakeChestKey(x, y);
            RepeaterState rep;
            if (!_repeaters.TryGetValue(key, out rep))
            {
                rep = new RepeaterState();
                _repeaters[key] = rep;
            }
            return rep;
        }

        public void RemoveRepeater(int x, int y)
        {
            _repeaters.Remove(MakeChestKey(x, y));
        }

        public bool HasBlockNear(double centerX, double centerY, int radiusTiles, BlockType targetBlock)
        {
            int cx = (int)Math.Floor(centerX);
            int cy = (int)Math.Floor(centerY);

            int minX = Math.Max(0, cx - radiusTiles);
            int maxX = Math.Min(Width - 1, cx + radiusTiles);
            int minY = Math.Max(0, cy - radiusTiles);
            int maxY = Math.Min(Height - 1, cy + radiusTiles);

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (_blocks[x, y] == targetBlock)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public int GetTopSolidY(int x)
        {
            if (x < 0 || x >= Width)
            {
                return Height - 1;
            }

            for (int y = 0; y < Height; y++)
            {
                if (BlockRegistry.IsSolid(_blocks[x, y]))
                {
                    return y;
                }
            }

            return Height - 1;
        }

        public int GetGroundSurfaceY(int x)
        {
            if (x < 0 || x >= Width)
            {
                return Height - 1;
            }

            for (int y = 0; y < Height; y++)
            {
                BlockType b = _blocks[x, y];
                if (b == BlockType.Grass || b == BlockType.Dirt || b == BlockType.Sand || b == BlockType.SnowGrass || b == BlockType.Stone || b == BlockType.Sandstone || b == BlockType.Cobblestone || b == BlockType.Planks)
                {
                    return y;
                }
            }

            return GetTopSolidY(x);
        }

        public string EncodeRle()
        {
            return EncodeGridRle(Width, Height, delegate(int x, int y) { return (int)_blocks[x, y]; });
        }

        public string EncodeWallsRle()
        {
            return EncodeGridRle(Width, Height, delegate(int x, int y) { return (int)_walls[x, y]; });
        }

        public string EncodeBiomesRle()
        {
            StringBuilder sb = new StringBuilder(64);
            BiomeType current = _biomes[0];
            int run = 0;
            bool first = true;

            for (int x = 0; x < Width; x++)
            {
                if (_biomes[x] == current)
                {
                    run++;
                }
                else
                {
                    if (!first) sb.Append(',');
                    sb.Append((int)current);
                    sb.Append(':');
                    sb.Append(run);
                    first = false;
                    current = _biomes[x];
                    run = 1;
                }
            }

            if (run > 0)
            {
                if (!first) sb.Append(',');
                sb.Append((int)current);
                sb.Append(':');
                sb.Append(run);
            }

            return sb.ToString();
        }

        public static WorldMap DecodeRle(string blocksRle, string wallsRle, string biomesRle, int width, int height, int seed)
        {
            if (string.IsNullOrWhiteSpace(blocksRle))
            {
                throw new FormatException("存档地图数据为空。");
            }

            WorldMap map = new WorldMap(width, height, seed);

            DecodeGridRle(blocksRle, width, height, delegate(int x, int y, int val)
            {
                if (!BlockRegistry.IsValidBlockByte(val))
                {
                    throw new FormatException("无效的方块编号: " + val);
                }
                map._blocks[x, y] = (BlockType)val;
            });

            if (!string.IsNullOrWhiteSpace(wallsRle))
            {
                DecodeGridRle(wallsRle, width, height, delegate(int x, int y, int val)
                {
                    if (!WallRegistry.IsValidWallByte(val))
                    {
                        throw new FormatException("无效的背景墙编号: " + val);
                    }
                    map._walls[x, y] = (WallType)val;
                });
            }

            if (!string.IsNullOrWhiteSpace(biomesRle))
            {
                DecodeBiomes(map, biomesRle);
            }

            return map;
        }

        private static string EncodeGridRle(int width, int height, Func<int, int, int> getter)
        {
            StringBuilder sb = new StringBuilder(width * height / 4);
            int current = getter(0, 0);
            int runLength = 0;
            bool first = true;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int val = getter(x, y);
                    if (val == current)
                    {
                        runLength++;
                    }
                    else
                    {
                        if (!first) sb.Append(',');
                        sb.Append(current);
                        sb.Append(':');
                        sb.Append(runLength);
                        first = false;
                        current = val;
                        runLength = 1;
                    }
                }
            }

            if (runLength > 0)
            {
                if (!first) sb.Append(',');
                sb.Append(current);
                sb.Append(':');
                sb.Append(runLength);
            }

            return sb.ToString();
        }

        private static void DecodeGridRle(string encoded, int width, int height, Action<int, int, int> setter)
        {
            int totalCells = width * height;
            int cursor = 0;
            string[] tokens = encoded.Split(',');

            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i];
                if (string.IsNullOrWhiteSpace(token))
                {
                    continue;
                }

                int colonIndex = token.IndexOf(':');
                if (colonIndex <= 0 || colonIndex >= token.Length - 1)
                {
                    throw new FormatException("无效的 RLE 标记: " + token);
                }

                int val;
                int count;
                if (!int.TryParse(token.Substring(0, colonIndex), out val)
                    || !int.TryParse(token.Substring(colonIndex + 1), out count)
                    || count <= 0)
                {
                    throw new FormatException("无效的 RLE 数值: " + token);
                }

                for (int c = 0; c < count; c++)
                {
                    if (cursor >= totalCells)
                    {
                        throw new FormatException("存档网格数量超出尺寸声明。");
                    }

                    int x = cursor % width;
                    int y = cursor / width;
                    setter(x, y, val);
                    cursor++;
                }
            }

            if (cursor != totalCells)
            {
                throw new FormatException("存档网格数量与宽高不匹配。");
            }
        }

        private static void DecodeBiomes(WorldMap map, string biomesRle)
        {
            int cursor = 0;
            string[] tokens = biomesRle.Split(',');
            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i];
                int colon = token.IndexOf(':');
                if (colon <= 0 || colon >= token.Length - 1)
                {
                    continue;
                }

                int biomeId;
                int count;
                if (int.TryParse(token.Substring(0, colon), out biomeId)
                    && int.TryParse(token.Substring(colon + 1), out count)
                    && biomeId >= 0 && biomeId <= 4 && count > 0)
                {
                    BiomeType biome = (BiomeType)biomeId;
                    for (int c = 0; c < count && cursor < map.Width; c++)
                    {
                        map._biomes[cursor++] = biome;
                    }
                }
            }
        }
    }
}
