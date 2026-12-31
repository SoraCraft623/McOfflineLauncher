using System;
using PixelSandbox2D.Core;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Entities
{
    /// <summary>
    /// 玩家移动、重力、跳跃、AABB 碰撞、左右空气墙防越界、饥饿代谢、仙人掌伤害与跌落伤害物理系统。
    /// </summary>
    internal sealed class PlayerPhysics
    {
        private const double MoveSpeed = 6.6;
        private const double GroundAccel = 48.0;
        private const double AirAccel = 28.0;
        private const double GroundFriction = 44.0;
        private const double AirDrag = 8.0;

        private const double Gravity = 28.5;
        private const double MaxFallSpeed = 22.0;
        private const double JumpVelocity = -10.5;
        private const double AutoJumpVelocity = -9.4;
        private const double AutoJumpCooldownDuration = 0.16;
        private const double CoyoteDuration = 0.10;
        private const double JumpBufferDuration = 0.10;

        private const double SafeFallTiles = 4.5;
        private const double FallDamagePerTile = 9.0;
        private const double RegenDelaySeconds = 5.0;
        private const double RegenIntervalSeconds = 1.4;

        private const double CollisionEpsilon = 0.0005;
        private const double BoundaryMargin = 0.005;

        public bool AutoJumpEnabled { get; set; }

        public PlayerPhysics()
        {
            AutoJumpEnabled = true;
        }

        public int Update(PlayerState player, WorldMap map, GameInputState input, double dt, out string damageReason)
        {
            damageReason = null;
            if (player.IsDead || map == null)
            {
                return 0;
            }

            if (player.AutoJumpCooldown > 0.0)
            {
                player.AutoJumpCooldown = Math.Max(0.0, player.AutoJumpCooldown - dt);
            }

            if (player.DamageFlashTimer > 0.0)
            {
                player.DamageFlashTimer = Math.Max(0.0, player.DamageFlashTimer - dt);
            }

            if (player.InvulnerableTimer > 0.0)
            {
                player.InvulnerableTimer = Math.Max(0.0, player.InvulnerableTimer - dt);
            }

            if (player.AttackCooldown > 0.0)
            {
                player.AttackCooldown = Math.Max(0.0, player.AttackCooldown - dt);
            }

            player.TimeSinceLastDamage += dt;
            int survivalDamage = UpdateSurvivalMetabolism(player, dt, out damageReason);

            // 1. 水平输入与加减速
            int moveDir = 0;
            if (input.MoveLeft)
            {
                moveDir -= 1;
            }

            if (input.MoveRight)
            {
                moveDir += 1;
            }

            if (moveDir != 0)
            {
                player.FacingDirection = moveDir;
                double accel = player.IsOnGround ? GroundAccel : AirAccel;
                player.VelocityX = MoveTowards(player.VelocityX, moveDir * MoveSpeed, accel * dt);
                player.AddExertion(dt * 0.22);
            }
            else
            {
                double decel = player.IsOnGround ? GroundFriction : AirDrag;
                player.VelocityX = MoveTowards(player.VelocityX, 0.0, decel * dt);
                player.AddExertion(dt * 0.04);
            }

            // 2. 梯子攀爬优先处理（不挡水平走路、按 W/空格 向上攀爬、按 Shift 悬停、免摔伤）
            bool onLadder = IsTouchingLadder(player, map);
            if (onLadder)
            {
                player.FallStartY = player.Y;
                player.CoyoteTimer = CoyoteDuration;
                if (input.JumpHeld)
                {
                    player.VelocityY = -5.2;
                    player.IsOnGround = false;
                }
                else if (input.ShiftHeld)
                {
                    player.VelocityY = 0.0;
                }
                else
                {
                    player.VelocityY = Math.Min(2.4, player.VelocityY + Gravity * 0.25 * dt);
                }
            }
            else
            {
                // 土狼时间与跳跃输入缓冲
                if (player.IsOnGround)
                {
                    player.CoyoteTimer = CoyoteDuration;
                }
                else
                {
                    player.CoyoteTimer = Math.Max(0.0, player.CoyoteTimer - dt);
                }

                if (input.JumpJustPressed)
                {
                    player.JumpBufferTimer = JumpBufferDuration;
                }
                else
                {
                    player.JumpBufferTimer = Math.Max(0.0, player.JumpBufferTimer - dt);
                }

                if (player.JumpBufferTimer > 0.0 && player.CoyoteTimer > 0.0)
                {
                    player.VelocityY = JumpVelocity;
                    player.IsOnGround = false;
                    player.CoyoteTimer = 0.0;
                    player.JumpBufferTimer = 0.0;
                    player.FallStartY = player.Y;
                    player.AddExertion(0.35);
                }
                else if (AutoJumpEnabled && moveDir != 0 && player.IsOnGround && player.AutoJumpCooldown <= 0.0)
                {
                    if (ShouldAutoJumpStep(player, map, moveDir))
                    {
                        player.VelocityY = AutoJumpVelocity;
                        player.IsOnGround = false;
                        player.CoyoteTimer = 0.0;
                        player.AutoJumpCooldown = AutoJumpCooldownDuration;
                        player.FallStartY = player.Y;
                        player.AddExertion(0.20);
                    }
                }

                if (!input.JumpHeld && player.VelocityY < -4.5 && player.AutoJumpCooldown <= 0.0)
                {
                    player.VelocityY += Gravity * 1.2 * dt;
                }

                // 3. 重力加速度
                player.VelocityY = Math.Min(MaxFallSpeed, player.VelocityY + Gravity * dt);

                if (player.IsOnGround || player.VelocityY <= 0.0)
                {
                    player.FallStartY = player.Y;
                }
            }

            // 4. 分离轴 AABB 碰撞 + 严格空气墙边界约束
            ResolveHorizontal(player, map, dt);
            int fallDamage = ResolveVertical(player, map, dt);
            EnforceWorldAirWalls(player, map);
            if (fallDamage > 0)
            {
                damageReason = "跌落受伤";
            }

            // 5. 仙人掌接触伤害检测
            int cactusDamage = CheckHazardContact(player, map);
            if (cactusDamage > 0)
            {
                damageReason = "被仙人掌扎伤";
            }

            // 6. 行走动画相位
            if (player.IsOnGround && Math.Abs(player.VelocityX) > 0.25)
            {
                player.WalkPhase += Math.Abs(player.VelocityX) * dt * 2.1;
            }
            else
            {
                player.WalkPhase = 0.0;
            }

            return survivalDamage + fallDamage + cactusDamage;
        }

        private static void EnforceWorldAirWalls(PlayerState player, WorldMap map)
        {
            double minX = BoundaryMargin;
            double maxX = Math.Max(minX, map.Width - player.Width - BoundaryMargin);
            if (player.X < minX)
            {
                player.X = minX;
                if (player.VelocityX < 0.0) player.VelocityX = 0.0;
            }
            else if (player.X > maxX)
            {
                player.X = maxX;
                if (player.VelocityX > 0.0) player.VelocityX = 0.0;
            }

            double minY = BoundaryMargin;
            double maxY = Math.Max(minY, map.Height - 1.0 - player.Height - BoundaryMargin);
            if (player.Y < minY)
            {
                player.Y = minY;
                if (player.VelocityY < 0.0) player.VelocityY = 0.0;
            }
            else if (player.Y > maxY)
            {
                player.Y = maxY;
                if (player.VelocityY > 0.0) player.VelocityY = 0.0;
                player.IsOnGround = true;
            }
        }

        private static int UpdateSurvivalMetabolism(PlayerState player, double dt, out string reason)
        {
            reason = null;

            if (player.Hunger <= 0)
            {
                player.StarveDamageAccumulator += dt;
                if (player.StarveDamageAccumulator >= 3.0)
                {
                    player.StarveDamageAccumulator -= 3.0;
                    reason = "饥饿扣血";
                    return player.ApplyDamage(4, false);
                }
                return 0;
            }

            player.StarveDamageAccumulator = 0.0;

            if (player.Health < player.MaxHealth && player.Hunger >= 65 && player.TimeSinceLastDamage >= RegenDelaySeconds)
            {
                player.RegenAccumulator += dt;
                while (player.RegenAccumulator >= RegenIntervalSeconds && player.Health < player.MaxHealth)
                {
                    player.RegenAccumulator -= RegenIntervalSeconds;
                    player.Heal(2);
                    player.AddExertion(0.45);
                }
            }

            return 0;
        }

        private static int CheckHazardContact(PlayerState player, WorldMap map)
        {
            int left = ClampInt((int)Math.Floor(player.X - 0.08), 0, map.Width - 1);
            int right = ClampInt((int)Math.Floor(player.X + player.Width + 0.08), 0, map.Width - 1);
            int top = ClampInt((int)Math.Floor(player.Y), 0, map.Height - 1);
            int bottom = ClampInt((int)Math.Floor(player.Y + player.Height), 0, map.Height - 1);

            for (int x = left; x <= right; x++)
            {
                for (int y = top; y <= bottom; y++)
                {
                    if (BlockRegistry.Get(map.GetBlock(x, y)).DealsContactDamage)
                    {
                        int dmg = player.ApplyDamage(6, true);
                        if (dmg > 0)
                        {
                            player.VelocityY = -4.5;
                            player.VelocityX = (player.CenterX < x + 0.5) ? -4.0 : 4.0;
                        }
                        return dmg;
                    }
                }
            }

            return 0;
        }

        private static void ResolveHorizontal(PlayerState player, WorldMap map, double dt)
        {
            double minX = BoundaryMargin;
            double maxX = Math.Max(minX, map.Width - player.Width - BoundaryMargin);
            double nextX = player.X + player.VelocityX * dt;

            if (nextX < minX)
            {
                nextX = minX;
                player.VelocityX = 0.0;
            }
            else if (nextX > maxX)
            {
                nextX = maxX;
                player.VelocityX = 0.0;
            }

            player.X = nextX;

            int topTile = ClampInt((int)Math.Floor(player.Y + CollisionEpsilon), 0, map.Height - 1);
            int bottomTile = ClampInt((int)Math.Floor(player.Y + player.Height - CollisionEpsilon), 0, map.Height - 1);

            if (player.VelocityX > 0.0)
            {
                int rightTile = (int)Math.Floor(player.X + player.Width - CollisionEpsilon);
                for (int ty = topTile; ty <= bottomTile; ty++)
                {
                    if (map.IsSolid(rightTile, ty))
                    {
                        player.X = rightTile - player.Width - CollisionEpsilon;
                        player.VelocityX = 0.0;
                        break;
                    }
                }
            }
            else if (player.VelocityX < 0.0)
            {
                int leftTile = (int)Math.Floor(player.X + CollisionEpsilon);
                for (int ty = topTile; ty <= bottomTile; ty++)
                {
                    if (map.IsSolid(leftTile, ty))
                    {
                        player.X = leftTile + 1.0 + CollisionEpsilon;
                        player.VelocityX = 0.0;
                        break;
                    }
                }
            }
        }

        private static int ResolveVertical(PlayerState player, WorldMap map, double dt)
        {
            bool wasOnGround = player.IsOnGround;
            double minY = BoundaryMargin;
            double maxY = Math.Max(minY, map.Height - 1.0 - player.Height - BoundaryMargin);
            double nextY = player.Y + player.VelocityY * dt;

            if (nextY < minY)
            {
                nextY = minY;
                if (player.VelocityY < 0.0)
                {
                    player.VelocityY = 0.0;
                }
            }
            else if (nextY > maxY)
            {
                nextY = maxY;
            }

            player.Y = nextY;
            player.IsOnGround = false;

            int leftTile = ClampInt((int)Math.Floor(player.X + CollisionEpsilon), 0, map.Width - 1);
            int rightTile = ClampInt((int)Math.Floor(player.X + player.Width - CollisionEpsilon), 0, map.Width - 1);
            int damageTaken = 0;

            if (player.VelocityY >= 0.0)
            {
                int bottomTile = (int)Math.Floor(player.Y + player.Height - CollisionEpsilon);
                for (int tx = leftTile; tx <= rightTile; tx++)
                {
                    if (map.IsSolid(tx, bottomTile))
                    {
                        double landedY = bottomTile - player.Height - CollisionEpsilon;
                        if (!wasOnGround)
                        {
                            double fallDistance = landedY - player.FallStartY;
                            if (fallDistance > SafeFallTiles)
                            {
                                int fallDamage = (int)Math.Round((fallDistance - SafeFallTiles) * FallDamagePerTile);
                                damageTaken = player.ApplyDamage(fallDamage, false);
                            }
                        }

                        player.Y = landedY;
                        player.VelocityY = 0.0;
                        player.IsOnGround = true;
                        player.FallStartY = player.Y;
                        break;
                    }
                }
            }
            else
            {
                int topTile = (int)Math.Floor(player.Y + CollisionEpsilon);
                for (int tx = leftTile; tx <= rightTile; tx++)
                {
                    if (map.IsSolid(tx, topTile))
                    {
                        player.Y = topTile + 1.0 + CollisionEpsilon;
                        player.VelocityY = 0.0;
                        break;
                    }
                }
            }

            return damageTaken;
        }

        private static bool IsTouchingLadder(PlayerState player, WorldMap map)
        {
            int minX = (int)Math.Floor(player.X + 0.08);
            int maxX = (int)Math.Floor(player.X + player.Width - 0.08);
            int minY = (int)Math.Floor(player.Y + 0.05);
            int maxY = (int)Math.Floor(player.Y + player.Height - 0.05);

            for (int ty = minY; ty <= maxY; ty++)
            {
                for (int tx = minX; tx <= maxX; tx++)
                {
                    if (map.GetBlock(tx, ty) == BlockType.Ladder)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool ShouldAutoJumpStep(PlayerState player, WorldMap map, int moveDir)
        {
            int frontTileX = (moveDir > 0)
                ? (int)Math.Floor(player.X + player.Width + 0.16)
                : (int)Math.Floor(player.X - 0.16);

            if (frontTileX < 0 || frontTileX >= map.Width)
            {
                return false;
            }

            int footY = ClampInt((int)Math.Floor(player.Y + player.Height - 0.05), 0, map.Height - 1);
            BlockType frontBlock = map.GetBlock(frontTileX, footY);

            if (!BlockRegistry.IsSolid(frontBlock)
                || BlockRegistry.Get(frontBlock).DealsContactDamage
                || BlockRegistry.IsDoor(frontBlock))
            {
                return false;
            }

            if (map.IsSolid(frontTileX, footY - 1) || map.IsSolid(frontTileX, footY - 2))
            {
                return false;
            }

            int curLeft = ClampInt((int)Math.Floor(player.X + CollisionEpsilon), 0, map.Width - 1);
            int curRight = ClampInt((int)Math.Floor(player.X + player.Width - CollisionEpsilon), 0, map.Width - 1);
            for (int tx = curLeft; tx <= curRight; tx++)
            {
                if (map.IsSolid(tx, footY - 2))
                {
                    return false;
                }
            }

            return true;
        }

        private static double MoveTowards(double current, double target, double maxDelta)
        {
            if (Math.Abs(target - current) <= maxDelta)
            {
                return target;
            }

            return current + Math.Sign(target - current) * maxDelta;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
