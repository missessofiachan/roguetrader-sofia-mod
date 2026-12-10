using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core.Brain;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Synergy
{
    public readonly struct GridCell : IEquatable<GridCell>
    {
        public int X { get; }
        public int Y { get; }
        public GridCell(int x, int y) { X = x; Y = y; }
        public bool Equals(GridCell other) => X == other.X && Y == other.Y;
        public override bool Equals(object? obj) => obj is GridCell other && Equals(other);
        public override int GetHashCode() => unchecked((X * 397) ^ Y);
        public int DistanceTo(GridCell other) => Math.Max(Math.Abs(X - other.X), Math.Abs(Y - other.Y));
    }

    public sealed class PullKillBoxPlan
    {
        public string PullTargetId { get; set; } = string.Empty;
        public string ShooterId { get; set; } = string.Empty;
        public string FollowupTargetId { get; set; } = string.Empty;
        public GridCell KillBox { get; set; }
        public int EnemiesHit { get; set; }
        public Dictionary<string, GridCell> EnemyPositions { get; set; } = new Dictionary<string, GridCell>();
    }

    public static class PullKillBoxPlanner
    {
        public static PullKillBoxPlan? Find(UnitSnapshot caster, AbilitySnapshot pull, List<UnitSnapshot> allies,
            List<UnitSnapshot> enemies, SquadBlackboard? squad, CoreSettings settings)
        {
            if (squad == null || !pull.IsPull || !pull.IsAvailable || pull.AreaRadius < 0
                || pull.PullDistance <= 0 || pull.RangeTiles <= 0 || pull.ApCost < 0 || pull.ApCost > caster.Ap)
                return null;
            List<UnitSnapshot> activeAllies = allies.Where(a => a.IsAlive).ToList();
            List<UnitSnapshot> activeEnemies = enemies.Where(e => e.IsAlive).ToList();
            if (activeAllies.Concat(activeEnemies).Any(u => !u.HasGridPosition || u.SizeWidth != 1 || u.SizeHeight != 1))
                return null;
            var initial = activeEnemies.ToDictionary(e => e.UniqueId, CellOf);
            PullKillBoxPlan? best = null;
            foreach (UnitSnapshot anchor in activeEnemies.OrderBy(e => e.UniqueId, StringComparer.Ordinal))
            {
                if (!caster.DistanceToEnemies.TryGetValue(anchor.UniqueId, out int distance)
                    || distance > pull.RangeTiles || caster.EnemiesOutOfSight.Contains(anchor.UniqueId)) continue;
                Dictionary<string, GridCell> projected = SimulatePull(caster, anchor, activeAllies, activeEnemies,
                    pull.AreaRadius, pull.PullDistance);
                foreach (UnitSnapshot shooter in activeAllies.Where(a => !a.IsIncapacitated
                    && (a.UniqueId == caster.UniqueId || squad.HasRemainingTurn(a.UniqueId))))
                {
                    int availableAp = shooter.UniqueId == caster.UniqueId ? shooter.Ap - pull.ApCost : shooter.Ap;
                    foreach (AbilitySnapshot attack in shooter.Abilities.Where(a => a.IsAvailable && a.IsWeaponAbility
                        && a.IsBurstOrAoe && a.AreaRadius >= 0 && a.ApCost >= 0 && a.ApCost <= availableAp))
                    {
                        if (!shooter.PrimaryIsMelee && shooter.PrimaryMaxAmmo > 0 && shooter.PrimaryAmmo <= 0) continue;
                        if (attack.IsSelfDamage && !AbilityCorrectnessGuard.CanPayHpCost(
                            shooter.Hp, shooter.MaxHp, attack.SelfDamageCost, settings.BladedancerMinHpPercent)) continue;
                        if (attack.VeilChange > 0 && !settings.AllowUnsanctionedRisk
                            && Math.Max(0L, (long)squad.VeilDegradation + pull.VeilChange) + attack.VeilChange > settings.MaxVeilDegradation) continue;
                        int before = BestSafeHitCount(shooter, attack, activeAllies, activeEnemies, initial, out _, out _);
                        int after = BestSafeHitCount(shooter, attack, activeAllies, activeEnemies, projected,
                            out string targetId, out GridCell center);
                        if (after < 2 || after <= before || (best != null && after <= best.EnemiesHit)) continue;
                        best = new PullKillBoxPlan
                        {
                            PullTargetId = anchor.UniqueId, ShooterId = shooter.UniqueId, FollowupTargetId = targetId,
                            KillBox = center, EnemiesHit = after, EnemyPositions = projected
                        };
                    }
                }
            }
            return best;
        }

        public static int SafeHitCount(UnitSnapshot shooter, AbilitySnapshot attack, UnitSnapshot target,
            List<UnitSnapshot> allies, List<UnitSnapshot> enemies)
        {
            List<UnitSnapshot> active = allies.Where(a => a.IsAlive).Concat(enemies.Where(e => e.IsAlive)).ToList();
            if (!target.IsAlive || active.Any(u => !u.HasGridPosition || u.SizeWidth != 1 || u.SizeHeight != 1)) return 0;
            return HitCountAt(shooter, attack, target, CellOf(target), allies.Where(a => a.IsAlive),
                enemies.Where(e => e.IsAlive).ToDictionary(e => e.UniqueId, CellOf));
        }

        private static int BestSafeHitCount(UnitSnapshot shooter, AbilitySnapshot attack, List<UnitSnapshot> allies,
            List<UnitSnapshot> enemies, Dictionary<string, GridCell> positions, out string targetId, out GridCell center)
        {
            int best = 0;
            targetId = string.Empty;
            center = default;
            foreach (UnitSnapshot enemy in enemies.OrderBy(e => e.UniqueId, StringComparer.Ordinal))
            {
                GridCell cell = positions[enemy.UniqueId];
                int count = HitCountAt(shooter, attack, enemy, cell, allies, positions);
                if (count <= best) continue;
                best = count;
                targetId = enemy.UniqueId;
                center = cell;
            }
            return best;
        }

        private static int HitCountAt(UnitSnapshot shooter, AbilitySnapshot attack, UnitSnapshot target, GridCell center,
            IEnumerable<UnitSnapshot> allies, Dictionary<string, GridCell> positions)
        {
            int range = attack.RangeTiles > 0 ? attack.RangeTiles : shooter.WeaponRange;
            if (attack.AreaRadius < 0 || range <= 0 || CellOf(shooter).DistanceTo(center) > range
                || shooter.EnemiesOutOfSight.Contains(target.UniqueId)
                || allies.Any(a => CellOf(a).DistanceTo(center) <= attack.AreaRadius)) return 0;
            return positions.Values.Count(p => p.DistanceTo(center) <= attack.AreaRadius);
        }

        private static Dictionary<string, GridCell> SimulatePull(UnitSnapshot caster, UnitSnapshot anchor,
            List<UnitSnapshot> allies, List<UnitSnapshot> enemies, int radius, int distance)
        {
            var positions = enemies.ToDictionary(e => e.UniqueId, CellOf);
            var occupied = new HashSet<GridCell>(allies.Select(CellOf).Concat(positions.Values));
            GridCell origin = CellOf(caster);
            GridCell center = CellOf(anchor);
            foreach (UnitSnapshot enemy in enemies.OrderBy(e => e.UniqueId, StringComparer.Ordinal))
            {
                GridCell current = positions[enemy.UniqueId];
                if (current.DistanceTo(center) > radius) continue;
                for (int step = 0; step < distance; step++)
                {
                    var next = new GridCell(current.X + Math.Sign(origin.X - current.X), current.Y + Math.Sign(origin.Y - current.Y));
                    if (next.Equals(current) || occupied.Contains(next)) break;
                    occupied.Remove(current);
                    occupied.Add(next);
                    current = next;
                }
                positions[enemy.UniqueId] = current;
            }
            return positions;
        }

        private static GridCell CellOf(UnitSnapshot unit) => new GridCell(unit.GridX, unit.GridY);
    }
}
