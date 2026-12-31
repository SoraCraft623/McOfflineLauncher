using System;
using PixelSandbox2D.Core;

namespace PixelSandbox2D.Entities
{
    /// <summary>
    /// 生存模式玩家实体状态（位置、物理、生命值、饥饿值、受击无敌与攻击冷却）。
    /// </summary>
    internal sealed class PlayerState
    {
        public const double DefaultWidth = 0.72;
        public const double DefaultHeight = 1.75;
        public const int DefaultMaxHealth = 100;
        public const int DefaultMaxHunger = 100;

        public double X { get; set; }
        public double Y { get; set; }
        public double VelocityX { get; set; }
        public double VelocityY { get; set; }
        public double Width { get; private set; }
        public double Height { get; private set; }

        public bool IsOnGround { get; set; }
        public int FacingDirection { get; set; }
        public double WalkPhase { get; set; }
        public double SwingPhase { get; set; }
        public bool IsSwinging { get; set; }

        public double CoyoteTimer { get; set; }
        public double JumpBufferTimer { get; set; }
        public double AutoJumpCooldown { get; set; }
        public double FallStartY { get; set; }

        public int MaxHealth { get; private set; }
        public int Health { get; private set; }
        public int MaxHunger { get; private set; }
        public int Hunger { get; private set; }

        public double DamageFlashTimer { get; set; }
        public double InvulnerableTimer { get; set; }
        public double AttackCooldown { get; set; }
        public double TimeSinceLastDamage { get; set; }
        public double RegenAccumulator { get; set; }
        public double HungerDrainAccumulator { get; set; }
        public double StarveDamageAccumulator { get; set; }

        public bool IsDead
        {
            get { return Health <= 0; }
        }

        public double CenterX
        {
            get { return X + Width * 0.5; }
        }

        public double CenterY
        {
            get { return Y + Height * 0.5; }
        }

        public double EyeY
        {
            get { return Y + Height * 0.28; }
        }

        public PlayerState()
        {
            Width = DefaultWidth;
            Height = DefaultHeight;
            MaxHealth = DefaultMaxHealth;
            Health = DefaultMaxHealth;
            MaxHunger = DefaultMaxHunger;
            Hunger = DefaultMaxHunger;
            FacingDirection = 1;
        }

        public void ResetAt(double spawnX, double spawnY)
        {
            X = spawnX;
            Y = spawnY;
            VelocityX = 0.0;
            VelocityY = 0.0;
            IsOnGround = false;
            FacingDirection = 1;
            WalkPhase = 0.0;
            SwingPhase = 0.0;
            IsSwinging = false;
            CoyoteTimer = 0.0;
            JumpBufferTimer = 0.0;
            AutoJumpCooldown = 0.0;
            FallStartY = spawnY;
            Health = MaxHealth;
            Hunger = MaxHunger;
            DamageFlashTimer = 0.0;
            InvulnerableTimer = 0.0;
            AttackCooldown = 0.0;
            TimeSinceLastDamage = 0.0;
            RegenAccumulator = 0.0;
            HungerDrainAccumulator = 0.0;
            StarveDamageAccumulator = 0.0;
        }

        public void SetHealth(int value)
        {
            Health = ClampInt(value, 0, MaxHealth);
        }

        public void SetHunger(int value)
        {
            Hunger = ClampInt(value, 0, MaxHunger);
        }

        public int ApplyDamage(int amount, bool respectInvulnerability)
        {
            if (amount <= 0 || IsDead)
            {
                return 0;
            }

            if (respectInvulnerability && InvulnerableTimer > 0.0)
            {
                return 0;
            }

            int actual = Math.Min(Health, amount);
            Health -= actual;
            DamageFlashTimer = 0.35;
            if (respectInvulnerability)
            {
                InvulnerableTimer = 0.55;
            }
            TimeSinceLastDamage = 0.0;
            RegenAccumulator = 0.0;
            return actual;
        }

        public void Heal(int amount)
        {
            if (amount <= 0 || IsDead)
            {
                return;
            }

            Health = Math.Min(MaxHealth, Health + amount);
        }

        public void EatFood(ItemDefinition food)
        {
            if (food == null || IsDead)
            {
                return;
            }

            Hunger = Math.Min(MaxHunger, Hunger + food.RestoreHunger);
            Health = Math.Min(MaxHealth, Health + food.RestoreHealth);
        }

        public void AddExertion(double amount)
        {
            if (amount <= 0.0 || IsDead)
            {
                return;
            }

            HungerDrainAccumulator += amount;
            while (HungerDrainAccumulator >= 1.0 && Hunger > 0)
            {
                HungerDrainAccumulator -= 1.0;
                Hunger--;
            }
        }

        public bool IntersectsTile(int tileX, int tileY)
        {
            const double margin = 0.001;
            double left = X + margin;
            double right = X + Width - margin;
            double top = Y + margin;
            double bottom = Y + Height - margin;

            return right > tileX
                && left < tileX + 1.0
                && bottom > tileY
                && top < tileY + 1.0;
        }

        public bool IntersectsBox(double ox, double oy, double ow, double oh)
        {
            return (X + Width) > ox
                && X < (ox + ow)
                && (Y + Height) > oy
                && Y < (oy + oh);
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
