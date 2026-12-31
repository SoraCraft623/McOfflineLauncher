using System;
using System.Collections.Generic;

namespace PixelSandbox2D.Entities
{
    internal enum MobType : byte
    {
        Sheep = 0,
        Pig = 1,
        Zombie = 2,
        Slime = 3,
        Skeleton = 4,
        Chicken = 5,
        Spider = 6
    }

    internal sealed class MobEntity
    {
        public MobType Type { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Vx { get; set; }
        public double Vy { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        public int MaxHealth { get; set; }
        public int Health { get; set; }
        public int Facing { get; set; }
        public bool IsOnGround { get; set; }

        public double WalkPhase { get; set; }
        public double AiTimer { get; set; }
        public int WanderDir { get; set; }
        public double FleeTimer { get; set; }
        public double AttackCooldown { get; set; }
        public double DamageFlashTimer { get; set; }
        public double BurnTickTimer { get; set; }

        // A* 寻路运行态
        public List<PathNode> ActivePath { get; set; }
        public int PathIndex { get; set; }
        public double RepathTimer { get; set; }
        public double StuckTimer { get; set; }
        public double LastCheckX { get; set; }

        public int HeightTiles
        {
            get { return Height > 1.05 ? 2 : 1; }
        }

        public bool IsHostile
        {
            get { return Type == MobType.Zombie || Type == MobType.Slime || Type == MobType.Skeleton || Type == MobType.Spider; }
        }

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

        public static MobEntity Create(MobType type, double x, double y)
        {
            MobEntity mob = new MobEntity();
            mob.Type = type;
            mob.X = x;
            mob.Y = y;
            mob.Facing = 1;
            mob.AiTimer = 1.0;

            switch (type)
            {
                case MobType.Sheep:
                    mob.Width = 0.96;
                    mob.Height = 0.88;
                    mob.MaxHealth = 24;
                    break;
                case MobType.Pig:
                    mob.Width = 0.90;
                    mob.Height = 0.78;
                    mob.MaxHealth = 20;
                    break;
                case MobType.Zombie:
                    mob.Width = 0.72;
                    mob.Height = 1.72;
                    mob.MaxHealth = 44;
                    break;
                case MobType.Slime:
                    mob.Width = 0.88;
                    mob.Height = 0.82;
                    mob.MaxHealth = 28;
                    break;
                case MobType.Skeleton:
                    mob.Width = 0.70;
                    mob.Height = 1.74;
                    mob.MaxHealth = 36;
                    break;
                case MobType.Chicken:
                    mob.Width = 0.62;
                    mob.Height = 0.64;
                    mob.MaxHealth = 14;
                    break;
                case MobType.Spider:
                    mob.Width = 1.15;
                    mob.Height = 0.78;
                    mob.MaxHealth = 34;
                    break;
            }

            mob.Health = mob.MaxHealth;
            return mob;
        }

        public string GetDisplayName()
        {
            switch (Type)
            {
                case MobType.Sheep: return "绵羊";
                case MobType.Pig: return "小猪";
                case MobType.Zombie: return "僵尸";
                case MobType.Slime: return "史莱姆";
                case MobType.Skeleton: return "骷髅";
                case MobType.Chicken: return "小鸡";
                case MobType.Spider: return "蜘蛛";
                default: return "生物";
            }
        }

        public bool ContainsPoint(double worldX, double worldY, double pad)
        {
            return worldX >= (X - pad)
                && worldX <= (X + Width + pad)
                && worldY >= (Y - pad)
                && worldY <= (Y + Height + pad);
        }

        public bool IntersectsPlayer(PlayerState player)
        {
            return player.IntersectsBox(X, Y, Width, Height);
        }
    }

    internal sealed class ProjectileEntity
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Vx { get; set; }
        public double Vy { get; set; }
        public double Life { get; set; }
        public int Damage { get; set; }
        public bool FromHostile { get; set; }
    }
}
