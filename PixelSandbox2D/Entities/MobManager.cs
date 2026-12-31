using System;
using System.Collections.Generic;
using System.Windows.Media;
using PixelSandbox2D.Core;
using PixelSandbox2D.Rendering;
using PixelSandbox2D.World;

namespace PixelSandbox2D.Entities
{
    /// <summary>
    /// 动物与怪物生成、A* 寻路、远程箭矢、日光灼烧、防越界空气墙与掉落系统。
    /// </summary>
    internal sealed class MobManager
    {
        private const int MaxPassiveAnimals = 12;
        private const int MaxHostileMobs = 10;
        private const double MobGravity = 26.0;
        private const double CollisionEps = 0.001;
        private const double BoundaryMargin = 0.05;

        private readonly List<MobEntity> _mobs = new List<MobEntity>();
        private readonly List<ProjectileEntity> _projectiles = new List<ProjectileEntity>();
        private readonly Random _rng = new Random();
        private double _spawnTimer;

        public IList<MobEntity> Mobs
        {
            get { return _mobs; }
        }

        public IList<ProjectileEntity> Projectiles
        {
            get { return _projectiles; }
        }

        public void Clear()
        {
            _mobs.Clear();
            _projectiles.Clear();
            _spawnTimer = 0.0;
        }

        public void SpawnInitialWildlife(WorldMap map, PlayerState player)
        {
            Clear();

            int centerX = (int)Math.Floor(player.CenterX);
            int[] offsets = new int[] { -18, -10, 8, 22, -30, 34, -46, 48 };
            for (int i = 0; i < offsets.Length; i++)
            {
                int col = centerX + offsets[i];
                if (col < 4 || col >= map.Width - 4)
                {
                    continue;
                }

                BiomeType biome = map.GetBiome(col);
                if (biome == BiomeType.Desert)
                {
                    continue;
                }

                int sy = map.GetGroundSurfaceY(col);
                if (sy > 4 && sy < map.Height - 4 && map.GetBlock(col, sy - 1) == BlockType.Air && map.GetBlock(col, sy - 2) == BlockType.Air)
                {
                    int mod = i % 3;
                    MobType type = (mod == 0) ? MobType.Sheep : (mod == 1 ? MobType.Pig : MobType.Chicken);
                    MobEntity mob = MobEntity.Create(type, col + 0.05, sy - 1.0);
                    mob.Y = sy - mob.Height - CollisionEps;
                    _mobs.Add(mob);
                }
            }
        }

        public void SpawnArrow(double x, double y, double vx, double vy, int damage, bool fromHostile)
        {
            _projectiles.Add(new ProjectileEntity
            {
                X = x,
                Y = y,
                Vx = vx,
                Vy = vy,
                Life = 3.2,
                Damage = damage,
                FromHostile = fromHostile
            });
        }

        public int Update(
            WorldMap map,
            PlayerState player,
            InventorySystem playerInventory,
            DayNightCycle dayNight,
            ParticleSystem particles,
            double dt,
            out string damageReason,
            out string combatKillNotice)
        {
            damageReason = null;
            combatKillNotice = null;
            int totalPlayerDamage = 0;

            if (map == null)
            {
                return 0;
            }

            _spawnTimer += dt;
            if (_spawnTimer >= 4.0)
            {
                _spawnTimer = 0.0;
                MaintainPopulation(map, player, dayNight);
            }

            bool isBrightDay = dayNight.GetDaylightFactor() > 0.72;

            for (int i = _mobs.Count - 1; i >= 0; i--)
            {
                MobEntity mob = _mobs[i];

                if (Math.Abs(mob.CenterX - player.CenterX) > 72.0)
                {
                    _mobs.RemoveAt(i);
                    continue;
                }

                if (mob.DamageFlashTimer > 0.0)
                {
                    mob.DamageFlashTimer = Math.Max(0.0, mob.DamageFlashTimer - dt);
                }

                if (mob.AttackCooldown > 0.0)
                {
                    mob.AttackCooldown = Math.Max(0.0, mob.AttackCooldown - dt);
                }

                if (mob.FleeTimer > 0.0)
                {
                    mob.FleeTimer = Math.Max(0.0, mob.FleeTimer - dt);
                }

                if (isBrightDay && (mob.Type == MobType.Zombie || mob.Type == MobType.Skeleton))
                {
                    int col = ClampInt((int)Math.Floor(mob.CenterX), 0, map.Width - 1);
                    int topSolid = map.GetTopSolidY(col);
                    if (mob.Y <= topSolid + 1.0)
                    {
                        mob.BurnTickTimer += dt;
                        if (mob.BurnTickTimer >= 1.2)
                        {
                            mob.BurnTickTimer = 0.0;
                            mob.Health -= 6;
                            mob.DamageFlashTimer = 0.25;
                            particles.EmitBlockBurst(mob.X, mob.Y, Color.FromRgb(255, 146, 36), Color.FromRgb(255, 224, 88), 5);
                            if (mob.IsDead)
                            {
                                _mobs.RemoveAt(i);
                                continue;
                            }
                        }
                    }
                }

                UpdateMobAi(mob, map, player, dt);
                MoveMobWithCollision(mob, map, dt);

                if (mob.IsHostile && !player.IsDead && mob.AttackCooldown <= 0.0 && mob.IntersectsPlayer(player))
                {
                    int rawDmg = (mob.Type == MobType.Zombie) ? 12 : (mob.Type == MobType.Slime ? 9 : 8);
                    int actual = player.ApplyDamage(rawDmg, true);
                    if (actual > 0)
                    {
                        mob.AttackCooldown = 1.05;
                        totalPlayerDamage += actual;
                        damageReason = string.Format("受到{0}攻击", mob.GetDisplayName());
                        double pushDir = (player.CenterX >= mob.CenterX) ? 1.0 : -1.0;
                        player.VelocityX = pushDir * 6.2;
                        player.VelocityY = -4.2;
                    }
                }
            }

            for (int i = _projectiles.Count - 1; i >= 0; i--)
            {
                ProjectileEntity p = _projectiles[i];
                p.Life -= dt;
                if (p.Life <= 0.0)
                {
                    _projectiles.RemoveAt(i);
                    continue;
                }

                p.Vy += 9.5 * dt;
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;

                int tx = (int)Math.Floor(p.X);
                int ty = (int)Math.Floor(p.Y);
                if (!map.IsInBounds(tx, ty) || map.IsSolid(tx, ty))
                {
                    particles.EmitBlockBurst(p.X - 0.3, p.Y - 0.3, Color.FromRgb(220, 224, 232), Color.FromRgb(140, 110, 74), 3);
                    _projectiles.RemoveAt(i);
                    continue;
                }

                if (p.FromHostile && !player.IsDead && player.IntersectsBox(p.X - 0.12, p.Y - 0.12, 0.24, 0.24))
                {
                    int actual = player.ApplyDamage(p.Damage, true);
                    if (actual > 0)
                    {
                        totalPlayerDamage += actual;
                        damageReason = "被骷髅箭矢击中";
                        player.VelocityX = Math.Sign(p.Vx) * 5.0;
                        player.VelocityY = -3.4;
                    }
                    _projectiles.RemoveAt(i);
                }
                else if (!p.FromHostile)
                {
                    bool hitMob = false;
                    for (int mIdx = _mobs.Count - 1; mIdx >= 0; mIdx--)
                    {
                        MobEntity target = _mobs[mIdx];
                        if (target.ContainsPoint(p.X, p.Y, 0.15))
                        {
                            target.Health -= p.Damage;
                            target.DamageFlashTimer = 0.28;
                            target.Vx = Math.Sign(p.Vx) * 5.8;
                            target.Vy = -3.8;
                            particles.EmitBlockBurst(target.X, target.Y + target.Height * 0.4, Color.FromRgb(235, 62, 62), Color.FromRgb(255, 200, 180), 7);
                            if (target.IsDead)
                            {
                                string loot = (playerInventory != null) ? GrantMobLoot(target, playerInventory) : string.Empty;
                                combatKillNotice = string.Format("箭矢击杀{0}！获得 {1}", target.GetDisplayName(), loot);
                                _mobs.RemoveAt(mIdx);
                            }
                            hitMob = true;
                            break;
                        }
                    }
                    if (hitMob)
                    {
                        _projectiles.RemoveAt(i);
                    }
                }
            }

            return totalPlayerDamage;
        }

        public bool TryPlayerAttack(
            double cursorWorldX,
            double cursorWorldY,
            PlayerState player,
            InventorySystem inventory,
            ParticleSystem particles,
            out string statusText)
        {
            statusText = null;
            if (player.AttackCooldown > 0.0 || player.IsDead)
            {
                return false;
            }

            const double meleeReach = 3.4;
            MobEntity bestTarget = null;
            double bestCursorDist = 1.15;

            for (int i = 0; i < _mobs.Count; i++)
            {
                MobEntity mob = _mobs[i];
                double distToPlayer = Math.Sqrt(Math.Pow(mob.CenterX - player.CenterX, 2) + Math.Pow(mob.CenterY - player.CenterY, 2));
                if (distToPlayer > meleeReach)
                {
                    continue;
                }

                if (mob.ContainsPoint(cursorWorldX, cursorWorldY, 0.55))
                {
                    double cDist = Math.Sqrt(Math.Pow(mob.CenterX - cursorWorldX, 2) + Math.Pow(mob.CenterY - cursorWorldY, 2));
                    if (cDist < bestCursorDist)
                    {
                        bestCursorDist = cDist;
                        bestTarget = mob;
                    }
                }
            }

            if (bestTarget == null)
            {
                return false;
            }

            ItemDefinition held = ItemRegistry.Get(inventory.SelectedSlot.ItemType);
            int damage = Math.Max(4, held.AttackDamage);

            bestTarget.Health -= damage;
            bestTarget.DamageFlashTimer = 0.28;
            double knockDir = (bestTarget.CenterX >= player.CenterX) ? 1.0 : -1.0;
            bestTarget.Vx = knockDir * 6.5;
            bestTarget.Vy = -4.6;

            if (!bestTarget.IsHostile)
            {
                bestTarget.FleeTimer = 3.2;
                bestTarget.WanderDir = (int)knockDir;
            }

            player.AttackCooldown = 0.34;
            player.IsSwinging = true;
            player.SwingPhase = 1.2;
            player.FacingDirection = (bestTarget.CenterX >= player.CenterX) ? 1 : -1;
            player.AddExertion(0.4);

            bool toolBroke = inventory.DamageSelectedTool(1);

            particles.EmitBlockBurst(
                bestTarget.X,
                bestTarget.Y + bestTarget.Height * 0.4,
                Color.FromRgb(235, 62, 62),
                Color.FromRgb(255, 192, 192),
                7);

            if (bestTarget.IsDead)
            {
                string dropSummary = GrantMobLoot(bestTarget, inventory);
                _mobs.Remove(bestTarget);
                statusText = string.Format("击败{0}，获得 {1}", bestTarget.GetDisplayName(), dropSummary);
                if (toolBroke)
                {
                    statusText += "（工具已损坏）";
                }
            }
            else if (toolBroke)
            {
                statusText = "手持工具耐久耗尽已损坏";
            }

            return true;
        }

        private string GrantMobLoot(MobEntity mob, InventorySystem inventory)
        {
            switch (mob.Type)
            {
                case MobType.Sheep:
                case MobType.Pig:
                {
                    int cnt = _rng.Next(1, 3);
                    inventory.AddItem(ItemType.RawMeat, cnt);
                    return string.Format("生肉 ×{0}", cnt);
                }
                case MobType.Chicken:
                {
                    int feathers = _rng.Next(1, 3);
                    inventory.AddItem(ItemType.Feather, feathers);
                    inventory.AddItem(ItemType.RawMeat, 1);
                    return string.Format("羽毛 ×{0} + 生肉 ×1", feathers);
                }
                case MobType.Slime:
                {
                    int balls = _rng.Next(1, 3);
                    inventory.AddItem(ItemType.Slimeball, balls);
                    return string.Format("粘液球 ×{0}", balls);
                }
                case MobType.Spider:
                {
                    int strings = _rng.Next(1, 3);
                    inventory.AddItem(ItemType.String, strings);
                    return string.Format("线 ×{0}", strings);
                }
                case MobType.Skeleton:
                {
                    int arrows = _rng.Next(2, 5);
                    inventory.AddItem(ItemType.Arrow, arrows);
                    inventory.AddItem(ItemType.Stick, 1);
                    return string.Format("箭 ×{0} + 木棍 ×1", arrows);
                }
                case MobType.Zombie:
                default:
                {
                    ItemType drop = (_rng.NextDouble() < 0.35) ? ItemType.RawIron : ItemType.Coal;
                    int cnt = _rng.Next(1, 3);
                    inventory.AddItem(drop, cnt);
                    return string.Format("{0} ×{1}", ItemRegistry.Get(drop).DisplayName, cnt);
                }
            }
        }

        private void UpdateMobAi(MobEntity mob, WorldMap map, PlayerState player, double dt)
        {
            double dx = player.CenterX - mob.CenterX;
            double dy = player.CenterY - mob.CenterY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            int mobTileX = ClampInt((int)Math.Floor(mob.CenterX), 1, map.Width - 2);
            int mobFootY = ClampInt((int)Math.Floor(mob.Y + mob.Height - 0.05), 1, map.Height - 2);

            if (mob.RepathTimer > 0.0)
            {
                mob.RepathTimer = Math.Max(0.0, mob.RepathTimer - dt);
            }

            if (!mob.IsHostile)
            {
                if (mob.FleeTimer > 0.0)
                {
                    int fleeDir = (dx >= 0.0) ? -1 : 1;
                    if (!MobPathfinder.IsSafeStepDirection(map, mobTileX, mobFootY, fleeDir, mob.HeightTiles, 2))
                    {
                        fleeDir = -fleeDir;
                    }
                    mob.Facing = fleeDir;
                    mob.Vx = fleeDir * 3.8;
                    TryHopOverObstacle(mob, map, fleeDir, -7.8);
                }
                else
                {
                    mob.AiTimer -= dt;
                    if (mob.AiTimer <= 0.0)
                    {
                        mob.AiTimer = 1.6 + _rng.NextDouble() * 2.6;
                        int roll = _rng.Next(0, 3);
                        mob.WanderDir = (roll == 0) ? 0 : (roll == 1 ? -1 : 1);
                    }

                    if (mob.WanderDir != 0)
                    {
                        if (!MobPathfinder.IsSafeStepDirection(map, mobTileX, mobFootY, mob.WanderDir, mob.HeightTiles, 2))
                        {
                            mob.WanderDir = -mob.WanderDir;
                            mob.Vx = 0.0;
                        }
                        else
                        {
                            mob.Facing = mob.WanderDir;
                            mob.Vx = mob.WanderDir * 1.6;
                            TryHopOverObstacle(mob, map, mob.WanderDir, -7.2);
                        }
                    }
                    else
                    {
                        mob.Vx *= 0.80;
                    }
                }
            }
            else if (mob.Type == MobType.Zombie || mob.Type == MobType.Spider)
            {
                double chaseSpeed = (mob.Type == MobType.Spider) ? 3.8 : 3.1;
                if (!player.IsDead && dist < 18.0)
                {
                    UpdateHostilePath(mob, map, player, dt);
                    if (!FollowActivePath(mob, map, chaseSpeed, -9.4, dt))
                    {
                        if (dist < 2.2)
                        {
                            int dir = (dx >= 0.0) ? 1 : -1;
                            mob.Facing = dir;
                            mob.Vx = dir * chaseSpeed;
                        }
                        else
                        {
                            mob.Vx *= 0.80;
                        }
                    }
                }
                else
                {
                    mob.ActivePath = null;
                    WanderSlow(mob, map, dt, 1.4);
                }
            }
            else if (mob.Type == MobType.Slime)
            {
                mob.AiTimer -= dt;
                if (mob.IsOnGround && mob.AiTimer <= 0.0)
                {
                    mob.AiTimer = 0.72 + _rng.NextDouble() * 0.58;
                    int dir = (_rng.Next(0, 2) == 0 ? -1 : 1);
                    double jumpVy = -7.8;

                    if (!player.IsDead && dist < 16.0)
                    {
                        UpdateHostilePath(mob, map, player, dt);
                        if (mob.ActivePath != null && mob.PathIndex < mob.ActivePath.Count)
                        {
                            PathNode next = mob.ActivePath[mob.PathIndex];
                            dir = (next.X + 0.5 >= mob.CenterX) ? 1 : -1;
                            if (next.RequiresJump || next.Y < mobFootY)
                            {
                                jumpVy = -9.0;
                            }
                        }
                        else
                        {
                            dir = (dx >= 0.0) ? 1 : -1;
                        }
                    }

                    if (!MobPathfinder.IsSafeStepDirection(map, mobTileX, mobFootY, dir, 1, 3))
                    {
                        dir = -dir;
                    }

                    mob.Facing = dir;
                    mob.Vx = dir * 3.7;
                    mob.Vy = jumpVy;
                    mob.IsOnGround = false;
                }
                else if (mob.IsOnGround)
                {
                    mob.Vx *= 0.75;
                }
            }
            else if (mob.Type == MobType.Skeleton)
            {
                if (!player.IsDead && dist < 18.0)
                {
                    int faceDir = (dx >= 0.0) ? 1 : -1;
                    mob.Facing = faceDir;

                    bool hasLos = HasClearLineOfSight(map, mob.CenterX, mob.Y + 0.4, player.CenterX, player.EyeY);
                    if (dist > 8.5 || !hasLos)
                    {
                        UpdateHostilePath(mob, map, player, dt);
                        if (!FollowActivePath(mob, map, 2.5, -9.2, dt))
                        {
                            mob.Vx *= 0.80;
                        }
                    }
                    else if (dist < 4.0)
                    {
                        mob.ActivePath = null;
                        int retreatDir = -faceDir;
                        if (MobPathfinder.IsSafeStepDirection(map, mobTileX, mobFootY, retreatDir, mob.HeightTiles, 2))
                        {
                            mob.Vx = retreatDir * 2.1;
                            TryHopOverObstacle(mob, map, retreatDir, -8.8);
                        }
                        else
                        {
                            mob.Vx *= 0.75;
                        }
                    }
                    else
                    {
                        mob.Vx *= 0.75;
                    }

                    if (mob.AttackCooldown <= 0.0 && dist < 14.0 && hasLos)
                    {
                        mob.AttackCooldown = 2.35;
                        ShootArrow(mob, player);
                    }
                }
                else
                {
                    mob.ActivePath = null;
                    WanderSlow(mob, map, dt, 1.4);
                }
            }

            if (mob.IsOnGround && Math.Abs(mob.Vx) > 0.2)
            {
                mob.WalkPhase += Math.Abs(mob.Vx) * dt * 2.4;
            }
        }

        private static void UpdateHostilePath(MobEntity mob, WorldMap map, PlayerState player, double dt)
        {
            if (Math.Abs(mob.X - mob.LastCheckX) < 0.015)
            {
                mob.StuckTimer += dt;
            }
            else
            {
                mob.StuckTimer = 0.0;
                mob.LastCheckX = mob.X;
            }

            bool needRepath = (mob.RepathTimer <= 0.0)
                || (mob.ActivePath == null)
                || (mob.PathIndex >= mob.ActivePath.Count)
                || (mob.StuckTimer >= 0.55);

            if (!needRepath)
            {
                return;
            }

            int startX = ClampInt((int)Math.Floor(mob.CenterX), 1, map.Width - 2);
            int startY = ClampInt((int)Math.Floor(mob.Y + mob.Height - 0.05), 1, map.Height - 2);
            int goalX = ClampInt((int)Math.Floor(player.CenterX), 1, map.Width - 2);
            int goalY = ClampInt((int)Math.Floor(player.Y + player.Height - 0.05), 1, map.Height - 2);

            mob.ActivePath = MobPathfinder.FindPath(map, startX, startY, goalX, goalY, mob.HeightTiles);
            mob.PathIndex = 0;
            mob.RepathTimer = 0.45;
            mob.StuckTimer = 0.0;
        }

        private static bool FollowActivePath(MobEntity mob, WorldMap map, double moveSpeed, double jumpVy, double dt)
        {
            if (mob.ActivePath == null || mob.PathIndex >= mob.ActivePath.Count)
            {
                return false;
            }

            int curFootY = ClampInt((int)Math.Floor(mob.Y + mob.Height - 0.05), 1, map.Height - 2);

            while (mob.PathIndex < mob.ActivePath.Count)
            {
                PathNode n = mob.ActivePath[mob.PathIndex];
                double distX = Math.Abs((n.X + 0.5) - mob.CenterX);
                double distY = Math.Abs(n.Y - curFootY);
                if (distX < 0.35 && distY <= 1)
                {
                    mob.PathIndex++;
                }
                else
                {
                    break;
                }
            }

            if (mob.PathIndex >= mob.ActivePath.Count)
            {
                return false;
            }

            PathNode target = mob.ActivePath[mob.PathIndex];
            double targetCenterX = target.X + 0.5;
            double deltaX = targetCenterX - mob.CenterX;
            int dir = (deltaX >= 0.0) ? 1 : -1;

            mob.Facing = dir;
            mob.Vx = dir * moveSpeed;

            if (mob.IsOnGround)
            {
                bool stepUp = target.Y < curFootY;
                bool gapAhead = Math.Abs(deltaX) > 1.35 && !map.IsSolid((int)Math.Floor(mob.CenterX) + dir, curFootY + 1);
                if (target.RequiresJump || stepUp || gapAhead)
                {
                    mob.Vy = jumpVy;
                    mob.IsOnGround = false;
                }
                else
                {
                    TryHopOverObstacle(mob, map, dir, jumpVy);
                }
            }

            return true;
        }

        private static bool HasClearLineOfSight(WorldMap map, double x0, double y0, double x1, double y1)
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            int steps = Math.Max(1, (int)Math.Ceiling(dist * 3.0));

            for (int i = 1; i < steps; i++)
            {
                double t = i / (double)steps;
                int tx = (int)Math.Floor(x0 + dx * t);
                int ty = (int)Math.Floor(y0 + dy * t);
                if (map.IsSolid(tx, ty))
                {
                    return false;
                }
            }

            return true;
        }

        private void WanderSlow(MobEntity mob, WorldMap map, double dt, double speed)
        {
            mob.AiTimer -= dt;
            if (mob.AiTimer <= 0.0)
            {
                mob.AiTimer = 1.8 + _rng.NextDouble() * 2.0;
                mob.WanderDir = _rng.Next(-1, 2);
            }

            if (mob.WanderDir != 0)
            {
                int mobTileX = ClampInt((int)Math.Floor(mob.CenterX), 1, map.Width - 2);
                int mobFootY = ClampInt((int)Math.Floor(mob.Y + mob.Height - 0.05), 1, map.Height - 2);
                if (!MobPathfinder.IsSafeStepDirection(map, mobTileX, mobFootY, mob.WanderDir, mob.HeightTiles, 2))
                {
                    mob.WanderDir = -mob.WanderDir;
                    mob.Vx = 0.0;
                }
                else
                {
                    mob.Facing = mob.WanderDir;
                    mob.Vx = mob.WanderDir * speed;
                    TryHopOverObstacle(mob, map, mob.WanderDir, -8.2);
                }
            }
            else
            {
                mob.Vx *= 0.8;
            }
        }

        private void ShootArrow(MobEntity skeleton, PlayerState player)
        {
            double startX = skeleton.CenterX + skeleton.Facing * 0.4;
            double startY = skeleton.Y + skeleton.Height * 0.35;
            double dx = player.CenterX - startX;
            double dy = (player.CenterY - 0.3) - startY;
            double dist = Math.Max(0.5, Math.Sqrt(dx * dx + dy * dy));
            double speed = 11.5;

            _projectiles.Add(new ProjectileEntity
            {
                X = startX,
                Y = startY,
                Vx = (dx / dist) * speed,
                Vy = (dy / dist) * speed - dist * 0.22,
                Life = 3.0,
                Damage = 10,
                FromHostile = true
            });
        }

        private static void TryHopOverObstacle(MobEntity mob, WorldMap map, int dir, double jumpVy)
        {
            if (!mob.IsOnGround)
            {
                return;
            }

            int checkX = dir > 0
                ? (int)Math.Floor(mob.X + mob.Width + 0.15)
                : (int)Math.Floor(mob.X - 0.15);
            int footY = ClampInt((int)Math.Floor(mob.Y + mob.Height - 0.15), 1, map.Height - 2);

            if (map.IsSolid(checkX, footY) && !map.IsSolid(checkX, footY - 1))
            {
                mob.Vy = jumpVy;
                mob.IsOnGround = false;
            }
        }

        private static void MoveMobWithCollision(MobEntity mob, WorldMap map, double dt)
        {
            mob.Vy = Math.Min(18.0, mob.Vy + MobGravity * dt);

            double minX = BoundaryMargin;
            double maxX = Math.Max(minX, map.Width - mob.Width - BoundaryMargin);
            double minY = BoundaryMargin;
            double maxY = Math.Max(minY, map.Height - 1.0 - mob.Height - BoundaryMargin);

            // X 轴移动 + 左右空气墙防越界
            double nextX = mob.X + mob.Vx * dt;
            if (nextX < minX)
            {
                nextX = minX;
                mob.Vx = 0.0;
                mob.WanderDir = 1;
            }
            else if (nextX > maxX)
            {
                nextX = maxX;
                mob.Vx = 0.0;
                mob.WanderDir = -1;
            }

            mob.X = nextX;
            int topTile = ClampInt((int)Math.Floor(mob.Y + CollisionEps), 0, map.Height - 1);
            int bottomTile = ClampInt((int)Math.Floor(mob.Y + mob.Height - CollisionEps), 0, map.Height - 1);

            if (mob.Vx > 0.0)
            {
                int rightTile = (int)Math.Floor(mob.X + mob.Width - CollisionEps);
                for (int ty = topTile; ty <= bottomTile; ty++)
                {
                    if (map.IsSolid(rightTile, ty))
                    {
                        mob.X = rightTile - mob.Width - CollisionEps;
                        mob.Vx = 0.0;
                        break;
                    }
                }
            }
            else if (mob.Vx < 0.0)
            {
                int leftTile = (int)Math.Floor(mob.X + CollisionEps);
                for (int ty = topTile; ty <= bottomTile; ty++)
                {
                    if (map.IsSolid(leftTile, ty))
                    {
                        mob.X = leftTile + 1.0 + CollisionEps;
                        mob.Vx = 0.0;
                        break;
                    }
                }
            }

            // Y 轴移动 + 上下空气墙防越界
            double nextY = mob.Y + mob.Vy * dt;
            if (nextY < minY)
            {
                nextY = minY;
                if (mob.Vy < 0.0) mob.Vy = 0.0;
            }
            else if (nextY > maxY)
            {
                nextY = maxY;
                if (mob.Vy > 0.0) mob.Vy = 0.0;
            }

            mob.Y = nextY;
            mob.IsOnGround = false;
            int leftT = ClampInt((int)Math.Floor(mob.X + CollisionEps), 0, map.Width - 1);
            int rightT = ClampInt((int)Math.Floor(mob.X + mob.Width - CollisionEps), 0, map.Width - 1);

            if (mob.Vy >= 0.0)
            {
                int botT = (int)Math.Floor(mob.Y + mob.Height - CollisionEps);
                for (int tx = leftT; tx <= rightT; tx++)
                {
                    if (map.IsSolid(tx, botT))
                    {
                        mob.Y = botT - mob.Height - CollisionEps;
                        mob.Vy = 0.0;
                        mob.IsOnGround = true;
                        break;
                    }
                }
            }
            else
            {
                int topT = (int)Math.Floor(mob.Y + CollisionEps);
                for (int tx = leftT; tx <= rightT; tx++)
                {
                    if (map.IsSolid(tx, topT))
                    {
                        mob.Y = topT + 1.0 + CollisionEps;
                        mob.Vy = 0.0;
                        break;
                    }
                }
            }

            // 二次终态防越界兜底
            if (mob.X < minX) { mob.X = minX; mob.Vx = 0.0; }
            else if (mob.X > maxX) { mob.X = maxX; mob.Vx = 0.0; }
            if (mob.Y < minY) { mob.Y = minY; mob.Vy = 0.0; }
            else if (mob.Y > maxY) { mob.Y = maxY; mob.Vy = 0.0; mob.IsOnGround = true; }
        }

        private void MaintainPopulation(WorldMap map, PlayerState player, DayNightCycle dayNight)
        {
            int passiveCount = 0;
            int hostileCount = 0;
            for (int i = 0; i < _mobs.Count; i++)
            {
                if (_mobs[i].IsHostile)
                {
                    hostileCount++;
                }
                else
                {
                    passiveCount++;
                }
            }

            bool isNightOrDusk = dayNight.GetDaylightFactor() < 0.48;

            if (!isNightOrDusk && passiveCount < MaxPassiveAnimals)
            {
                int r = _rng.Next(0, 3);
                MobType pType = (r == 0) ? MobType.Sheep : (r == 1 ? MobType.Pig : MobType.Chicken);
                TrySpawnNearPlayer(map, player, pType, false);
            }

            if (isNightOrDusk && hostileCount < MaxHostileMobs)
            {
                int roll = _rng.Next(0, 4);
                MobType type = (roll == 0) ? MobType.Zombie : (roll == 1 ? MobType.Slime : (roll == 2 ? MobType.Skeleton : MobType.Spider));
                TrySpawnNearPlayer(map, player, type, false);
            }
            else if (hostileCount < 3)
            {
                int roll = _rng.Next(0, 3);
                MobType cType = (roll == 0) ? MobType.Slime : (roll == 1 ? MobType.Spider : MobType.Zombie);
                TrySpawnNearPlayer(map, player, cType, true);
            }
        }

        private void TrySpawnNearPlayer(WorldMap map, PlayerState player, MobType type, bool undergroundOnly)
        {
            int dir = _rng.Next(0, 2) == 0 ? -1 : 1;
            int dist = _rng.Next(12, 32);
            int col = (int)Math.Floor(player.CenterX) + dir * dist;
            if (col < 4 || col >= map.Width - 4)
            {
                return;
            }

            int spawnY = -1;
            if (undergroundOnly)
            {
                int surface = map.GetGroundSurfaceY(col);
                for (int y = surface + 7; y < map.Height - 4; y++)
                {
                    if (map.IsSolid(col, y) && !map.IsSolid(col, y - 1) && !map.IsSolid(col, y - 2))
                    {
                        spawnY = y;
                        break;
                    }
                }
            }
            else
            {
                int sy = map.GetGroundSurfaceY(col);
                if (sy > 4 && sy < map.Height - 3 && !map.IsSolid(col, sy - 1) && !map.IsSolid(col, sy - 2))
                {
                    spawnY = sy;
                }
            }

            if (spawnY <= 0)
            {
                return;
            }

            if (type == MobType.Zombie || type == MobType.Skeleton || type == MobType.Slime || type == MobType.Spider)
            {
                if (map.HasBlockNear(col + 0.5, spawnY - 1.0, 5, BlockType.Torch))
                {
                    return;
                }

                WallType bgWall = map.GetWall(col, spawnY - 1);
                if (WallRegistry.Get(bgWall).IsPlayerSafeWall)
                {
                    return;
                }
            }

            MobEntity mob = MobEntity.Create(type, col + 0.05, spawnY - 2.0);
            mob.Y = spawnY - mob.Height - CollisionEps;
            _mobs.Add(mob);
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
