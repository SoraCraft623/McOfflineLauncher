using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PixelSandbox2D.Core;
using PixelSandbox2D.Entities;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Rendering
{
    /// <summary>
    /// 纯代码 WPF 2D 生存渲染器（高分屏 DPI 适配）：
    /// 绘制多群系方块、矿脉、工作台/熔炉/火把光照、赤晶电路器件、动物与怪物、箭矢、半透明悬停预览框与生存 HUD（10 颗红心 + 10 个红苹果饱食度）。
    /// </summary>
    internal sealed class GameRenderer
    {
        private readonly Typeface _uiTypeface = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private readonly Typeface _boldTypeface = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        private readonly SolidColorBrush _dirtBase;
        private readonly SolidColorBrush _dirtDark;
        private readonly SolidColorBrush _dirtLight;

        private readonly SolidColorBrush _grassTop;
        private readonly SolidColorBrush _grassHighlight;
        private readonly SolidColorBrush _grassDark;

        private readonly SolidColorBrush _snowTop;
        private readonly SolidColorBrush _snowShade;

        private readonly SolidColorBrush _sandBase;
        private readonly SolidColorBrush _sandDark;
        private readonly SolidColorBrush _sandLight;

        private readonly SolidColorBrush _sandstoneBase;
        private readonly SolidColorBrush _sandstoneDark;
        private readonly SolidColorBrush _sandstoneLight;

        private readonly SolidColorBrush _stoneBase;
        private readonly SolidColorBrush _stoneDark;
        private readonly SolidColorBrush _stoneLight;

        private readonly SolidColorBrush _cobbleBase;
        private readonly SolidColorBrush _cobbleDark;
        private readonly SolidColorBrush _cobbleLight;

        private readonly SolidColorBrush _woodBase;
        private readonly SolidColorBrush _woodDark;
        private readonly SolidColorBrush _woodLight;

        private readonly SolidColorBrush _planksBase;
        private readonly SolidColorBrush _planksDark;
        private readonly SolidColorBrush _planksLight;

        private readonly SolidColorBrush _leavesBase;
        private readonly SolidColorBrush _leavesDark;
        private readonly SolidColorBrush _leavesLight;

        private readonly SolidColorBrush _cactusBase;
        private readonly SolidColorBrush _cactusDark;
        private readonly SolidColorBrush _cactusLight;

        private readonly SolidColorBrush _bedrockBase;
        private readonly SolidColorBrush _bedrockDark;

        private readonly SolidColorBrush _coalBrush;
        private readonly SolidColorBrush _ironOreBrush;
        private readonly SolidColorBrush _goldOreBrush;
        private readonly SolidColorBrush _diamondOreBrush;
        private readonly SolidColorBrush _crystalOreBrush;
        private readonly SolidColorBrush _farmlandBase;
        private readonly SolidColorBrush _farmlandDark;
        private readonly SolidColorBrush _wheatGreenBrush;
        private readonly SolidColorBrush _wheatGoldBrush;
        private readonly SolidColorBrush _lampOffBrush;
        private readonly SolidColorBrush _lampOnBrush;
        private readonly SolidColorBrush _circuitOffBrush;
        private readonly SolidColorBrush _circuitOnBrush;

        private readonly SolidColorBrush _torchFlameOuter;
        private readonly SolidColorBrush _torchFlameInner;
        private readonly RadialGradientBrush _torchGlowBrush;

        private readonly SolidColorBrush _wallDirtBase;
        private readonly SolidColorBrush _wallDirtDark;
        private readonly SolidColorBrush _wallStoneBase;
        private readonly SolidColorBrush _wallStoneDark;
        private readonly SolidColorBrush _wallPlankBase;
        private readonly SolidColorBrush _wallPlankDark;
        private readonly SolidColorBrush _wallCobbleBase;
        private readonly SolidColorBrush _wallCobbleDark;
        private readonly SolidColorBrush _wallSandstoneBase;
        private readonly SolidColorBrush _wallSandstoneDark;
        private readonly SolidColorBrush _doorFrameBrush;
        private readonly SolidColorBrush _doorPanelBrush;
        private readonly SolidColorBrush _doorWindowBrush;
        private readonly SolidColorBrush _doorOpenGhostBrush;
        private readonly SolidColorBrush _bedBlanketBrush;
        private readonly SolidColorBrush _bedBlanketDarkBrush;
        private readonly SolidColorBrush _bedPillowBrush;
        private readonly SolidColorBrush _bgTreeTrunkBase;
        private readonly SolidColorBrush _bgTreeTrunkDark;
        private readonly SolidColorBrush _bgTreeLeavesBase;
        private readonly SolidColorBrush _bgTreeLeavesDark;
        private readonly SolidColorBrush _bgTreeLeavesLight;

        private readonly SolidColorBrush _undergroundShade;
        private readonly SolidColorBrush _hudPanelBg;
        private readonly SolidColorBrush _slotBg;
        private readonly SolidColorBrush _slotSelectedBg;
        private readonly SolidColorBrush _whiteBrush;
        private readonly SolidColorBrush _mutedTextBrush;
        private readonly SolidColorBrush _accentGoldBrush;
        private readonly SolidColorBrush _accentGreenBrush;

        private readonly SolidColorBrush _sunCoreBrush;
        private readonly SolidColorBrush _sunHaloBrush;
        private readonly SolidColorBrush _moonCoreBrush;
        private readonly SolidColorBrush _moonCraterBrush;

        private readonly SolidColorBrush _heartFullBrush;
        private readonly SolidColorBrush _heartEmptyBrush;
        private readonly SolidColorBrush _appleRedBrush;
        private readonly SolidColorBrush _appleHighlightBrush;
        private readonly SolidColorBrush _appleLeafBrush;
        private readonly SolidColorBrush _appleStemBrush;
        private readonly SolidColorBrush _appleEmptyBrush;
        private readonly SolidColorBrush _damageFlashBrush;

        private readonly SolidColorBrush _previewValidFillBrush;
        private readonly SolidColorBrush _previewInvalidFillBrush;

        private readonly SolidColorBrush _playerSkinBrush;
        private readonly SolidColorBrush _playerHairBrush;
        private readonly SolidColorBrush _playerShirtBrush;
        private readonly SolidColorBrush _playerPantsBrush;
        private readonly SolidColorBrush _playerShoeBrush;
        private readonly SolidColorBrush _playerEyeBrush;

        private readonly SolidColorBrush _sheepWoolBrush;
        private readonly SolidColorBrush _sheepFaceBrush;
        private readonly SolidColorBrush _pigPinkBrush;
        private readonly SolidColorBrush _pigSnoutBrush;
        private readonly SolidColorBrush _zombieSkinBrush;
        private readonly SolidColorBrush _zombieShirtBrush;
        private readonly SolidColorBrush _slimeOuterBrush;
        private readonly SolidColorBrush _slimeInnerBrush;
        private readonly SolidColorBrush _skeletonBoneBrush;
        private readonly SolidColorBrush _skeletonDarkBrush;

        private readonly Pen _tileBorderPen;
        private readonly Pen _hoverInRangePen;
        private readonly Pen _hoverInvalidPen;
        private readonly Pen _crackPen;
        private readonly Pen _slotBorderPen;
        private readonly Pen _slotSelectedPen;
        private readonly Pen _hudBorderPen;
        private readonly Pen _arrowPen;

        private readonly double[,] _starCoords;

        public GameRenderer()
        {
            _dirtBase = FreezeBrush(Color.FromRgb(134, 96, 67));
            _dirtDark = FreezeBrush(Color.FromRgb(104, 72, 48));
            _dirtLight = FreezeBrush(Color.FromRgb(158, 118, 86));

            _grassTop = FreezeBrush(Color.FromRgb(86, 168, 62));
            _grassHighlight = FreezeBrush(Color.FromRgb(124, 206, 90));
            _grassDark = FreezeBrush(Color.FromRgb(63, 128, 46));

            _snowTop = FreezeBrush(Color.FromRgb(236, 244, 252));
            _snowShade = FreezeBrush(Color.FromRgb(198, 218, 236));

            _sandBase = FreezeBrush(Color.FromRgb(224, 206, 148));
            _sandDark = FreezeBrush(Color.FromRgb(194, 174, 118));
            _sandLight = FreezeBrush(Color.FromRgb(244, 230, 180));

            _sandstoneBase = FreezeBrush(Color.FromRgb(210, 186, 132));
            _sandstoneDark = FreezeBrush(Color.FromRgb(172, 148, 98));
            _sandstoneLight = FreezeBrush(Color.FromRgb(232, 214, 164));

            _stoneBase = FreezeBrush(Color.FromRgb(128, 133, 140));
            _stoneDark = FreezeBrush(Color.FromRgb(94, 99, 107));
            _stoneLight = FreezeBrush(Color.FromRgb(158, 163, 170));

            _cobbleBase = FreezeBrush(Color.FromRgb(116, 120, 126));
            _cobbleDark = FreezeBrush(Color.FromRgb(74, 78, 84));
            _cobbleLight = FreezeBrush(Color.FromRgb(148, 152, 158));

            _woodBase = FreezeBrush(Color.FromRgb(124, 86, 51));
            _woodDark = FreezeBrush(Color.FromRgb(88, 58, 33));
            _woodLight = FreezeBrush(Color.FromRgb(156, 114, 74));

            _planksBase = FreezeBrush(Color.FromRgb(178, 136, 86));
            _planksDark = FreezeBrush(Color.FromRgb(132, 96, 54));
            _planksLight = FreezeBrush(Color.FromRgb(204, 164, 110));

            _leavesBase = FreezeBrush(Color.FromRgb(64, 144, 54));
            _leavesDark = FreezeBrush(Color.FromRgb(42, 104, 36));
            _leavesLight = FreezeBrush(Color.FromRgb(96, 182, 74));

            _cactusBase = FreezeBrush(Color.FromRgb(72, 146, 62));
            _cactusDark = FreezeBrush(Color.FromRgb(46, 102, 40));
            _cactusLight = FreezeBrush(Color.FromRgb(110, 182, 90));

            _bedrockBase = FreezeBrush(Color.FromRgb(48, 50, 56));
            _bedrockDark = FreezeBrush(Color.FromRgb(24, 26, 30));

            _coalBrush = FreezeBrush(Color.FromRgb(30, 32, 36));
            _ironOreBrush = FreezeBrush(Color.FromRgb(216, 174, 142));
            _goldOreBrush = FreezeBrush(Color.FromRgb(246, 206, 52));
            _diamondOreBrush = FreezeBrush(Color.FromRgb(68, 226, 238));
            _crystalOreBrush = FreezeBrush(Color.FromRgb(226, 36, 36));
            _farmlandBase = FreezeBrush(Color.FromRgb(88, 56, 34));
            _farmlandDark = FreezeBrush(Color.FromRgb(58, 34, 18));
            _wheatGreenBrush = FreezeBrush(Color.FromRgb(106, 188, 64));
            _wheatGoldBrush = FreezeBrush(Color.FromRgb(240, 200, 62));
            _lampOffBrush = FreezeBrush(Color.FromRgb(92, 60, 34));
            _lampOnBrush = FreezeBrush(Color.FromRgb(255, 234, 148));
            _circuitOffBrush = FreezeBrush(Color.FromRgb(106, 18, 18));
            _circuitOnBrush = FreezeBrush(Color.FromRgb(255, 42, 42));

            _torchFlameOuter = FreezeBrush(Color.FromRgb(255, 164, 36));
            _torchFlameInner = FreezeBrush(Color.FromRgb(255, 242, 146));

            RadialGradientBrush glow = new RadialGradientBrush(
                Color.FromArgb(110, 255, 198, 92),
                Color.FromArgb(0, 255, 168, 48));
            glow.Freeze();
            _torchGlowBrush = glow;

            _wallDirtBase = FreezeBrush(Color.FromRgb(78, 55, 38));
            _wallDirtDark = FreezeBrush(Color.FromRgb(60, 42, 28));
            _wallStoneBase = FreezeBrush(Color.FromRgb(68, 72, 78));
            _wallStoneDark = FreezeBrush(Color.FromRgb(50, 54, 60));
            _wallPlankBase = FreezeBrush(Color.FromRgb(116, 86, 54));
            _wallPlankDark = FreezeBrush(Color.FromRgb(84, 60, 36));
            _wallCobbleBase = FreezeBrush(Color.FromRgb(74, 78, 84));
            _wallCobbleDark = FreezeBrush(Color.FromRgb(52, 56, 62));
            _wallSandstoneBase = FreezeBrush(Color.FromRgb(132, 114, 78));
            _wallSandstoneDark = FreezeBrush(Color.FromRgb(102, 86, 56));
            _doorFrameBrush = FreezeBrush(Color.FromRgb(108, 70, 36));
            _doorPanelBrush = FreezeBrush(Color.FromRgb(168, 118, 68));
            _doorWindowBrush = FreezeBrush(Color.FromArgb(145, 206, 232, 248));
            _doorOpenGhostBrush = FreezeBrush(Color.FromArgb(110, 142, 98, 56));
            _bedBlanketBrush = FreezeBrush(Color.FromRgb(198, 46, 52));
            _bedBlanketDarkBrush = FreezeBrush(Color.FromRgb(150, 30, 36));
            _bedPillowBrush = FreezeBrush(Color.FromRgb(242, 244, 248));
            _bgTreeTrunkBase = FreezeBrush(Color.FromRgb(108, 74, 44));
            _bgTreeTrunkDark = FreezeBrush(Color.FromRgb(76, 50, 28));
            _bgTreeLeavesBase = FreezeBrush(Color.FromRgb(56, 128, 48));
            _bgTreeLeavesDark = FreezeBrush(Color.FromRgb(38, 92, 34));
            _bgTreeLeavesLight = FreezeBrush(Color.FromRgb(82, 162, 66));

            _undergroundShade = FreezeBrush(Color.FromArgb(56, 10, 14, 24));
            _hudPanelBg = FreezeBrush(Color.FromArgb(182, 16, 20, 28));
            _slotBg = FreezeBrush(Color.FromArgb(190, 24, 29, 40));
            _slotSelectedBg = FreezeBrush(Color.FromArgb(228, 50, 62, 82));
            _whiteBrush = FreezeBrush(Colors.White);
            _mutedTextBrush = FreezeBrush(Color.FromRgb(205, 214, 228));
            _accentGoldBrush = FreezeBrush(Color.FromRgb(255, 214, 86));
            _accentGreenBrush = FreezeBrush(Color.FromRgb(102, 220, 128));

            _sunCoreBrush = FreezeBrush(Color.FromRgb(255, 238, 132));
            _sunHaloBrush = FreezeBrush(Color.FromArgb(72, 255, 220, 96));
            _moonCoreBrush = FreezeBrush(Color.FromRgb(228, 236, 252));
            _moonCraterBrush = FreezeBrush(Color.FromRgb(186, 198, 222));

            _heartFullBrush = FreezeBrush(Color.FromRgb(226, 52, 62));
            _heartEmptyBrush = FreezeBrush(Color.FromRgb(58, 44, 48));
            _appleRedBrush = FreezeBrush(Color.FromRgb(228, 48, 54));
            _appleHighlightBrush = FreezeBrush(Color.FromRgb(255, 138, 138));
            _appleLeafBrush = FreezeBrush(Color.FromRgb(92, 204, 72));
            _appleStemBrush = FreezeBrush(Color.FromRgb(126, 82, 42));
            _appleEmptyBrush = FreezeBrush(Color.FromRgb(64, 46, 48));
            _damageFlashBrush = FreezeBrush(Color.FromArgb(135, 255, 42, 42));

            _previewValidFillBrush = FreezeBrush(Color.FromArgb(46, 255, 255, 255));
            _previewInvalidFillBrush = FreezeBrush(Color.FromArgb(64, 238, 62, 62));

            _playerSkinBrush = FreezeBrush(Color.FromRgb(236, 194, 158));
            _playerHairBrush = FreezeBrush(Color.FromRgb(64, 44, 28));
            _playerShirtBrush = FreezeBrush(Color.FromRgb(52, 146, 186));
            _playerPantsBrush = FreezeBrush(Color.FromRgb(56, 72, 128));
            _playerShoeBrush = FreezeBrush(Color.FromRgb(44, 44, 52));
            _playerEyeBrush = FreezeBrush(Color.FromRgb(26, 28, 36));

            _sheepWoolBrush = FreezeBrush(Color.FromRgb(242, 240, 234));
            _sheepFaceBrush = FreezeBrush(Color.FromRgb(74, 68, 66));
            _pigPinkBrush = FreezeBrush(Color.FromRgb(242, 162, 174));
            _pigSnoutBrush = FreezeBrush(Color.FromRgb(218, 122, 138));
            _zombieSkinBrush = FreezeBrush(Color.FromRgb(94, 148, 76));
            _zombieShirtBrush = FreezeBrush(Color.FromRgb(56, 128, 138));
            _slimeOuterBrush = FreezeBrush(Color.FromArgb(205, 86, 206, 86));
            _slimeInnerBrush = FreezeBrush(Color.FromRgb(54, 152, 54));
            _skeletonBoneBrush = FreezeBrush(Color.FromRgb(228, 228, 224));
            _skeletonDarkBrush = FreezeBrush(Color.FromRgb(44, 44, 50));

            _tileBorderPen = FreezePen(Color.FromArgb(30, 0, 0, 0), 1.0);
            _hoverInRangePen = FreezePen(Color.FromArgb(235, 255, 255, 255), 2.0);
            _hoverInvalidPen = FreezePen(Color.FromArgb(215, 245, 72, 72), 2.0);
            _crackPen = FreezePen(Color.FromArgb(215, 22, 22, 26), 2.0);
            _slotBorderPen = FreezePen(Color.FromArgb(150, 120, 136, 160), 1.5);
            _slotSelectedPen = FreezePen(Color.FromRgb(255, 214, 86), 2.5);
            _hudBorderPen = FreezePen(Color.FromArgb(110, 255, 255, 255), 1.0);
            _arrowPen = FreezePen(Color.FromRgb(226, 210, 174), 2.0);

            _starCoords = GenerateStarCoords(56);
        }

        public void Render(DrawingContext dc, SandboxGameEngine engine, double width, double height, double pixelsPerDip)
        {
            if (engine == null || engine.Map == null || width <= 1.0 || height <= 1.0)
            {
                return;
            }

            double safeDpi = pixelsPerDip > 0.25 ? pixelsPerDip : 1.0;

            DrawSkyAndCelestials(dc, engine.DayNight, width, height);
            DrawDistantHills(dc, engine.DayNight, engine.Camera, width, height);
            DrawClouds(dc, engine.DayNight, width, height);

            List<Point> lightSources = new List<Point>();
            DrawWorldTiles(dc, engine.Map, engine.Camera, lightSources, safeDpi);
            DrawAmbientNightOverlay(dc, engine.DayNight, width, height);
            DrawTorchLightGlows(dc, lightSources, engine.Camera.TileSize);

            DrawMobsAndProjectiles(dc, engine.Mobs, engine.Camera);
            DrawTargetHighlightAndCracks(dc, engine, safeDpi);
            DrawPlayer(dc, engine.Player, engine.Inventory, engine.Camera);
            DrawParticles(dc, engine.Particles, engine.Camera);

            DrawHud(dc, engine, width, height, safeDpi);
        }

        private static double SnapToDevicePixel(double value, double pixelsPerDip)
        {
            return Math.Round(value * pixelsPerDip) / pixelsPerDip;
        }

        public static Rect GetHotbarSlotRect(int slotIndex, int slotCount, double viewportWidth, double viewportHeight)
        {
            const double slotSize = 48.0;
            const double spacing = 5.0;
            double totalWidth = slotCount * slotSize + (slotCount - 1) * spacing;
            double startX = (viewportWidth - totalWidth) * 0.5;
            double startY = viewportHeight - slotSize - 28.0;
            return new Rect(startX + slotIndex * (slotSize + spacing), startY, slotSize, slotSize);
        }

        private void DrawSkyAndCelestials(DrawingContext dc, DayNightCycle dayNight, double width, double height)
        {
            Color topColor;
            Color bottomColor;
            dayNight.GetSkyGradientColors(out topColor, out bottomColor);

            LinearGradientBrush skyBrush = new LinearGradientBrush(topColor, bottomColor, 90.0);
            dc.DrawRectangle(skyBrush, null, new Rect(0.0, 0.0, width, height));

            double starOpacity = dayNight.GetStarOpacity();
            if (starOpacity > 0.02)
            {
                int starCount = _starCoords.GetLength(0);
                for (int i = 0; i < starCount; i++)
                {
                    double sx = _starCoords[i, 0] * width;
                    double sy = _starCoords[i, 1] * height * 0.62;
                    double twinkle = 0.6 + 0.4 * Math.Sin(dayNight.ElapsedVisualTime * 2.4 + _starCoords[i, 2]);
                    byte alpha = (byte)Math.Max(0, Math.Min(255, (int)(starOpacity * twinkle * 230)));
                    SolidColorBrush starBrush = new SolidColorBrush(Color.FromArgb(alpha, 245, 248, 255));
                    double size = (i % 4 == 0) ? 3.0 : 2.0;
                    dc.DrawRectangle(starBrush, null, new Rect(sx, sy, size, size));
                }
            }

            double orbitAngle = (dayNight.TimeOfDay - 0.25) * Math.PI * 2.0;
            double centerX = width * 0.5;
            double horizonY = height * 0.72;
            double radiusX = width * 0.44;
            double radiusY = height * 0.58;

            double sunX = centerX - Math.Cos(orbitAngle) * radiusX;
            double sunY = horizonY - Math.Sin(orbitAngle) * radiusY;

            if (sunY < height * 0.88)
            {
                dc.DrawRectangle(_sunHaloBrush, null, new Rect(sunX - 24.0, sunY - 24.0, 48.0, 48.0));
                dc.DrawRectangle(_sunCoreBrush, null, new Rect(sunX - 15.0, sunY - 15.0, 30.0, 30.0));
            }

            double moonX = centerX + Math.Cos(orbitAngle) * radiusX;
            double moonY = horizonY + Math.Sin(orbitAngle) * radiusY;

            if (moonY < height * 0.88)
            {
                dc.DrawRectangle(_moonCoreBrush, null, new Rect(moonX - 13.0, moonY - 13.0, 26.0, 26.0));
                dc.DrawRectangle(_moonCraterBrush, null, new Rect(moonX - 7.0, moonY - 6.0, 5.0, 5.0));
                dc.DrawRectangle(_moonCraterBrush, null, new Rect(moonX + 2.0, moonY + 1.0, 6.0, 5.0));
                dc.DrawRectangle(_moonCraterBrush, null, new Rect(moonX - 4.0, moonY + 4.0, 4.0, 4.0));
            }
        }

        private void DrawDistantHills(DrawingContext dc, DayNightCycle dayNight, Camera2D camera, double width, double height)
        {
            double daylight = dayNight.GetDaylightFactor();
            byte r = (byte)(24 + daylight * 58);
            byte g = (byte)(34 + daylight * 74);
            byte b = (byte)(56 + daylight * 82);
            SolidColorBrush hillBrush = new SolidColorBrush(Color.FromArgb(130, r, g, b));

            double parallaxOffset = camera.X * 0.14;
            double baseY = height * 0.72;
            double step = 36.0;

            for (double sx = -step; sx < width + step; sx += step)
            {
                double worldSample = (sx + parallaxOffset) * 0.008;
                double hillHeight = 32.0 + Math.Sin(worldSample) * 26.0 + Math.Cos(worldSample * 2.1) * 14.0;
                double topY = baseY - hillHeight;
                dc.DrawRectangle(hillBrush, null, new Rect(sx, topY, step + 1.0, height - topY));
            }
        }

        private void DrawClouds(DrawingContext dc, DayNightCycle dayNight, double width, double height)
        {
            double daylight = dayNight.GetDaylightFactor();
            byte shade = (byte)(125 + daylight * 125);
            byte alpha = (byte)(110 + daylight * 95);
            SolidColorBrush cloudMain = new SolidColorBrush(Color.FromArgb(alpha, shade, shade, (byte)Math.Min(255, shade + 8)));
            SolidColorBrush cloudTop = new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.9), 255, 255, 255));

            DayNightCycle.CloudState[] clouds = dayNight.Clouds;
            for (int i = 0; i < clouds.Length; i++)
            {
                DayNightCycle.CloudState c = clouds[i];
                double cx = c.NormalizedX * width;
                double cy = c.NormalizedY * height;

                dc.DrawRectangle(cloudMain, null, new Rect(cx, cy, c.Width, c.Height));
                dc.DrawRectangle(cloudTop, null, new Rect(cx + c.Width * 0.16, cy - c.Height * 0.42, c.Width * 0.58, c.Height * 0.52));
            }
        }

        private void DrawWorldTiles(DrawingContext dc, WorldMap map, Camera2D camera, List<Point> lightSources, double pixelsPerDip)
        {
            int minX;
            int maxX;
            int minY;
            int maxY;
            camera.GetVisibleTileBounds(map, out minX, out maxX, out minY, out maxY);

            double tileSize = camera.TileSize;

            for (int x = minX; x <= maxX; x++)
            {
                int groundY = map.GetGroundSurfaceY(x);
                double screenX = SnapToDevicePixel(camera.WorldToScreenX(x), pixelsPerDip);

                for (int y = minY; y <= maxY; y++)
                {
                    BlockType type = map.GetBlock(x, y);
                    WallType wall = map.GetWall(x, y);
                    bool drawWall = (wall != WallType.None) && BlockRegistry.Get(type).IsTransparentForeground;

                    if (type == BlockType.Air && !drawWall)
                    {
                        continue;
                    }

                    double screenY = SnapToDevicePixel(camera.WorldToScreenY(y), pixelsPerDip);

                    if (drawWall)
                    {
                        DrawProceduralWall(dc, wall, screenX, screenY, tileSize, x, y);
                    }

                    if (type == BlockType.Air)
                    {
                        continue;
                    }

                    DrawProceduralBlock(dc, type, screenX, screenY, tileSize, x, y, map);

                    bool emitsLight = BlockRegistry.Get(type).EmitsLight
                        || (type == BlockType.Furnace && map.IsFurnaceBurning(x, y))
                        || (type == BlockType.RedstoneLamp && map.GetPower(x, y) > 0);
                    if (emitsLight)
                    {
                        lightSources.Add(new Point(screenX + tileSize * 0.5, screenY + tileSize * 0.4));
                    }

                    if (y > groundY + 3 && type != BlockType.Torch && type != BlockType.Furnace && type != BlockType.RedstoneLamp && !BlockRegistry.IsDoor(type))
                    {
                        dc.DrawRectangle(_undergroundShade, null, new Rect(screenX, screenY, tileSize, tileSize));
                    }
                }
            }
        }

        private void DrawTorchLightGlows(DrawingContext dc, List<Point> lightSources, double tileSize)
        {
            double radius = tileSize * 3.8;
            for (int i = 0; i < lightSources.Count; i++)
            {
                Point p = lightSources[i];
                dc.DrawEllipse(_torchGlowBrush, null, p, radius, radius);
            }
        }

        private void DrawProceduralBlock(DrawingContext dc, BlockType type, double x, double y, double size, int tileX, int tileY, WorldMap map = null)
        {
            Rect rect = new Rect(x, y, size, size);
            int hash = ComputeTileHash(tileX, tileY);
            double u = size / 8.0;

            switch (type)
            {
                case BlockType.Dirt:
                    dc.DrawRectangle(_dirtBase, _tileBorderPen, rect);
                    DrawDirtSpeckles(dc, x, y, u, hash);
                    break;

                case BlockType.Grass:
                    dc.DrawRectangle(_dirtBase, _tileBorderPen, rect);
                    DrawDirtSpeckles(dc, x, y, u, hash);
                    dc.DrawRectangle(_grassTop, null, new Rect(x, y, size, u * 2.4));
                    dc.DrawRectangle(_grassHighlight, null, new Rect(x, y, size, u * 0.9));
                    dc.DrawRectangle(_grassDark, null, new Rect(x + u * 1.0, y + u * 2.2, u * 1.5, u * 1.1));
                    dc.DrawRectangle(_grassTop, null, new Rect(x + u * 3.5, y + u * 2.2, u * 1.8, u * 1.3));
                    dc.DrawRectangle(_grassDark, null, new Rect(x + u * 6.0, y + u * 2.2, u * 1.2, u * 0.9));
                    break;

                case BlockType.SnowGrass:
                    dc.DrawRectangle(_dirtBase, _tileBorderPen, rect);
                    DrawDirtSpeckles(dc, x, y, u, hash);
                    dc.DrawRectangle(_snowTop, null, new Rect(x, y, size, u * 2.5));
                    dc.DrawRectangle(_snowShade, null, new Rect(x + u * 1.2, y + u * 2.3, u * 1.8, u * 1.0));
                    dc.DrawRectangle(_snowTop, null, new Rect(x + u * 4.2, y + u * 2.3, u * 2.1, u * 1.1));
                    break;

                case BlockType.Sand:
                    dc.DrawRectangle(_sandBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_sandLight, null, new Rect(x + u * ((hash & 3) + 0.6), y + u * 1.2, u * 2.0, u * 1.0));
                    dc.DrawRectangle(_sandDark, null, new Rect(x + u * (((hash >> 2) & 3) + 1.0), y + u * 4.5, u * 2.2, u * 1.0));
                    break;

                case BlockType.Sandstone:
                    dc.DrawRectangle(_sandstoneBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_sandstoneLight, null, new Rect(x, y, size, u * 2.0));
                    dc.DrawRectangle(_sandstoneDark, null, new Rect(x, y + u * 2.0, size, u * 0.6));
                    dc.DrawRectangle(_sandstoneDark, null, new Rect(x + u * 1.0, y + u * 5.2, u * 6.0, u * 0.7));
                    break;

                case BlockType.Stone:
                    dc.DrawRectangle(_stoneBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_stoneLight, null, new Rect(x + u * ((hash & 3) + 0.5), y + u * 0.8, u * 2.6, u * 1.4));
                    dc.DrawRectangle(_stoneDark, null, new Rect(x + u * (((hash >> 2) & 3) + 1.2), y + u * 4.2, u * 2.8, u * 1.6));
                    break;

                case BlockType.Cobblestone:
                    dc.DrawRectangle(_cobbleDark, _tileBorderPen, rect);
                    dc.DrawRectangle(_cobbleBase, null, new Rect(x + u * 0.5, y + u * 0.5, u * 3.2, u * 3.0));
                    dc.DrawRectangle(_cobbleLight, null, new Rect(x + u * 4.2, y + u * 0.5, u * 3.3, u * 3.0));
                    dc.DrawRectangle(_cobbleLight, null, new Rect(x + u * 0.5, y + u * 4.2, u * 2.5, u * 3.3));
                    dc.DrawRectangle(_cobbleBase, null, new Rect(x + u * 3.5, y + u * 4.2, u * 4.0, u * 3.3));
                    break;

                case BlockType.Wood:
                    dc.DrawRectangle(_woodBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_woodDark, null, new Rect(x + u * 1.0, y, u * 1.1, size));
                    dc.DrawRectangle(_woodLight, null, new Rect(x + u * 3.2, y, u * 1.0, size));
                    dc.DrawRectangle(_woodDark, null, new Rect(x + u * 5.6, y, u * 1.2, size));
                    break;

                case BlockType.Planks:
                    dc.DrawRectangle(_planksBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_planksDark, null, new Rect(x, y + u * 2.0, size, u * 0.5));
                    dc.DrawRectangle(_planksDark, null, new Rect(x, y + u * 4.5, size, u * 0.5));
                    dc.DrawRectangle(_planksDark, null, new Rect(x, y + u * 6.8, size, u * 0.5));
                    dc.DrawRectangle(_planksLight, null, new Rect(x + u * 0.6, y + u * 0.6, u * 3.5, u * 0.7));
                    dc.DrawRectangle(_planksLight, null, new Rect(x + u * 3.4, y + u * 3.0, u * 3.5, u * 0.7));
                    break;

                case BlockType.Leaves:
                    dc.DrawRectangle(_leavesBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_leavesDark, null, new Rect(x + u * 0.8, y + u * 1.0, u * 2.2, u * 2.0));
                    dc.DrawRectangle(_leavesLight, null, new Rect(x + u * 3.8, y + u * 0.7, u * 2.4, u * 2.0));
                    dc.DrawRectangle(_leavesLight, null, new Rect(x + u * 1.2, y + u * 4.6, u * 2.4, u * 2.2));
                    dc.DrawRectangle(_leavesDark, null, new Rect(x + u * 4.6, y + u * 4.4, u * 2.4, u * 2.4));
                    break;

                case BlockType.CoalOre:
                    DrawOreBlock(dc, rect, x, y, u, hash, _coalBrush);
                    break;

                case BlockType.IronOre:
                    DrawOreBlock(dc, rect, x, y, u, hash, _ironOreBrush);
                    break;

                case BlockType.GoldOre:
                    DrawOreBlock(dc, rect, x, y, u, hash, _goldOreBrush);
                    break;

                case BlockType.DiamondOre:
                    DrawOreBlock(dc, rect, x, y, u, hash, _diamondOreBrush);
                    break;

                case BlockType.CraftingTable:
                    dc.DrawRectangle(_woodDark, _tileBorderPen, new Rect(x + u * 0.4, y + u * 1.0, u * 7.2, u * 7.0));
                    dc.DrawRectangle(_planksBase, null, new Rect(x + u * 0.8, y + u * 2.4, u * 6.4, u * 5.6));
                    dc.DrawRectangle(_planksLight, null, new Rect(x + u * 1.0, y + u * 1.3, u * 1.6, u * 1.0));
                    dc.DrawRectangle(_planksLight, null, new Rect(x + u * 3.2, y + u * 1.3, u * 1.6, u * 1.0));
                    dc.DrawRectangle(_planksLight, null, new Rect(x + u * 5.4, y + u * 1.3, u * 1.6, u * 1.0));
                    dc.DrawRectangle(_woodDark, null, new Rect(x + u * 1.5, y + u * 3.4, u * 1.1, u * 3.4));
                    dc.DrawRectangle(_stoneLight, null, new Rect(x + u * 4.4, y + u * 3.6, u * 2.0, u * 1.1));
                    dc.DrawRectangle(_woodDark, null, new Rect(x + u * 5.0, y + u * 4.7, u * 0.9, u * 2.1));
                    break;

                case BlockType.Furnace:
                    bool burning = (map != null && map.IsFurnaceBurning(tileX, tileY));
                    dc.DrawRectangle(_cobbleBase, _tileBorderPen, new Rect(x + u * 0.5, y + u * 0.8, u * 7.0, u * 7.2));
                    dc.DrawRectangle(_cobbleDark, null, new Rect(x + u * 1.3, y + u * 1.6, u * 5.4, u * 1.8));
                    dc.DrawRectangle(_bedrockDark, null, new Rect(x + u * 1.7, y + u * 4.4, u * 4.6, u * 2.6));
                    if (burning)
                    {
                        dc.DrawRectangle(_torchFlameOuter, null, new Rect(x + u * 2.2, y + u * 4.9, u * 3.6, u * 1.8));
                        dc.DrawRectangle(_torchFlameInner, null, new Rect(x + u * 2.9, y + u * 5.3, u * 2.2, u * 1.1));
                    }
                    break;

                case BlockType.Torch:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.3, y + u * 2.6, u * 1.4, u * 5.4));
                    dc.DrawRectangle(_torchFlameOuter, null, new Rect(x + u * 2.6, y + u * 0.8, u * 2.8, u * 2.4));
                    dc.DrawRectangle(_torchFlameInner, null, new Rect(x + u * 3.2, y + u * 1.3, u * 1.6, u * 1.4));
                    break;

                case BlockType.Ladder:
                    // Left & right vertical wooden rails
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 1.3, y, u * 1.1, size));
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 5.6, y, u * 1.1, size));
                    // Three horizontal rungs with subtle top highlight
                    dc.DrawRectangle(_doorPanelBrush, null, new Rect(x + u * 1.0, y + u * 1.3, u * 6.0, u * 1.0));
                    dc.DrawRectangle(_doorPanelBrush, null, new Rect(x + u * 1.0, y + u * 3.6, u * 6.0, u * 1.0));
                    dc.DrawRectangle(_doorPanelBrush, null, new Rect(x + u * 1.0, y + u * 5.9, u * 6.0, u * 1.0));
                    break;

                case BlockType.Cactus:
                    dc.DrawRectangle(_cactusBase, _tileBorderPen, new Rect(x + u * 0.8, y, size - u * 1.6, size));
                    dc.DrawRectangle(_cactusDark, null, new Rect(x + u * 2.2, y, u * 0.9, size));
                    dc.DrawRectangle(_cactusLight, null, new Rect(x + u * 4.8, y, u * 0.9, size));
                    dc.DrawRectangle(_cactusDark, null, new Rect(x + u * 0.3, y + u * 2.0, u * 0.6, u * 0.6));
                    dc.DrawRectangle(_cactusDark, null, new Rect(x + u * 7.1, y + u * 5.0, u * 0.6, u * 0.6));
                    break;

                case BlockType.Bedrock:
                    dc.DrawRectangle(_bedrockBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_bedrockDark, null, new Rect(x + u * 0.8, y + u * 1.0, u * 2.4, u * 2.2));
                    dc.DrawRectangle(_bedrockDark, null, new Rect(x + u * 4.2, y + u * 4.0, u * 2.8, u * 2.4));
                    break;

                case BlockType.DoorClosedTop:
                    dc.DrawRectangle(_doorFrameBrush, _tileBorderPen, new Rect(x + u * 2.1, y, u * 3.8, size));
                    dc.DrawRectangle(_doorPanelBrush, null, new Rect(x + u * 2.6, y + u * 0.6, u * 2.8, size - u * 1.0));
                    dc.DrawRectangle(_doorWindowBrush, null, new Rect(x + u * 3.1, y + u * 1.6, u * 1.8, u * 3.4));
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 3.1, y + u * 3.1, u * 1.8, u * 0.45));
                    break;

                case BlockType.DoorClosedBottom:
                    dc.DrawRectangle(_doorFrameBrush, _tileBorderPen, new Rect(x + u * 2.1, y, u * 3.8, size));
                    dc.DrawRectangle(_doorPanelBrush, null, new Rect(x + u * 2.6, y + u * 0.4, u * 2.8, size - u * 0.8));
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 3.1, y + u * 2.2, u * 1.8, u * 4.2));
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(x + u * 4.7, y + u * 0.8, u * 0.9, u * 0.9));
                    break;

                case BlockType.DoorOpenTop:
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 0.4, y, u * 1.4, size));
                    dc.DrawRectangle(_doorOpenGhostBrush, null, new Rect(x + u * 1.8, y + u * 0.4, u * 1.1, size - u * 0.4));
                    break;

                case BlockType.DoorOpenBottom:
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 0.4, y, u * 1.4, size));
                    dc.DrawRectangle(_doorOpenGhostBrush, null, new Rect(x + u * 1.8, y, u * 1.1, size - u * 0.4));
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(x + u * 1.9, y + u * 0.8, u * 0.7, u * 0.7));
                    break;

                case BlockType.BedLeft:
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 0.4, y + u * 2.2, u * 1.2, u * 5.8));
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 0.4, y + u * 5.8, size - u * 0.4, u * 1.3));
                    dc.DrawRectangle(_bedPillowBrush, _tileBorderPen, new Rect(x + u * 1.5, y + u * 3.4, u * 3.4, u * 2.4));
                    dc.DrawRectangle(_bedBlanketBrush, null, new Rect(x + u * 4.8, y + u * 3.8, u * 3.2, u * 2.1));
                    dc.DrawRectangle(_bedBlanketDarkBrush, null, new Rect(x + u * 4.8, y + u * 5.3, u * 3.2, u * 0.6));
                    break;

                case BlockType.BedRight:
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x, y + u * 5.8, size - u * 0.4, u * 1.3));
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 6.4, y + u * 3.4, u * 1.2, u * 4.6));
                    dc.DrawRectangle(_bedBlanketBrush, null, new Rect(x, y + u * 3.8, u * 6.5, u * 2.1));
                    dc.DrawRectangle(_bedBlanketDarkBrush, null, new Rect(x, y + u * 5.3, u * 6.5, u * 0.6));
                    break;

                case BlockType.Chest:
                    dc.DrawRectangle(_doorFrameBrush, _tileBorderPen, new Rect(x + u * 0.6, y + u * 1.8, u * 6.8, u * 6.2));
                    dc.DrawRectangle(_doorPanelBrush, null, new Rect(x + u * 1.1, y + u * 2.3, u * 5.8, u * 5.2));
                    dc.DrawRectangle(_bedrockDark, null, new Rect(x + u * 0.6, y + u * 3.9, u * 6.8, u * 0.6));
                    dc.DrawRectangle(_stoneDark, null, new Rect(x + u * 1.5, y + u * 1.8, u * 0.8, u * 6.2));
                    dc.DrawRectangle(_stoneDark, null, new Rect(x + u * 5.7, y + u * 1.8, u * 0.8, u * 6.2));
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(x + u * 3.4, y + u * 3.4, u * 1.2, u * 1.6));
                    break;

                case BlockType.Farmland:
                    dc.DrawRectangle(_farmlandBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_farmlandDark, null, new Rect(x, y, size, u * 1.6));
                    dc.DrawRectangle(_farmlandBase, null, new Rect(x + u * 1.0, y + u * 0.3, u * 1.6, u * 0.8));
                    dc.DrawRectangle(_farmlandBase, null, new Rect(x + u * 4.4, y + u * 0.3, u * 2.0, u * 0.8));
                    dc.DrawRectangle(_farmlandDark, null, new Rect(x + u * 1.4, y + u * 4.0, u * 2.0, u * 1.0));
                    break;

                case BlockType.Wheat0:
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 1.6, y + u * 6.0, u * 0.9, u * 2.0));
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 4.2, y + u * 5.6, u * 0.9, u * 2.4));
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 6.2, y + u * 6.2, u * 0.8, u * 1.8));
                    break;

                case BlockType.Wheat1:
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 1.2, y + u * 4.2, u * 1.0, u * 3.8));
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 3.6, y + u * 3.8, u * 1.1, u * 4.2));
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 5.8, y + u * 4.4, u * 1.0, u * 3.6));
                    break;

                case BlockType.Wheat2:
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 1.0, y + u * 2.4, u * 1.1, u * 5.6));
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 3.4, y + u * 1.8, u * 1.2, u * 6.2));
                    dc.DrawRectangle(_wheatGreenBrush, null, new Rect(x + u * 5.8, y + u * 2.6, u * 1.1, u * 5.4));
                    dc.DrawRectangle(_wheatGoldBrush, null, new Rect(x + u * 3.2, y + u * 1.6, u * 1.6, u * 1.4));
                    break;

                case BlockType.Wheat3:
                    dc.DrawRectangle(_wheatGoldBrush, null, new Rect(x + u * 0.8, y + u * 1.4, u * 1.3, u * 6.6));
                    dc.DrawRectangle(_wheatGoldBrush, null, new Rect(x + u * 3.2, y + u * 0.8, u * 1.5, u * 7.2));
                    dc.DrawRectangle(_wheatGoldBrush, null, new Rect(x + u * 5.6, y + u * 1.6, u * 1.3, u * 6.4));
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(x + u * 0.6, y + u * 1.2, u * 1.8, u * 2.0));
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(x + u * 3.0, y + u * 0.6, u * 2.0, u * 2.2));
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(x + u * 5.4, y + u * 1.4, u * 1.8, u * 2.0));
                    break;

                case BlockType.RedstoneOre:
                    DrawOreBlock(dc, rect, x, y, u, hash, _crystalOreBrush);
                    break;

                case BlockType.RedstoneWire:
                    DrawCircuitWire(dc, x, y, u, tileX, tileY, map);
                    break;

                case BlockType.RedstoneTorch:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.3, y + u * 2.8, u * 1.4, u * 5.2));
                    dc.DrawRectangle(_circuitOnBrush, null, new Rect(x + u * 2.5, y + u * 1.0, u * 3.0, u * 2.4));
                    dc.DrawRectangle(_whiteBrush, null, new Rect(x + u * 3.4, y + u * 1.6, u * 1.2, u * 1.0));
                    break;

                case BlockType.RedstoneTorchOff:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.3, y + u * 2.8, u * 1.4, u * 5.2));
                    dc.DrawRectangle(_circuitOffBrush, null, new Rect(x + u * 2.7, y + u * 1.3, u * 2.6, u * 2.0));
                    break;

                case BlockType.LeverOff:
                    dc.DrawRectangle(_cobbleBase, _tileBorderPen, new Rect(x + u * 1.8, y + u * 6.0, u * 4.4, u * 2.0));
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 2.0, y + u * 3.0, u * 1.4, u * 3.4));
                    dc.DrawRectangle(_stoneLight, null, new Rect(x + u * 1.8, y + u * 2.4, u * 1.8, u * 1.0));
                    break;

                case BlockType.LeverOn:
                    dc.DrawRectangle(_cobbleBase, _tileBorderPen, new Rect(x + u * 1.8, y + u * 6.0, u * 4.4, u * 2.0));
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 4.6, y + u * 3.0, u * 1.4, u * 3.4));
                    dc.DrawRectangle(_circuitOnBrush, null, new Rect(x + u * 4.4, y + u * 2.2, u * 1.8, u * 1.2));
                    break;

                case BlockType.PressurePlate:
                    bool plateActive = (map != null && map.GetPower(tileX, tileY) > 0);
                    double plateH = plateActive ? u * 0.7 : u * 1.4;
                    dc.DrawRectangle(plateActive ? _accentGoldBrush : _planksBase, _tileBorderPen, new Rect(x + u * 0.8, y + size - plateH, u * 6.4, plateH));
                    break;

                case BlockType.RedstoneLamp:
                    bool lampOn = (map != null && map.GetPower(tileX, tileY) > 0);
                    dc.DrawRectangle(lampOn ? _lampOnBrush : _lampOffBrush, _tileBorderPen, rect);
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x, y + u * 3.6, size, u * 0.7));
                    dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + u * 3.6, y, u * 0.7, size));
                    break;

                case BlockType.RepeaterRight:
                case BlockType.RepeaterLeft:
                    bool repRight = (type == BlockType.RepeaterRight);
                    bool repOn = (map != null && map.GetPower(tileX, tileY) > 0);
                    int delay = (map != null) ? map.GetOrCreateRepeater(tileX, tileY).DelayTicks : 1;
                    dc.DrawRectangle(_stoneBase, _tileBorderPen, new Rect(x + u * 0.4, y + u * 5.6, u * 7.2, u * 2.4));
                    Brush pinBrush = repOn ? _circuitOnBrush : _circuitOffBrush;
                    double outPinX = repRight ? (x + u * 5.8) : (x + u * 1.2);
                    double delayOffset = (delay - 1) * 0.9;
                    double inPinX = repRight ? (x + u * (4.2 - delayOffset)) : (x + u * (2.8 + delayOffset));
                    dc.DrawRectangle(pinBrush, null, new Rect(outPinX, y + u * 3.4, u * 1.0, u * 2.4));
                    dc.DrawRectangle(pinBrush, null, new Rect(inPinX, y + u * 3.8, u * 1.0, u * 2.0));
                    dc.DrawRectangle(_whiteBrush, null, new Rect(repRight ? x + u * 6.2 : x + u * 0.8, y + u * 6.3, u * 1.0, u * 0.9));
                    break;

                case BlockType.PistonRight:
                    dc.DrawRectangle(_cobbleBase, _tileBorderPen, new Rect(x, y, u * 5.8, size));
                    dc.DrawRectangle(_planksBase, _tileBorderPen, new Rect(x + u * 5.8, y, u * 2.2, size));
                    dc.DrawRectangle(_stoneDark, null, new Rect(x + u * 1.2, y + u * 3.0, u * 3.4, u * 2.0));
                    break;

                case BlockType.PistonLeft:
                    dc.DrawRectangle(_planksBase, _tileBorderPen, new Rect(x, y, u * 2.2, size));
                    dc.DrawRectangle(_cobbleBase, _tileBorderPen, new Rect(x + u * 2.2, y, u * 5.8, size));
                    dc.DrawRectangle(_stoneDark, null, new Rect(x + u * 3.4, y + u * 3.0, u * 3.4, u * 2.0));
                    break;

                case BlockType.PistonHead:
                    dc.DrawRectangle(_planksDark, null, new Rect(x, y + u * 3.0, size, u * 2.0));
                    dc.DrawRectangle(_planksBase, _tileBorderPen, new Rect(x + u * 2.4, y, u * 3.2, size));
                    break;

                case BlockType.StickyPistonRight:
                    dc.DrawRectangle(_cobbleBase, _tileBorderPen, new Rect(x, y, u * 5.6, size));
                    dc.DrawRectangle(_planksBase, null, new Rect(x + u * 5.6, y, u * 1.4, size));
                    dc.DrawRectangle(_slimeInnerBrush, null, new Rect(x + u * 6.8, y, u * 1.2, size));
                    dc.DrawRectangle(_stoneDark, null, new Rect(x + u * 1.2, y + u * 3.0, u * 3.2, u * 2.0));
                    break;

                case BlockType.StickyPistonLeft:
                    dc.DrawRectangle(_slimeInnerBrush, null, new Rect(x, y, u * 1.2, size));
                    dc.DrawRectangle(_planksBase, null, new Rect(x + u * 1.2, y, u * 1.4, size));
                    dc.DrawRectangle(_cobbleBase, _tileBorderPen, new Rect(x + u * 2.4, y, u * 5.6, size));
                    dc.DrawRectangle(_stoneDark, null, new Rect(x + u * 3.6, y + u * 3.0, u * 3.2, u * 2.0));
                    break;

                case BlockType.StickyPistonHead:
                    dc.DrawRectangle(_planksDark, null, new Rect(x, y + u * 3.0, size, u * 2.0));
                    dc.DrawRectangle(_planksBase, _tileBorderPen, new Rect(x + u * 2.2, y, u * 2.6, size));
                    dc.DrawRectangle(_slimeInnerBrush, null, new Rect(x + u * 4.8, y, u * 1.2, size));
                    break;

                case BlockType.DispenserRight:
                case BlockType.DispenserLeft:
                    bool dispR = (type == BlockType.DispenserRight);
                    dc.DrawRectangle(_cobbleBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_stoneDark, null, new Rect(x + u * 0.8, y + u * 0.8, u * 6.4, u * 6.4));
                    double mouthX = dispR ? (x + u * 4.6) : (x + u * 1.0);
                    dc.DrawRectangle(_bedrockDark, null, new Rect(mouthX, y + u * 2.6, u * 2.4, u * 2.4));
                    dc.DrawRectangle(_circuitOnBrush, null, new Rect(mouthX + u * 0.6, y + u * 5.5, u * 1.2, u * 0.9));
                    break;

                case BlockType.DropperRight:
                case BlockType.DropperLeft:
                    bool dropR = (type == BlockType.DropperRight);
                    dc.DrawRectangle(_stoneBase, _tileBorderPen, rect);
                    dc.DrawRectangle(_cobbleLight, null, new Rect(x + u * 0.9, y + u * 0.9, u * 6.2, u * 6.2));
                    double dMouthX = dropR ? (x + u * 4.6) : (x + u * 1.0);
                    dc.DrawRectangle(_bedrockDark, null, new Rect(dMouthX, y + u * 2.8, u * 2.4, u * 1.8));
                    dc.DrawRectangle(_bedrockDark, null, new Rect(dMouthX + u * 0.6, y + u * 4.6, u * 1.2, u * 1.1));
                    break;
            }
        }

        private void DrawCircuitWire(DrawingContext dc, double x, double y, double u, int tileX, int tileY, WorldMap map)
        {
            byte p = (map != null) ? map.GetPower(tileX, tileY) : (byte)15;
            Brush wireBrush;
            if (p == 0)
            {
                wireBrush = _circuitOffBrush;
            }
            else if (p >= 12)
            {
                wireBrush = _circuitOnBrush;
            }
            else
            {
                byte r = (byte)(120 + p * 9);
                wireBrush = new SolidColorBrush(Color.FromRgb(r, 24, 24));
            }

            dc.DrawRectangle(wireBrush, null, new Rect(x + u * 2.8, y + u * 3.4, u * 2.4, u * 2.4));

            if (map == null)
            {
                dc.DrawRectangle(wireBrush, null, new Rect(x + u * 0.6, y + u * 4.0, u * 6.8, u * 1.2));
                return;
            }

            bool connL = IsCircuitConnectable(map.GetBlock(tileX - 1, tileY)) || IsCircuitConnectable(map.GetBlock(tileX - 1, tileY - 1)) || IsCircuitConnectable(map.GetBlock(tileX - 1, tileY + 1));
            bool connR = IsCircuitConnectable(map.GetBlock(tileX + 1, tileY)) || IsCircuitConnectable(map.GetBlock(tileX + 1, tileY - 1)) || IsCircuitConnectable(map.GetBlock(tileX + 1, tileY + 1));
            bool connU = IsCircuitConnectable(map.GetBlock(tileX, tileY - 1));
            bool connD = IsCircuitConnectable(map.GetBlock(tileX, tileY + 1));

            if (connL) dc.DrawRectangle(wireBrush, null, new Rect(x, y + u * 3.9, u * 3.2, u * 1.4));
            if (connR) dc.DrawRectangle(wireBrush, null, new Rect(x + u * 4.8, y + u * 3.9, u * 3.2, u * 1.4));
            if (connU) dc.DrawRectangle(wireBrush, null, new Rect(x + u * 3.3, y, u * 1.4, u * 3.8));
            if (connD) dc.DrawRectangle(wireBrush, null, new Rect(x + u * 3.3, y + u * 5.2, u * 1.4, u * 2.8));
        }

        private static bool IsCircuitConnectable(BlockType b)
        {
            return b == BlockType.RedstoneWire
                || b == BlockType.RedstoneTorch
                || b == BlockType.RedstoneTorchOff
                || b == BlockType.LeverOff
                || b == BlockType.LeverOn
                || b == BlockType.PressurePlate
                || b == BlockType.RedstoneLamp
                || BlockRegistry.IsRepeater(b)
                || BlockRegistry.IsPiston(b)
                || BlockRegistry.IsCircuitContainer(b)
                || BlockRegistry.IsDoor(b);
        }

        private void DrawProceduralWall(DrawingContext dc, WallType wall, double x, double y, double size, int tileX, int tileY)
        {
            Rect rect = new Rect(x, y, size, size);
            double u = size / 8.0;
            int hash = ComputeTileHash(tileX, tileY);

            switch (wall)
            {
                case WallType.DirtWall:
                    dc.DrawRectangle(_wallDirtBase, null, rect);
                    dc.DrawRectangle(_wallDirtDark, null, new Rect(x + u * ((hash & 3) + 0.8), y + u * 1.4, u * 1.6, u * 1.4));
                    dc.DrawRectangle(_wallDirtDark, null, new Rect(x + u * (((hash >> 2) & 3) + 1.2), y + u * 5.0, u * 1.8, u * 1.4));
                    break;

                case WallType.StoneWall:
                    dc.DrawRectangle(_wallStoneBase, null, rect);
                    dc.DrawRectangle(_wallStoneDark, null, new Rect(x, y + u * 3.6, size, u * 0.5));
                    dc.DrawRectangle(_wallStoneDark, null, new Rect(x + u * ((hash & 3) + 1.0), y + u * 1.0, u * 2.4, u * 1.2));
                    dc.DrawRectangle(_wallStoneDark, null, new Rect(x + u * 4.2, y + u * 5.4, u * 2.6, u * 1.2));
                    break;

                case WallType.PlankWall:
                    dc.DrawRectangle(_wallPlankBase, null, rect);
                    dc.DrawRectangle(_wallPlankDark, null, new Rect(x, y + u * 2.0, size, u * 0.45));
                    dc.DrawRectangle(_wallPlankDark, null, new Rect(x, y + u * 4.5, size, u * 0.45));
                    dc.DrawRectangle(_wallPlankDark, null, new Rect(x, y + u * 6.8, size, u * 0.45));
                    if ((tileX & 1) == 0)
                    {
                        dc.DrawRectangle(_wallPlankDark, null, new Rect(x + u * 3.8, y, u * 0.4, size));
                    }
                    break;

                case WallType.CobbleWall:
                    dc.DrawRectangle(_wallCobbleDark, null, rect);
                    dc.DrawRectangle(_wallCobbleBase, null, new Rect(x + u * 0.4, y + u * 0.4, u * 3.3, u * 3.2));
                    dc.DrawRectangle(_wallCobbleBase, null, new Rect(x + u * 4.2, y + u * 0.4, u * 3.4, u * 3.2));
                    dc.DrawRectangle(_wallCobbleBase, null, new Rect(x + u * 0.4, y + u * 4.2, u * 2.6, u * 3.4));
                    dc.DrawRectangle(_wallCobbleBase, null, new Rect(x + u * 3.5, y + u * 4.2, u * 4.1, u * 3.4));
                    break;

                case WallType.SandstoneWall:
                    dc.DrawRectangle(_wallSandstoneBase, null, rect);
                    dc.DrawRectangle(_wallSandstoneDark, null, new Rect(x, y + u * 2.4, size, u * 0.55));
                    dc.DrawRectangle(_wallSandstoneDark, null, new Rect(x, y + u * 5.8, size, u * 0.55));
                    break;

                case WallType.TreeTrunk:
                    dc.DrawRectangle(_bgTreeTrunkBase, null, new Rect(x + u * 1.3, y, u * 5.4, size));
                    dc.DrawRectangle(_bgTreeTrunkDark, null, new Rect(x + u * 2.1, y, u * 1.0, size));
                    dc.DrawRectangle(_bgTreeTrunkDark, null, new Rect(x + u * 4.8, y, u * 1.1, size));
                    if ((hash & 1) == 0)
                    {
                        dc.DrawRectangle(_bgTreeTrunkDark, null, new Rect(x + u * 3.0, y + u * 3.0, u * 1.8, u * 1.2));
                    }
                    break;

                case WallType.TreeLeaves:
                    dc.DrawRectangle(_bgTreeLeavesBase, null, rect);
                    dc.DrawRectangle(_bgTreeLeavesDark, null, new Rect(x + u * 0.8, y + u * 1.0, u * 2.2, u * 2.0));
                    dc.DrawRectangle(_bgTreeLeavesLight, null, new Rect(x + u * 3.8, y + u * 0.7, u * 2.4, u * 2.0));
                    dc.DrawRectangle(_bgTreeLeavesLight, null, new Rect(x + u * 1.2, y + u * 4.6, u * 2.4, u * 2.2));
                    dc.DrawRectangle(_bgTreeLeavesDark, null, new Rect(x + u * 4.6, y + u * 4.4, u * 2.4, u * 2.4));
                    break;
            }
        }

        private void DrawOreBlock(DrawingContext dc, Rect rect, double x, double y, double u, int hash, Brush oreBrush)
        {
            dc.DrawRectangle(_stoneBase, _tileBorderPen, rect);
            dc.DrawRectangle(_stoneDark, null, new Rect(x + u * 0.8, y + u * 5.4, u * 2.2, u * 1.4));

            double ox1 = 1.0 + (hash & 3) * 0.6;
            double oy1 = 1.2 + ((hash >> 2) & 1) * 1.0;
            dc.DrawRectangle(oreBrush, null, new Rect(x + ox1 * u, y + oy1 * u, u * 1.9, u * 1.6));
            dc.DrawRectangle(oreBrush, null, new Rect(x + (4.5 - (hash & 1) * 0.7) * u, y + 3.2 * u, u * 2.0, u * 1.8));
            dc.DrawRectangle(oreBrush, null, new Rect(x + 2.2 * u, y + 5.2 * u, u * 1.8, u * 1.5));
        }

        private void DrawDirtSpeckles(DrawingContext dc, double x, double y, double u, int hash)
        {
            double px1 = ((hash & 3) * 1.6) + 0.7;
            double py1 = (((hash >> 2) & 3) * 1.4) + 2.8;
            double px2 = (((hash >> 4) & 3) * 1.7) + 1.2;
            double py2 = (((hash >> 6) & 3) * 1.3) + 3.4;

            dc.DrawRectangle(_dirtDark, null, new Rect(x + px1 * u, y + py1 * u, u * 1.2, u * 1.1));
            dc.DrawRectangle(_dirtLight, null, new Rect(x + px2 * u, y + py2 * u, u * 1.1, u * 1.0));
        }

        private void DrawAmbientNightOverlay(DrawingContext dc, DayNightCycle dayNight, double width, double height)
        {
            double darkness = dayNight.GetAmbientDarkness();
            if (darkness <= 0.01)
            {
                return;
            }

            byte alpha = (byte)Math.Min(145, (int)(darkness * 255.0));
            SolidColorBrush nightTint = new SolidColorBrush(Color.FromArgb(alpha, 10, 16, 36));
            dc.DrawRectangle(nightTint, null, new Rect(0.0, 0.0, width, height));
        }

        private void DrawMobsAndProjectiles(DrawingContext dc, MobManager mobManager, Camera2D camera)
        {
            if (mobManager == null)
            {
                return;
            }

            double tileSize = camera.TileSize;
            IList<MobEntity> mobs = mobManager.Mobs;

            for (int i = 0; i < mobs.Count; i++)
            {
                MobEntity mob = mobs[i];
                double sx = camera.WorldToScreenX(mob.X);
                double sy = camera.WorldToScreenY(mob.Y);
                double mw = mob.Width * tileSize;
                double mh = mob.Height * tileSize;

                if (sx + mw < -40 || sx > camera.ViewportWidth + 40 || sy + mh < -40 || sy > camera.ViewportHeight + 40)
                {
                    continue;
                }

                DrawSingleMob(dc, mob, sx, sy, mw, mh);

                if (mob.DamageFlashTimer > 0.0)
                {
                    dc.DrawRectangle(_damageFlashBrush, null, new Rect(sx, sy, mw, mh));
                }

                if (mob.Health < mob.MaxHealth)
                {
                    double ratio = Math.Max(0.0, mob.Health / (double)mob.MaxHealth);
                    double barW = Math.Max(26.0, mw);
                    double barX = sx + (mw - barW) * 0.5;
                    double barY = sy - 8.0;
                    dc.DrawRectangle(_hudPanelBg, null, new Rect(barX, barY, barW, 4.5));
                    dc.DrawRectangle(mob.IsHostile ? _heartFullBrush : _accentGreenBrush, null, new Rect(barX, barY, barW * ratio, 4.5));
                }
            }

            IList<ProjectileEntity> arrows = mobManager.Projectiles;
            for (int i = 0; i < arrows.Count; i++)
            {
                ProjectileEntity p = arrows[i];
                double px = camera.WorldToScreenX(p.X);
                double py = camera.WorldToScreenY(p.Y);
                double len = 12.0;
                double speed = Math.Max(0.1, Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy));
                double dx = (p.Vx / speed) * len;
                double dy = (p.Vy / speed) * len;
                dc.DrawLine(_arrowPen, new Point(px - dx * 0.5, py - dy * 0.5), new Point(px + dx * 0.5, py + dy * 0.5));
                dc.DrawRectangle(_whiteBrush, null, new Rect(px + dx * 0.45 - 1.5, py + dy * 0.45 - 1.5, 3.0, 3.0));
            }
        }

        private void DrawSingleMob(DrawingContext dc, MobEntity mob, double sx, double sy, double w, double h)
        {
            double legSwing = Math.Sin(mob.WalkPhase) * 3.0;

            switch (mob.Type)
            {
                case MobType.Sheep:
                    dc.DrawRectangle(_sheepFaceBrush, null, new Rect(sx + w * 0.16 + legSwing, sy + h * 0.68, w * 0.16, h * 0.32));
                    dc.DrawRectangle(_sheepFaceBrush, null, new Rect(sx + w * 0.66 - legSwing, sy + h * 0.68, w * 0.16, h * 0.32));
                    dc.DrawRectangle(_sheepWoolBrush, _tileBorderPen, new Rect(sx + w * 0.08, sy + h * 0.14, w * 0.78, h * 0.58));
                    double sHeadX = mob.Facing >= 0 ? sx + w * 0.68 : sx - w * 0.04;
                    dc.DrawRectangle(_sheepFaceBrush, _tileBorderPen, new Rect(sHeadX, sy + h * 0.16, w * 0.36, h * 0.38));
                    dc.DrawRectangle(_whiteBrush, null, new Rect(sHeadX + (mob.Facing >= 0 ? w * 0.22 : w * 0.06), sy + h * 0.26, 3.0, 3.0));
                    break;

                case MobType.Pig:
                    dc.DrawRectangle(_pigSnoutBrush, null, new Rect(sx + w * 0.16 + legSwing, sy + h * 0.70, w * 0.16, h * 0.30));
                    dc.DrawRectangle(_pigSnoutBrush, null, new Rect(sx + w * 0.66 - legSwing, sy + h * 0.70, w * 0.16, h * 0.30));
                    dc.DrawRectangle(_pigPinkBrush, _tileBorderPen, new Rect(sx + w * 0.06, sy + h * 0.18, w * 0.78, h * 0.55));
                    double pHeadX = mob.Facing >= 0 ? sx + w * 0.66 : sx - w * 0.04;
                    dc.DrawRectangle(_pigPinkBrush, _tileBorderPen, new Rect(pHeadX, sy + h * 0.20, w * 0.36, h * 0.40));
                    dc.DrawRectangle(_pigSnoutBrush, null, new Rect(pHeadX + (mob.Facing >= 0 ? w * 0.26 : -2.0), sy + h * 0.36, w * 0.14, h * 0.16));
                    dc.DrawRectangle(_playerEyeBrush, null, new Rect(pHeadX + (mob.Facing >= 0 ? w * 0.20 : w * 0.08), sy + h * 0.28, 3.0, 3.0));
                    break;

                case MobType.Zombie:
                    dc.DrawRectangle(_playerPantsBrush, null, new Rect(sx + w * 0.22 - legSwing, sy + h * 0.66, w * 0.44, h * 0.34));
                    dc.DrawRectangle(_zombieShirtBrush, _tileBorderPen, new Rect(sx + w * 0.14, sy + h * 0.30, w * 0.72, h * 0.38));
                    dc.DrawRectangle(_zombieSkinBrush, _tileBorderPen, new Rect(sx + w * 0.08, sy, w * 0.84, h * 0.30));
                    dc.DrawRectangle(_playerEyeBrush, null, new Rect(sx + (mob.Facing >= 0 ? w * 0.62 : w * 0.22), sy + h * 0.13, 3.5, 3.5));
                    double zArmX = mob.Facing >= 0 ? sx + w * 0.52 : sx - w * 0.32;
                    dc.DrawRectangle(_zombieSkinBrush, _tileBorderPen, new Rect(zArmX, sy + h * 0.34, w * 0.80, h * 0.12));
                    break;

                case MobType.Slime:
                    dc.DrawRectangle(_slimeOuterBrush, _tileBorderPen, new Rect(sx, sy, w, h));
                    dc.DrawRectangle(_slimeInnerBrush, null, new Rect(sx + w * 0.18, sy + h * 0.22, w * 0.64, h * 0.56));
                    dc.DrawRectangle(_playerEyeBrush, null, new Rect(sx + w * 0.25, sy + h * 0.32, 4.0, 4.0));
                    dc.DrawRectangle(_playerEyeBrush, null, new Rect(sx + w * 0.62, sy + h * 0.32, 4.0, 4.0));
                    break;

                case MobType.Skeleton:
                    dc.DrawRectangle(_skeletonBoneBrush, null, new Rect(sx + w * 0.24 - legSwing, sy + h * 0.66, w * 0.20, h * 0.34));
                    dc.DrawRectangle(_skeletonBoneBrush, null, new Rect(sx + w * 0.54 + legSwing, sy + h * 0.66, w * 0.20, h * 0.34));
                    dc.DrawRectangle(_skeletonBoneBrush, _tileBorderPen, new Rect(sx + w * 0.20, sy + h * 0.30, w * 0.60, h * 0.36));
                    dc.DrawRectangle(_skeletonDarkBrush, null, new Rect(sx + w * 0.28, sy + h * 0.38, w * 0.44, 3.0));
                    dc.DrawRectangle(_skeletonDarkBrush, null, new Rect(sx + w * 0.28, sy + h * 0.48, w * 0.44, 3.0));
                    dc.DrawRectangle(_skeletonBoneBrush, _tileBorderPen, new Rect(sx + w * 0.08, sy, w * 0.84, h * 0.30));
                    dc.DrawRectangle(_skeletonDarkBrush, null, new Rect(sx + (mob.Facing >= 0 ? w * 0.60 : w * 0.20), sy + h * 0.12, 4.5, 4.5));
                    double bowX = mob.Facing >= 0 ? sx + w * 0.90 : sx - w * 0.16;
                    dc.DrawRectangle(_woodBase, null, new Rect(bowX, sy + h * 0.28, 3.5, h * 0.28));
                    break;

                case MobType.Chicken:
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(sx + w * 0.28 + legSwing * 0.5, sy + h * 0.72, w * 0.14, h * 0.28));
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(sx + w * 0.58 - legSwing * 0.5, sy + h * 0.72, w * 0.14, h * 0.28));
                    dc.DrawRectangle(_whiteBrush, _tileBorderPen, new Rect(sx + w * 0.10, sy + h * 0.28, w * 0.76, h * 0.48));
                    double cHeadX = mob.Facing >= 0 ? sx + w * 0.58 : sx + w * 0.04;
                    dc.DrawRectangle(_whiteBrush, _tileBorderPen, new Rect(cHeadX, sy + h * 0.06, w * 0.36, h * 0.36));
                    dc.DrawRectangle(_accentGoldBrush, null, new Rect(cHeadX + (mob.Facing >= 0 ? w * 0.34 : -w * 0.14), sy + h * 0.20, w * 0.18, h * 0.12));
                    dc.DrawRectangle(_heartFullBrush, null, new Rect(cHeadX + (mob.Facing >= 0 ? w * 0.30 : -w * 0.06), sy + h * 0.32, w * 0.12, h * 0.12));
                    dc.DrawRectangle(_playerEyeBrush, null, new Rect(cHeadX + (mob.Facing >= 0 ? w * 0.22 : w * 0.06), sy + h * 0.14, 2.5, 2.5));
                    break;

                case MobType.Spider:
                    dc.DrawRectangle(_bedrockDark, null, new Rect(sx + w * 0.05 + legSwing, sy + h * 0.56, w * 0.12, h * 0.44));
                    dc.DrawRectangle(_bedrockDark, null, new Rect(sx + w * 0.32 - legSwing, sy + h * 0.56, w * 0.12, h * 0.44));
                    dc.DrawRectangle(_bedrockDark, null, new Rect(sx + w * 0.60 + legSwing, sy + h * 0.56, w * 0.12, h * 0.44));
                    dc.DrawRectangle(_bedrockDark, null, new Rect(sx + w * 0.84 - legSwing, sy + h * 0.56, w * 0.12, h * 0.44));
                    dc.DrawRectangle(_bedrockBase, _tileBorderPen, new Rect(sx + w * 0.06, sy + h * 0.16, w * 0.88, h * 0.48));
                    double spEyeX = mob.Facing >= 0 ? sx + w * 0.72 : sx + w * 0.10;
                    dc.DrawRectangle(_circuitOnBrush, null, new Rect(spEyeX, sy + h * 0.28, 3.5, 3.5));
                    dc.DrawRectangle(_circuitOnBrush, null, new Rect(spEyeX + 5.0, sy + h * 0.30, 3.0, 3.0));
                    break;
            }
        }

        /// <summary>
        /// 高分屏 DPI 精确对齐的半透明方块预览框：
        /// - 超出交互范围 或 与玩家碰撞箱重叠：红色半透明预览框；
        /// - 可交互范围内：白色半透明预览框（手持可放置方块时附带柔和实体色半透明预览）。
        /// </summary>
        private void DrawTargetHighlightAndCracks(DrawingContext dc, SandboxGameEngine engine, double pixelsPerDip)
        {
            BlockInteractor interactor = engine.Interactor;
            if (!interactor.HasHoverTarget)
            {
                return;
            }

            Camera2D camera = engine.Camera;
            double tileSize = camera.TileSize;
            int tx = interactor.HoverTileX;
            int ty = interactor.HoverTileY;
            double sx = SnapToDevicePixel(camera.WorldToScreenX(tx), pixelsPerDip);
            double sy = SnapToDevicePixel(camera.WorldToScreenY(ty), pixelsPerDip);
            double inset = SnapToDevicePixel(1.0, pixelsPerDip);
            Rect targetRect = new Rect(sx + inset, sy + inset, tileSize - inset * 2.0, tileSize - inset * 2.0);

            bool overlapsPlayer = engine.Player.IntersectsTile(tx, ty);

            if (!interactor.IsHoverInRange || overlapsPlayer)
            {
                dc.DrawRectangle(_previewInvalidFillBrush, _hoverInvalidPen, targetRect);
                return;
            }

            ItemDefinition held = ItemRegistry.Get(engine.Inventory.SelectedSlot.ItemType);
            if (interactor.CanPlaceAt(engine.Map, engine.Player, engine.Inventory, tx, ty))
            {
                SolidColorBrush ghostBrush = new SolidColorBrush(Color.FromArgb(108, held.PrimaryColor.R, held.PrimaryColor.G, held.PrimaryColor.B));
                if (held.PlacesDoor)
                {
                    dc.DrawRectangle(ghostBrush, _hoverInRangePen, new Rect(sx + tileSize * 0.25, sy - tileSize, tileSize * 0.5, tileSize * 2.0));
                }
                else if (held.PlacesBed)
                {
                    dc.DrawRectangle(ghostBrush, _hoverInRangePen, new Rect(sx, sy + tileSize * 0.35, tileSize * 2.0, tileSize * 0.65));
                }
                else if (held.IsPlaceableWall)
                {
                    dc.DrawRectangle(ghostBrush, _hoverInRangePen, new Rect(sx + 3.0, sy + 3.0, tileSize - 6.0, tileSize - 6.0));
                }
                else
                {
                    dc.DrawRectangle(ghostBrush, _hoverInRangePen, targetRect);
                }
            }
            else if (held.ToolCategory == ToolCategory.Hammer && engine.Map.GetWall(tx, ty) != WallType.None)
            {
                dc.DrawRectangle(_previewValidFillBrush, _slotSelectedPen, targetRect);
            }
            else
            {
                dc.DrawRectangle(_previewValidFillBrush, _hoverInRangePen, targetRect);
            }

            if (interactor.IsMining && interactor.MiningProgress > 0.0)
            {
                double mx = SnapToDevicePixel(camera.WorldToScreenX(interactor.MiningTileX), pixelsPerDip);
                double my = SnapToDevicePixel(camera.WorldToScreenY(interactor.MiningTileY), pixelsPerDip);
                double cx = mx + tileSize * 0.5;
                double cy = my + tileSize * 0.5;
                double progress = Math.Min(1.0, interactor.MiningProgress);

                int crackStages = Math.Max(1, (int)Math.Ceiling(progress * 5.0));
                if (crackStages >= 1) dc.DrawLine(_crackPen, new Point(cx - 4, cy - 3), new Point(cx + 5, cy + 4));
                if (crackStages >= 2) dc.DrawLine(_crackPen, new Point(cx + 4, cy - 6), new Point(cx - 2, cy + 2));
                if (crackStages >= 3)
                {
                    dc.DrawLine(_crackPen, new Point(cx - 10, cy - 8), new Point(cx - 2, cy - 1));
                    dc.DrawLine(_crackPen, new Point(cx + 2, cy + 2), new Point(cx + 11, cy + 9));
                }
                if (crackStages >= 4)
                {
                    dc.DrawLine(_crackPen, new Point(cx - 9, cy + 10), new Point(cx + 1, cy + 1));
                    dc.DrawLine(_crackPen, new Point(cx + 1, cy - 1), new Point(cx + 10, cy - 10));
                }
                if (crackStages >= 5)
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(85, 0, 0, 0)), null, new Rect(mx, my, tileSize, tileSize));
                }

                double barY = my + tileSize + 3.0;
                dc.DrawRectangle(_hudPanelBg, null, new Rect(mx + 2, barY, tileSize - 4, 4.0));
                dc.DrawRectangle(_accentGoldBrush, null, new Rect(mx + 2, barY, (tileSize - 4) * progress, 4.0));
            }
        }

        private void DrawPlayer(DrawingContext dc, PlayerState player, InventorySystem inventory, Camera2D camera)
        {
            double tileSize = camera.TileSize;
            double sx = camera.WorldToScreenX(player.X);
            double sy = camera.WorldToScreenY(player.Y);
            double pw = player.Width * tileSize;
            double ph = player.Height * tileSize;

            double legSwing = Math.Sin(player.WalkPhase) * 4.5;
            double armSwing = player.IsSwinging
                ? Math.Sin(player.SwingPhase) * 9.0
                : -Math.Sin(player.WalkPhase) * 3.5;

            double headH = ph * 0.30;
            double torsoH = ph * 0.38;
            double legH = ph * 0.32;
            double bodyW = pw * 0.74;
            double bodyX = sx + (pw - bodyW) * 0.5;

            double legW = bodyW * 0.48;
            double backLegX = bodyX + (bodyW - legW) * 0.5 - legSwing * 0.6;
            double frontLegX = bodyX + (bodyW - legW) * 0.5 + legSwing * 0.6;
            double legY = sy + headH + torsoH;

            dc.DrawRectangle(_playerPantsBrush, null, new Rect(backLegX, legY, legW, legH - 3.0));
            dc.DrawRectangle(_playerShoeBrush, null, new Rect(backLegX, legY + legH - 4.0, legW, 4.0));
            dc.DrawRectangle(_playerShirtBrush, _tileBorderPen, new Rect(bodyX, sy + headH, bodyW, torsoH));
            dc.DrawRectangle(_playerPantsBrush, _tileBorderPen, new Rect(frontLegX, legY, legW, legH - 3.0));
            dc.DrawRectangle(_playerShoeBrush, null, new Rect(frontLegX, legY + legH - 4.0, legW, 4.0));

            double headW = pw * 0.88;
            double headX = sx + (pw - headW) * 0.5;
            dc.DrawRectangle(_playerSkinBrush, _tileBorderPen, new Rect(headX, sy, headW, headH));
            dc.DrawRectangle(_playerHairBrush, null, new Rect(headX, sy, headW, headH * 0.34));
            if (player.FacingDirection >= 0)
            {
                dc.DrawRectangle(_playerHairBrush, null, new Rect(headX, sy, headW * 0.25, headH * 0.62));
                dc.DrawRectangle(_playerEyeBrush, null, new Rect(headX + headW * 0.62, sy + headH * 0.46, 3.5, 3.5));
            }
            else
            {
                dc.DrawRectangle(_playerHairBrush, null, new Rect(headX + headW * 0.75, sy, headW * 0.25, headH * 0.62));
                dc.DrawRectangle(_playerEyeBrush, null, new Rect(headX + headW * 0.22, sy + headH * 0.46, 3.5, 3.5));
            }

            double armW = bodyW * 0.38;
            double armH = torsoH * 0.82;
            double armX = bodyX + (bodyW - armW) * 0.5 + player.FacingDirection * (armSwing * 0.45 + 2.0);
            double armY = sy + headH + 2.0 - Math.Abs(armSwing) * 0.2;
            dc.DrawRectangle(_playerSkinBrush, _tileBorderPen, new Rect(armX, armY, armW, armH));
            dc.DrawRectangle(_playerShirtBrush, null, new Rect(armX, armY, armW, armH * 0.42));

            if (!inventory.SelectedSlot.IsEmpty)
            {
                double miniSize = 13.0;
                double itemX = player.FacingDirection >= 0 ? armX + armW - 2.0 : armX - miniSize + 2.0;
                double itemY = armY + armH - miniSize + 2.0;
                DrawItemIcon(dc, inventory.SelectedSlot.ItemType, itemX, itemY, miniSize);
            }

            if (player.DamageFlashTimer > 0.0)
            {
                dc.DrawRectangle(_damageFlashBrush, null, new Rect(sx, sy, pw, ph));
            }
        }

        private void DrawParticles(DrawingContext dc, ParticleSystem particles, Camera2D camera)
        {
            IList<Particle> active = particles.ActiveParticles;
            double tileSize = camera.TileSize;

            for (int i = 0; i < active.Count; i++)
            {
                Particle p = active[i];
                double alphaRatio = Math.Max(0.0, Math.Min(1.0, p.Life / p.MaxLife));
                byte alpha = (byte)(alphaRatio * 235);
                SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(alpha, p.Color.R, p.Color.G, p.Color.B));

                double px = camera.WorldToScreenX(p.X);
                double py = camera.WorldToScreenY(p.Y);
                double size = p.Size * tileSize;
                dc.DrawRectangle(brush, null, new Rect(px, py, size, size));
            }
        }

        public void DrawItemIcon(DrawingContext dc, ItemType itemType, double x, double y, double size)
        {
            if (itemType == ItemType.None)
            {
                return;
            }

            ItemDefinition def = ItemRegistry.Get(itemType);
            if (def.IsPlaceableBlock)
            {
                DrawProceduralBlock(dc, def.PlacesBlock, x, y, size, 2, 3);
                return;
            }

            if (def.IsPlaceableWall)
            {
                DrawProceduralWall(dc, def.PlacesWall, x + 2.0, y + 2.0, size - 4.0, 2, 3);
                dc.DrawRectangle(null, _slotBorderPen, new Rect(x + 2.0, y + 2.0, size - 4.0, size - 4.0));
                return;
            }

            if (def.PlacesDoor)
            {
                double du = size / 8.0;
                dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + du * 1.8, y + du * 0.4, du * 4.4, du * 7.2));
                dc.DrawRectangle(_doorPanelBrush, null, new Rect(x + du * 2.3, y + du * 0.9, du * 3.4, du * 6.2));
                dc.DrawRectangle(_doorWindowBrush, null, new Rect(x + du * 2.8, y + du * 1.5, du * 2.4, du * 2.0));
                dc.DrawRectangle(_accentGoldBrush, null, new Rect(x + du * 4.6, y + du * 4.2, du * 0.8, du * 0.8));
                return;
            }

            if (def.PlacesBed)
            {
                double bu = size / 8.0;
                dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + bu * 0.4, y + bu * 2.4, bu * 1.0, bu * 4.6));
                dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + bu * 6.6, y + bu * 3.6, bu * 1.0, bu * 3.4));
                dc.DrawRectangle(_doorFrameBrush, null, new Rect(x + bu * 0.4, y + bu * 5.2, bu * 7.2, bu * 1.1));
                dc.DrawRectangle(_bedPillowBrush, null, new Rect(x + bu * 1.4, y + bu * 3.2, bu * 2.2, bu * 2.0));
                dc.DrawRectangle(_bedBlanketBrush, null, new Rect(x + bu * 3.5, y + bu * 3.4, bu * 3.2, bu * 1.9));
                return;
            }

            SolidColorBrush primary = new SolidColorBrush(def.PrimaryColor);
            SolidColorBrush secondary = new SolidColorBrush(def.SecondaryColor);
            double u = size / 8.0;

            switch (def.ToolCategory)
            {
                case ToolCategory.Hammer:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.3, y + u * 2.6, u * 1.4, u * 5.0));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.0, y + u * 0.8, u * 6.0, u * 2.6));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 1.0, y + u * 2.4, u * 6.0, u * 1.0));
                    return;

                case ToolCategory.Hoe:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.6, y + u * 1.6, u * 1.3, u * 6.0));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.2, y + u * 1.0, u * 3.8, u * 1.6));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 1.2, y + u * 2.4, u * 1.4, u * 1.4));
                    return;

                case ToolCategory.Bow:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 1.4, y + u * 0.8, u * 2.4, u * 1.2));
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.4, y + u * 1.6, u * 1.6, u * 4.8));
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 1.4, y + u * 6.0, u * 2.4, u * 1.2));
                    dc.DrawRectangle(_whiteBrush, null, new Rect(x + u * 1.6, y + u * 1.6, u * 0.7, u * 4.8));
                    return;

                case ToolCategory.Pickaxe:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.3, y + u * 2.2, u * 1.4, u * 5.6));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 0.8, y + u * 0.8, u * 6.4, u * 1.8));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 0.4, y + u * 2.2, u * 1.4, u * 1.6));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 6.2, y + u * 2.2, u * 1.4, u * 1.6));
                    return;

                case ToolCategory.Axe:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.5, y + u * 1.2, u * 1.4, u * 6.4));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.0, y + u * 1.0, u * 3.6, u * 3.4));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 1.0, y + u * 3.2, u * 1.8, u * 1.5));
                    return;

                case ToolCategory.Shovel:
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.3, y + u * 3.2, u * 1.4, u * 4.5));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 2.0, y + u * 0.6, u * 4.0, u * 3.2));
                    return;

                case ToolCategory.Sword:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 3.0, y + u * 0.4, u * 2.0, u * 4.8));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 1.4, y + u * 4.8, u * 5.2, u * 1.1));
                    dc.DrawRectangle(_woodBase, null, new Rect(x + u * 3.3, y + u * 5.8, u * 1.4, u * 2.0));
                    return;
            }

            switch (itemType)
            {
                case ItemType.Stick:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 3.2, y + u * 0.8, u * 1.6, u * 6.4));
                    break;

                case ItemType.IronIngot:
                case ItemType.GoldIngot:
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 0.8, y + u * 2.4, u * 6.4, u * 3.4));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.4, y + u * 2.0, u * 5.2, u * 2.4));
                    break;

                case ItemType.Diamond:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 2.0, y + u * 1.0, u * 4.0, u * 6.0));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.0, y + u * 2.2, u * 6.0, u * 3.6));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 2.6, y + u * 2.0, u * 1.8, u * 1.8));
                    break;

                case ItemType.Apple:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.4, y + u * 2.2, u * 5.2, u * 4.8));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 3.6, y + u * 0.8, u * 2.2, u * 1.4));
                    break;

                case ItemType.RawMeat:
                case ItemType.CookedMeat:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.0, y + u * 2.0, u * 5.8, u * 4.2));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 2.2, y + u * 3.0, u * 2.4, u * 1.8));
                    break;

                case ItemType.Wheat:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.5, y + u * 1.0, u * 1.4, u * 6.0));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 3.4, y + u * 0.8, u * 1.5, u * 6.4));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 5.3, y + u * 1.4, u * 1.3, u * 5.6));
                    break;

                case ItemType.Bread:
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 0.8, y + u * 2.6, u * 6.4, u * 3.4));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.3, y + u * 2.0, u * 5.4, u * 2.8));
                    break;

                case ItemType.Arrow:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.4, y + u * 3.5, u * 4.8, u * 1.1));
                    dc.DrawRectangle(_stoneLight, null, new Rect(x + u * 5.6, y + u * 2.6, u * 1.8, u * 2.8));
                    dc.DrawRectangle(_whiteBrush, null, new Rect(x + u * 0.6, y + u * 2.6, u * 1.4, u * 2.8));
                    break;

                case ItemType.Slimeball:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.4, y + u * 1.6, u * 5.2, u * 5.0));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 2.4, y + u * 2.6, u * 3.0, u * 2.8));
                    break;

                case ItemType.String:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.2, y + u * 2.0, u * 5.6, u * 0.9));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 1.6, y + u * 3.8, u * 4.8, u * 0.9));
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.2, y + u * 5.4, u * 5.6, u * 0.9));
                    break;

                case ItemType.Feather:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 2.2, y + u * 1.0, u * 3.8, u * 4.4));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 1.6, y + u * 5.0, u * 1.4, u * 2.2));
                    break;

                case ItemType.Flint:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 2.0, y + u * 1.4, u * 4.2, u * 5.2));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 3.2, y + u * 2.4, u * 2.4, u * 3.4));
                    break;

                default:
                    dc.DrawRectangle(primary, null, new Rect(x + u * 1.5, y + u * 1.8, u * 5.0, u * 4.6));
                    dc.DrawRectangle(secondary, null, new Rect(x + u * 2.4, y + u * 2.4, u * 2.2, u * 2.0));
                    break;
            }
        }

        private void DrawHud(DrawingContext dc, SandboxGameEngine engine, double width, double height, double pixelsPerDip)
        {
            DrawTopLeftStatusPanel(dc, engine, pixelsPerDip);
            DrawHotbar(dc, engine.Inventory, width, height, pixelsPerDip);
            DrawControlsHint(dc, width, height, pixelsPerDip);

            if (!string.IsNullOrEmpty(engine.StatusBannerText) && engine.StatusBannerTimer > 0.0)
            {
                DrawStatusToast(dc, engine.StatusBannerText, width, pixelsPerDip);
            }
        }

        private void DrawTopLeftStatusPanel(DrawingContext dc, SandboxGameEngine engine, double pixelsPerDip)
        {
            Rect panelRect = new Rect(12.0, 12.0, 272.0, 102.0);
            dc.DrawRoundedRectangle(_hudPanelBg, _hudBorderPen, panelRect, 6.0, 6.0);

            // 10 颗生命值红心
            int maxIcons = 10;
            double hpStep = engine.Player.MaxHealth / (double)maxIcons;
            for (int i = 0; i < maxIcons; i++)
            {
                double hx = 22.0 + i * 16.0;
                double hy = 21.0;
                bool full = engine.Player.Health >= (i + 1) * hpStep;
                bool half = !full && engine.Player.Health >= (i + 0.5) * hpStep;
                DrawPixelHeart(dc, hx, hy, full, half);
            }
            dc.DrawText(CreateText(engine.Player.Health.ToString(), 11.5, _boldTypeface, _whiteBrush, pixelsPerDip), new Point(190.0, 19.0));

            // 10 个饱食度红苹果
            double hungerStep = engine.Player.MaxHunger / (double)maxIcons;
            for (int i = 0; i < maxIcons; i++)
            {
                double gx = 22.0 + i * 16.0;
                double gy = 39.0;
                bool full = engine.Player.Hunger >= (i + 1) * hungerStep;
                DrawPixelApple(dc, gx, gy, full);
            }
            dc.DrawText(CreateText(engine.Player.Hunger.ToString(), 11.5, _boldTypeface, _accentGoldBrush, pixelsPerDip), new Point(190.0, 37.0));

            // 昼夜时钟
            dc.DrawText(CreateText(engine.DayNight.GetClockText(), 11.5, _uiTypeface, _whiteBrush, pixelsPerDip), new Point(22.0, 58.0));

            // 群系、坐标与工作站状态
            string stationNote = string.Empty;
            if (engine.IsNearCraftingTable && engine.IsNearFurnace)
            {
                stationNote = " | 工作台+熔炉✓";
            }
            else if (engine.IsNearCraftingTable)
            {
                stationNote = " | 工作台✓";
            }
            else if (engine.IsNearFurnace)
            {
                stationNote = " | 熔炉✓";
            }

            string biomeLine = string.Format(
                "群系:{0}  X:{1} Y:{2}{3}",
                BiomeHelper.GetDisplayName(engine.CurrentBiome),
                (int)Math.Floor(engine.Player.CenterX),
                (int)Math.Floor(engine.Player.Y + engine.Player.Height),
                stationNote);

            dc.DrawText(CreateText(biomeLine, 10.5, _uiTypeface, string.IsNullOrEmpty(stationNote) ? _mutedTextBrush : _accentGreenBrush, pixelsPerDip), new Point(22.0, 78.0));
        }

        private void DrawPixelHeart(DrawingContext dc, double x, double y, bool full, bool half)
        {
            const double p = 2.3;
            dc.DrawRectangle(_heartEmptyBrush, null, new Rect(x + p, y, p, p));
            dc.DrawRectangle(_heartEmptyBrush, null, new Rect(x + p * 3, y, p, p));
            dc.DrawRectangle(_heartEmptyBrush, null, new Rect(x, y + p, p * 5, p));
            dc.DrawRectangle(_heartEmptyBrush, null, new Rect(x + p, y + p * 2, p * 3, p));
            dc.DrawRectangle(_heartEmptyBrush, null, new Rect(x + p * 2, y + p * 3, p, p));

            if (full)
            {
                dc.DrawRectangle(_heartFullBrush, null, new Rect(x + p, y, p, p));
                dc.DrawRectangle(_heartFullBrush, null, new Rect(x + p * 3, y, p, p));
                dc.DrawRectangle(_heartFullBrush, null, new Rect(x, y + p, p * 5, p));
                dc.DrawRectangle(_heartFullBrush, null, new Rect(x + p, y + p * 2, p * 3, p));
                dc.DrawRectangle(_heartFullBrush, null, new Rect(x + p * 2, y + p * 3, p, p));
            }
            else if (half)
            {
                dc.DrawRectangle(_heartFullBrush, null, new Rect(x + p, y, p, p));
                dc.DrawRectangle(_heartFullBrush, null, new Rect(x, y + p, p * 2.5, p));
                dc.DrawRectangle(_heartFullBrush, null, new Rect(x + p, y + p * 2, p * 1.5, p));
            }
        }

        /// <summary>
        /// 绘制像素风红苹果饱食度图标（满值红苹果+绿叶高光，空值暗轮廓）。
        /// </summary>
        private void DrawPixelApple(DrawingContext dc, double x, double y, bool full)
        {
            const double p = 2.1;
            Brush body = full ? _appleRedBrush : _appleEmptyBrush;

            // 苹果轮廓
            dc.DrawRectangle(body, null, new Rect(x + p, y + p, p * 3.0, p));
            dc.DrawRectangle(body, null, new Rect(x, y + p * 2.0, p * 5.0, p * 2.0));
            dc.DrawRectangle(body, null, new Rect(x + p, y + p * 4.0, p * 3.0, p * 0.9));

            if (full)
            {
                // 果柄、绿叶与左上方高光点
                dc.DrawRectangle(_appleStemBrush, null, new Rect(x + p * 2.0, y, p * 0.9, p * 1.2));
                dc.DrawRectangle(_appleLeafBrush, null, new Rect(x + p * 2.9, y, p * 1.6, p * 1.1));
                dc.DrawRectangle(_appleHighlightBrush, null, new Rect(x + p * 0.9, y + p * 2.1, p * 0.9, p * 0.9));
            }
        }

        private void DrawHotbar(DrawingContext dc, InventorySystem inventory, double width, double height, double pixelsPerDip)
        {
            InventorySlot activeSlot = inventory.SelectedSlot;
            if (!activeSlot.IsEmpty)
            {
                ItemDefinition activeDef = ItemRegistry.Get(activeSlot.ItemType);
                string label = activeDef.DisplayName;
                if (activeDef.MaxDurability > 0)
                {
                    label += string.Format(" (耐久 {0}/{1})", activeSlot.Durability, activeDef.MaxDurability);
                }
                else if (activeDef.IsFood)
                {
                    label += " [右键食用]";
                }

                FormattedText nameText = CreateText(label, 11.5, _boldTypeface, _whiteBrush, pixelsPerDip);
                double nx = (width - nameText.Width) * 0.5;
                double ny = height - 98.0;
                dc.DrawRoundedRectangle(_hudPanelBg, null, new Rect(nx - 8.0, ny - 2.0, nameText.Width + 16.0, nameText.Height + 4.0), 4.0, 4.0);
                dc.DrawText(nameText, new Point(nx, ny));
            }

            for (int i = 0; i < inventory.SlotCount; i++)
            {
                InventorySlot slot = inventory.GetSlot(i);
                bool selected = (i == inventory.SelectedIndex);
                Rect rect = GetHotbarSlotRect(i, inventory.SlotCount, width, height);

                dc.DrawRoundedRectangle(
                    selected ? _slotSelectedBg : _slotBg,
                    selected ? _slotSelectedPen : _slotBorderPen,
                    rect,
                    5.0,
                    5.0);

                FormattedText keyLabel = CreateText((i + 1).ToString(), 9.5, _boldTypeface, _mutedTextBrush, pixelsPerDip);
                dc.DrawText(keyLabel, new Point(rect.X + 3.5, rect.Y + 1.5));

                if (!slot.IsEmpty)
                {
                    double iconSize = 24.0;
                    double iconX = rect.X + (rect.Width - iconSize) * 0.5;
                    double iconY = rect.Y + 11.0;
                    DrawItemIcon(dc, slot.ItemType, iconX, iconY, iconSize);

                    if (slot.Count > 1)
                    {
                        FormattedText countText = CreateText(slot.Count.ToString(), 10.5, _boldTypeface, _whiteBrush, pixelsPerDip);
                        dc.DrawText(countText, new Point(rect.Right - countText.Width - 3.5, rect.Bottom - countText.Height - 1.5));
                    }
                    else if (slot.MaxDurability > 0 && slot.Durability < slot.MaxDurability)
                    {
                        double ratio = Math.Max(0.0, slot.Durability / (double)slot.MaxDurability);
                        Brush durBrush = ratio > 0.5 ? _accentGreenBrush : (ratio > 0.25 ? _accentGoldBrush : _heartFullBrush);
                        dc.DrawRectangle(_bedrockDark, null, new Rect(rect.X + 5.0, rect.Bottom - 6.0, rect.Width - 10.0, 3.0));
                        dc.DrawRectangle(durBrush, null, new Rect(rect.X + 5.0, rect.Bottom - 6.0, (rect.Width - 10.0) * ratio, 3.0));
                    }
                }
            }
        }

        private void DrawControlsHint(DrawingContext dc, double width, double height, double pixelsPerDip)
        {
            const string hint = "A/D 移动 | Space 跳跃 | 左键 挖掘/攻击 | 木锤或Shift+左键 拆背景墙 | 右键 开关门/放方块与墙/食用 | 1-9 切换 | E 背包合成";
            FormattedText text = CreateText(hint, 10.5, _uiTypeface, _mutedTextBrush, pixelsPerDip);
            double x = Math.Max(10.0, (width - text.Width) * 0.5);
            double y = height - 21.0;

            dc.DrawRoundedRectangle(
                _hudPanelBg,
                null,
                new Rect(x - 10.0, y - 2.0, text.Width + 20.0, text.Height + 4.0),
                4.0,
                4.0);
            dc.DrawText(text, new Point(x, y));
        }

        private void DrawStatusToast(DrawingContext dc, string message, double width, double pixelsPerDip)
        {
            FormattedText text = CreateText(message, 12.0, _boldTypeface, _whiteBrush, pixelsPerDip);
            double boxW = text.Width + 24.0;
            double boxH = text.Height + 10.0;
            double x = (width - boxW) * 0.5;
            double y = 14.0;

            dc.DrawRoundedRectangle(_hudPanelBg, _hudBorderPen, new Rect(x, y, boxW, boxH), 6.0, 6.0);
            dc.DrawText(text, new Point(x + 12.0, y + 5.0));
        }

        private static FormattedText CreateText(string content, double fontSize, Typeface typeface, Brush brush, double pixelsPerDip)
        {
            return new FormattedText(
                content,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSize,
                brush,
                pixelsPerDip);
        }

        private static int ComputeTileHash(int x, int y)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return (h ^ (h >> 16)) & 0x7FFFFFFF;
            }
        }

        private static double[,] GenerateStarCoords(int count)
        {
            Random rng = new Random(2026);
            double[,] coords = new double[count, 3];
            for (int i = 0; i < count; i++)
            {
                coords[i, 0] = rng.NextDouble();
                coords[i, 1] = rng.NextDouble();
                coords[i, 2] = rng.NextDouble() * Math.PI * 2.0;
            }

            return coords;
        }

        private static SolidColorBrush FreezeBrush(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Pen FreezePen(Color color, double thickness)
        {
            Pen pen = new Pen(FreezeBrush(color), thickness);
            pen.Freeze();
            return pen;
        }
    }
}
