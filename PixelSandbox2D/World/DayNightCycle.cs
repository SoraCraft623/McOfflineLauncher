using System;
using System.Windows.Media;

namespace PixelSandbox2D.World
{
    /// <summary>
    /// 昼夜循环与漂浮云朵状态（5 分钟一完整昼夜）。
    /// TimeOfDay 取值 [0, 1)：0.00 = 午夜，0.25 = 日出，0.50 = 正午，0.75 = 日落。
    /// </summary>
    internal sealed class DayNightCycle
    {
        public const double DayDurationSeconds = 300.0;
        public const double DefaultStartTime = 0.40;

        public sealed class CloudState
        {
            public double NormalizedX { get; set; }
            public double NormalizedY { get; set; }
            public double Width { get; set; }
            public double Height { get; set; }
            public double Speed { get; set; }
        }

        private readonly CloudState[] _clouds;

        public double TimeOfDay { get; private set; }
        public int DayCount { get; private set; }
        public double ElapsedVisualTime { get; private set; }

        public CloudState[] Clouds
        {
            get { return _clouds; }
        }

        public DayNightCycle()
        {
            TimeOfDay = DefaultStartTime;
            DayCount = 1;
            _clouds = CreateClouds();
        }

        public void Reset()
        {
            TimeOfDay = DefaultStartTime;
            DayCount = 1;
            ElapsedVisualTime = 0.0;
        }

        public void SetState(double timeOfDay, int dayCount)
        {
            double normalized = timeOfDay % 1.0;
            if (normalized < 0.0)
            {
                normalized += 1.0;
            }

            TimeOfDay = normalized;
            DayCount = Math.Max(1, dayCount);
        }

        public void Update(double dt)
        {
            ElapsedVisualTime += dt;
            TimeOfDay += dt / DayDurationSeconds;

            while (TimeOfDay >= 1.0)
            {
                TimeOfDay -= 1.0;
                DayCount++;
            }

            for (int i = 0; i < _clouds.Length; i++)
            {
                _clouds[i].NormalizedX += _clouds[i].Speed * dt;
                if (_clouds[i].NormalizedX > 1.2)
                {
                    _clouds[i].NormalizedX = -0.25;
                }
            }
        }

        public double GetDaylightFactor()
        {
            double sunHeight = Math.Cos((TimeOfDay - 0.5) * Math.PI * 2.0);
            return Clamp((sunHeight + 0.25) / 0.95, 0.0, 1.0);
        }

        public double GetAmbientDarkness()
        {
            double daylight = GetDaylightFactor();
            return (1.0 - daylight) * 0.52;
        }

        public double GetStarOpacity()
        {
            double daylight = GetDaylightFactor();
            return Clamp((0.45 - daylight) / 0.45, 0.0, 1.0);
        }

        public void GetSkyGradientColors(out Color topColor, out Color bottomColor)
        {
            Color nightTop = Color.FromRgb(12, 18, 42);
            Color nightBottom = Color.FromRgb(26, 36, 70);

            Color dawnTop = Color.FromRgb(78, 102, 166);
            Color dawnBottom = Color.FromRgb(246, 166, 114);

            Color dayTop = Color.FromRgb(82, 162, 245);
            Color dayBottom = Color.FromRgb(186, 226, 255);

            Color duskTop = Color.FromRgb(64, 62, 128);
            Color duskBottom = Color.FromRgb(235, 120, 88);

            double t = TimeOfDay;
            if (t < 0.20)
            {
                topColor = nightTop;
                bottomColor = nightBottom;
            }
            else if (t < 0.30)
            {
                double k = (t - 0.20) / 0.10;
                topColor = LerpColor(nightTop, dawnTop, k);
                bottomColor = LerpColor(nightBottom, dawnBottom, k);
            }
            else if (t < 0.38)
            {
                double k = (t - 0.30) / 0.08;
                topColor = LerpColor(dawnTop, dayTop, k);
                bottomColor = LerpColor(dawnBottom, dayBottom, k);
            }
            else if (t < 0.68)
            {
                topColor = dayTop;
                bottomColor = dayBottom;
            }
            else if (t < 0.77)
            {
                double k = (t - 0.68) / 0.09;
                topColor = LerpColor(dayTop, duskTop, k);
                bottomColor = LerpColor(dayBottom, duskBottom, k);
            }
            else if (t < 0.86)
            {
                double k = (t - 0.77) / 0.09;
                topColor = LerpColor(duskTop, nightTop, k);
                bottomColor = LerpColor(duskBottom, nightBottom, k);
            }
            else
            {
                topColor = nightTop;
                bottomColor = nightBottom;
            }
        }

        public string GetPhaseLabel()
        {
            if (TimeOfDay >= 0.22 && TimeOfDay < 0.34)
            {
                return "黎明";
            }

            if (TimeOfDay >= 0.34 && TimeOfDay < 0.70)
            {
                return "白天";
            }

            if (TimeOfDay >= 0.70 && TimeOfDay < 0.83)
            {
                return "黄昏";
            }

            return "夜晚";
        }

        public string GetClockText()
        {
            int totalMinutes = (int)Math.Floor(TimeOfDay * 24.0 * 60.0) % (24 * 60);
            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            return string.Format("第 {0} 天  {1:D2}:{2:D2} ({3})", DayCount, hours, minutes, GetPhaseLabel());
        }

        private static CloudState[] CreateClouds()
        {
            return new CloudState[]
            {
                new CloudState { NormalizedX = 0.08, NormalizedY = 0.14, Width = 112, Height = 26, Speed = 0.008 },
                new CloudState { NormalizedX = 0.36, NormalizedY = 0.22, Width = 86, Height = 22, Speed = 0.006 },
                new CloudState { NormalizedX = 0.62, NormalizedY = 0.12, Width = 132, Height = 28, Speed = 0.009 },
                new CloudState { NormalizedX = 0.88, NormalizedY = 0.26, Width = 96, Height = 22, Speed = 0.007 },
                new CloudState { NormalizedX = 0.18, NormalizedY = 0.31, Width = 78, Height = 18, Speed = 0.005 }
            };
        }

        private static Color LerpColor(Color a, Color b, double t)
        {
            double k = Clamp(t, 0.0, 1.0);
            byte r = (byte)Math.Round(a.R + (b.R - a.R) * k);
            byte g = (byte)Math.Round(a.G + (b.G - a.G) * k);
            byte bl = (byte)Math.Round(a.B + (b.B - a.B) * k);
            return Color.FromRgb(r, g, bl);
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
