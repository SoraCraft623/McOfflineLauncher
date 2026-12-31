using System;
using System.Collections.Generic;
using PixelSandbox2D.Core;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Entities
{
    internal struct PathNode
    {
        public int X;
        public int Y;
        public bool RequiresJump;

        public PathNode(int x, int y, bool requiresJump)
        {
            X = x;
            Y = y;
            RequiresJump = requiresJump;
        }
    }

    /// <summary>
    /// 2D 网格 A* 寻路器：
    /// 支持平地行走、跳上 1 格台阶、跨越 1 格沟壑、安全下落（≤3 格，拒绝盲目跳崖）、绕开仙人掌与关着的门；
    /// 若目标暂时不可达，会返回通往最接近目标的安全站立点的局部路径。
    /// </summary>
    internal static class MobPathfinder
    {
        private const int MaxHorizontalRadius = 24;
        private const int MaxVerticalRadius = 14;
        private const int MaxNodeExpansions = 260;
        private const int MaxSafeDropTiles = 3;

        private sealed class SearchNode
        {
            public int X;
            public int Y;
            public bool RequiresJump;
            public double G;
            public double F;
            public SearchNode Parent;
        }

        public static List<PathNode> FindPath(
            WorldMap map,
            int startX,
            int startY,
            int goalX,
            int goalY,
            int mobHeightTiles)
        {
            if (map == null)
            {
                return null;
            }

            int heightTiles = Math.Max(1, mobHeightTiles);

            int sx;
            int sy;
            if (!TrySnapToStandable(map, startX, startY, heightTiles, out sx, out sy))
            {
                return null;
            }

            int gx;
            int gy;
            if (!TrySnapToStandable(map, goalX, goalY, heightTiles, out gx, out gy))
            {
                gx = Clamp(goalX, 1, map.Width - 2);
                gy = Clamp(goalY, heightTiles, map.Height - 2);
            }

            if (sx == gx && sy == gy)
            {
                return new List<PathNode>();
            }

            int minX = Math.Max(1, Math.Min(sx, gx) - 8);
            int maxX = Math.Min(map.Width - 2, Math.Max(sx, gx) + 8);
            minX = Math.Max(minX, sx - MaxHorizontalRadius);
            maxX = Math.Min(maxX, sx + MaxHorizontalRadius);

            int minY = Math.Max(heightTiles, sy - MaxVerticalRadius);
            int maxY = Math.Min(map.Height - 2, sy + MaxVerticalRadius);

            List<SearchNode> open = new List<SearchNode>(64);
            Dictionary<long, double> bestG = new Dictionary<long, double>(128);
            HashSet<long> closed = new HashSet<long>();

            SearchNode startNode = new SearchNode
            {
                X = sx,
                Y = sy,
                RequiresJump = false,
                G = 0.0,
                F = Heuristic(sx, sy, gx, gy),
                Parent = null
            };

            open.Add(startNode);
            bestG[MakeKey(sx, sy)] = 0.0;

            SearchNode closestNode = startNode;
            double closestDist = Heuristic(sx, sy, gx, gy);

            int expansions = 0;
            List<PathNode> neighbors = new List<PathNode>(8);

            while (open.Count > 0 && expansions < MaxNodeExpansions)
            {
                int bestIdx = 0;
                double bestF = open[0].F;
                for (int i = 1; i < open.Count; i++)
                {
                    if (open[i].F < bestF)
                    {
                        bestF = open[i].F;
                        bestIdx = i;
                    }
                }

                SearchNode current = open[bestIdx];
                open.RemoveAt(bestIdx);

                long curKey = MakeKey(current.X, current.Y);
                if (closed.Contains(curKey))
                {
                    continue;
                }
                closed.Add(curKey);
                expansions++;

                double hNow = Heuristic(current.X, current.Y, gx, gy);
                if (hNow < closestDist)
                {
                    closestDist = hNow;
                    closestNode = current;
                }

                if (current.X == gx && current.Y == gy)
                {
                    return ReconstructPath(current);
                }

                neighbors.Clear();
                CollectNeighbors(map, current.X, current.Y, heightTiles, minX, maxX, minY, maxY, neighbors);

                for (int i = 0; i < neighbors.Count; i++)
                {
                    PathNode nb = neighbors[i];
                    long nbKey = MakeKey(nb.X, nb.Y);
                    if (closed.Contains(nbKey))
                    {
                        continue;
                    }

                    double stepCost = ComputeTransitionCost(map, current.X, current.Y, nb);
                    double tentativeG = current.G + stepCost;

                    double prevG;
                    if (!bestG.TryGetValue(nbKey, out prevG) || tentativeG < prevG)
                    {
                        bestG[nbKey] = tentativeG;
                        open.Add(new SearchNode
                        {
                            X = nb.X,
                            Y = nb.Y,
                            RequiresJump = nb.RequiresJump,
                            G = tentativeG,
                            F = tentativeG + Heuristic(nb.X, nb.Y, gx, gy),
                            Parent = current
                        });
                    }
                }
            }

            if (closestNode != startNode)
            {
                return ReconstructPath(closestNode);
            }

            return null;
        }

        public static bool IsStandable(WorldMap map, int x, int y, int heightTiles)
        {
            if (x < 1 || x >= map.Width - 1 || y < heightTiles || y >= map.Height - 1)
            {
                return false;
            }

            BlockType floor = map.GetBlock(x, y + 1);
            if (!BlockRegistry.IsSolid(floor) || BlockRegistry.Get(floor).DealsContactDamage)
            {
                return false;
            }

            for (int dy = 0; dy < heightTiles; dy++)
            {
                BlockType bodyBlock = map.GetBlock(x, y - dy);
                if (BlockRegistry.IsSolid(bodyBlock) || BlockRegistry.Get(bodyBlock).DealsContactDamage)
                {
                    return false;
                }
            }

            return true;
        }

        public static bool IsSafeStepDirection(WorldMap map, int x, int footY, int dir, int heightTiles, int maxDrop)
        {
            int nx = x + dir;
            if (nx < 1 || nx >= map.Width - 1)
            {
                return false;
            }

            if (IsStandable(map, nx, footY, heightTiles) || IsStandable(map, nx, footY - 1, heightTiles))
            {
                return !IsTouchingHazard(map, nx, footY);
            }

            for (int d = 1; d <= maxDrop; d++)
            {
                if (IsStandable(map, nx, footY + d, heightTiles))
                {
                    return !IsTouchingHazard(map, nx, footY + d);
                }
            }

            return false;
        }

        private static void CollectNeighbors(
            WorldMap map,
            int cx,
            int cy,
            int heightTiles,
            int minX,
            int maxX,
            int minY,
            int maxY,
            List<PathNode> results)
        {
            int[] dirs = new int[] { -1, 1 };
            for (int d = 0; d < dirs.Length; d++)
            {
                int dir = dirs[d];
                int nx = cx + dir;
                if (nx < minX || nx > maxX)
                {
                    continue;
                }

                if (IsStandable(map, nx, cy, heightTiles))
                {
                    results.Add(new PathNode(nx, cy, false));
                }

                int stepUpY = cy - 1;
                if (stepUpY >= minY
                    && !map.IsSolid(cx, cy - heightTiles)
                    && IsStandable(map, nx, stepUpY, heightTiles))
                {
                    results.Add(new PathNode(nx, stepUpY, true));
                }

                bool canEnterAdjAir = !map.IsSolid(nx, cy) && (heightTiles < 2 || !map.IsSolid(nx, cy - 1));
                if (canEnterAdjAir && !map.IsSolid(nx, cy + 1))
                {
                    for (int drop = 1; drop <= MaxSafeDropTiles; drop++)
                    {
                        int ny = cy + drop;
                        if (ny > maxY)
                        {
                            break;
                        }

                        if (map.IsSolid(nx, ny))
                        {
                            break;
                        }

                        if (IsStandable(map, nx, ny, heightTiles))
                        {
                            results.Add(new PathNode(nx, ny, false));
                            break;
                        }
                    }

                    int jumpX = cx + dir * 2;
                    if (jumpX >= minX && jumpX <= maxX
                        && !map.IsSolid(cx, cy - heightTiles)
                        && !map.IsSolid(nx, cy - heightTiles))
                    {
                        if (IsStandable(map, jumpX, cy, heightTiles))
                        {
                            results.Add(new PathNode(jumpX, cy, true));
                        }
                        else if (cy - 1 >= minY && IsStandable(map, jumpX, cy - 1, heightTiles))
                        {
                            results.Add(new PathNode(jumpX, cy - 1, true));
                        }
                    }
                }
            }
        }

        private static double ComputeTransitionCost(WorldMap map, int cx, int cy, PathNode nb)
        {
            double cost = 1.0;
            int dx = Math.Abs(nb.X - cx);
            int dy = nb.Y - cy;

            if (dx >= 2)
            {
                cost = 1.85;
            }
            else if (dy < 0)
            {
                cost = 1.35;
            }
            else if (dy > 0)
            {
                cost = 1.0 + dy * 0.25;
            }

            if (IsTouchingHazard(map, nb.X, nb.Y))
            {
                cost += 8.0;
            }

            return cost;
        }

        private static bool IsTouchingHazard(WorldMap map, int x, int y)
        {
            return BlockRegistry.Get(map.GetBlock(x - 1, y)).DealsContactDamage
                || BlockRegistry.Get(map.GetBlock(x + 1, y)).DealsContactDamage
                || BlockRegistry.Get(map.GetBlock(x, y)).DealsContactDamage
                || BlockRegistry.Get(map.GetBlock(x, y + 1)).DealsContactDamage;
        }

        private static bool TrySnapToStandable(WorldMap map, int x, int y, int heightTiles, out int sx, out int sy)
        {
            int cx = Clamp(x, 1, map.Width - 2);
            int cy = Clamp(y, heightTiles, map.Height - 2);

            if (IsStandable(map, cx, cy, heightTiles))
            {
                sx = cx;
                sy = cy;
                return true;
            }

            for (int dy = 1; dy <= 5; dy++)
            {
                if (IsStandable(map, cx, cy + dy, heightTiles))
                {
                    sx = cx;
                    sy = cy + dy;
                    return true;
                }
            }

            for (int dy = 1; dy <= 3; dy++)
            {
                if (IsStandable(map, cx, cy - dy, heightTiles))
                {
                    sx = cx;
                    sy = cy - dy;
                    return true;
                }
            }

            sx = cx;
            sy = cy;
            return false;
        }

        private static List<PathNode> ReconstructPath(SearchNode target)
        {
            List<PathNode> reversed = new List<PathNode>(32);
            SearchNode cur = target;
            while (cur != null && cur.Parent != null)
            {
                reversed.Add(new PathNode(cur.X, cur.Y, cur.RequiresJump));
                cur = cur.Parent;
            }

            reversed.Reverse();
            return reversed;
        }

        private static double Heuristic(int x1, int y1, int x2, int y2)
        {
            return Math.Abs(x1 - x2) + Math.Abs(y1 - y2) * 1.15;
        }

        private static long MakeKey(int x, int y)
        {
            return (((long)x) << 32) ^ (uint)y;
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
