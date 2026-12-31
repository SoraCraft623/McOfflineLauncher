using System;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Rendering
{
    /// <summary>
    /// 2D 平滑跟随摄像机，支持视口裁剪与屏幕/世界坐标互转。
    /// 坐标单位为像素（对应世界左上角偏移）。
    /// </summary>
    internal sealed class Camera2D
    {
        private const double FollowSharpness = 9.0;

        public double X { get; private set; }
        public double Y { get; private set; }
        public double ViewportWidth { get; private set; }
        public double ViewportHeight { get; private set; }
        public double TileSize { get; private set; }

        public Camera2D(double tileSize)
        {
            TileSize = tileSize > 4.0 ? tileSize : WorldMap.TileSize;
            ViewportWidth = 800.0;
            ViewportHeight = 480.0;
        }

        public void SetViewportSize(double width, double height)
        {
            ViewportWidth = Math.Max(1.0, width);
            ViewportHeight = Math.Max(1.0, height);
        }

        public void SnapToTarget(double targetTileX, double targetTileY, WorldMap map)
        {
            double desiredX = targetTileX * TileSize - ViewportWidth * 0.5;
            double desiredY = targetTileY * TileSize - ViewportHeight * 0.5;
            ClampAndAssign(desiredX, desiredY, map);
        }

        public void Follow(double targetTileX, double targetTileY, WorldMap map, double dt)
        {
            double desiredX = targetTileX * TileSize - ViewportWidth * 0.5;
            double desiredY = targetTileY * TileSize - ViewportHeight * 0.5;

            double factor = 1.0 - Math.Exp(-FollowSharpness * dt);
            double nextX = X + (desiredX - X) * factor;
            double nextY = Y + (desiredY - Y) * factor;

            ClampAndAssign(nextX, nextY, map);
        }

        public double WorldToScreenX(double worldTileX)
        {
            return worldTileX * TileSize - X;
        }

        public double WorldToScreenY(double worldTileY)
        {
            return worldTileY * TileSize - Y;
        }

        public void ScreenToWorldTile(double screenX, double screenY, out int tileX, out int tileY)
        {
            double worldPixelX = screenX + X;
            double worldPixelY = screenY + Y;
            tileX = (int)Math.Floor(worldPixelX / TileSize);
            tileY = (int)Math.Floor(worldPixelY / TileSize);
        }

        public void GetVisibleTileBounds(WorldMap map, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = Math.Max(0, (int)Math.Floor(X / TileSize) - 1);
            maxX = Math.Min(map.Width - 1, (int)Math.Ceiling((X + ViewportWidth) / TileSize) + 1);
            minY = Math.Max(0, (int)Math.Floor(Y / TileSize) - 1);
            maxY = Math.Min(map.Height - 1, (int)Math.Ceiling((Y + ViewportHeight) / TileSize) + 1);
        }

        private void ClampAndAssign(double rawX, double rawY, WorldMap map)
        {
            double worldPixelW = map.Width * TileSize;
            double worldPixelH = map.Height * TileSize;

            if (worldPixelW <= ViewportWidth)
            {
                X = (worldPixelW - ViewportWidth) * 0.5;
            }
            else
            {
                X = Clamp(rawX, 0.0, worldPixelW - ViewportWidth);
            }

            if (worldPixelH <= ViewportHeight)
            {
                Y = (worldPixelH - ViewportHeight) * 0.5;
            }
            else
            {
                Y = Clamp(rawY, 0.0, worldPixelH - ViewportHeight);
            }
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
