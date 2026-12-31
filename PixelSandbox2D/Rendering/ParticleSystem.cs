using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace PixelSandbox2D.Rendering
{
    /// <summary>
    /// 轻量级方块碎屑与受击粒子（全代码绘制，无任何贴图资源）。
    /// </summary>
    internal sealed class Particle
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Vx { get; set; }
        public double Vy { get; set; }
        public double Size { get; set; }
        public double Life { get; set; }
        public double MaxLife { get; set; }
        public Color Color { get; set; }
    }

    internal sealed class ParticleSystem
    {
        private const int MaxParticles = 160;
        private readonly List<Particle> _particles = new List<Particle>(MaxParticles);
        private readonly Random _rng = new Random(1337);

        public IList<Particle> ActiveParticles
        {
            get { return _particles; }
        }

        public void Clear()
        {
            _particles.Clear();
        }

        public void EmitBlockBurst(double tileX, double tileY, Color primary, Color secondary, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (_particles.Count >= MaxParticles)
                {
                    _particles.RemoveAt(0);
                }

                double angle = _rng.NextDouble() * Math.PI * 2.0;
                double speed = 1.2 + _rng.NextDouble() * 3.8;
                double maxLife = 0.25 + _rng.NextDouble() * 0.35;

                _particles.Add(new Particle
                {
                    X = tileX + 0.2 + _rng.NextDouble() * 0.6,
                    Y = tileY + 0.2 + _rng.NextDouble() * 0.6,
                    Vx = Math.Cos(angle) * speed,
                    Vy = Math.Sin(angle) * speed - 2.4,
                    Size = 0.10 + _rng.NextDouble() * 0.12,
                    Life = maxLife,
                    MaxLife = maxLife,
                    Color = (i % 2 == 0) ? primary : secondary
                });
            }
        }

        public void Update(double dt)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                Particle p = _particles[i];
                p.Life -= dt;
                if (p.Life <= 0.0)
                {
                    _particles.RemoveAt(i);
                    continue;
                }

                p.Vy += 18.0 * dt;
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
            }
        }
    }
}
