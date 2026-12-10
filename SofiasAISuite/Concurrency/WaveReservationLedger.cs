using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Pathfinding;
using UnityEngine;

namespace SofiasAISuite.Concurrency
{
    /// <summary>
    /// Shared per-wave scratchpad cleared at wave end, coordinating Tile Locks,
    /// Projected Overkill Damage, Support Locks, and Hot Firing Lanes across concurrent allies.
    /// </summary>
    public static class WaveReservationLedger
    {
        private static readonly HashSet<CustomGridNodeBase> ReservedTiles = new HashSet<CustomGridNodeBase>();
        private static readonly Dictionary<string, int> ProjectedDamageByEnemyId = new Dictionary<string, int>();
        private static readonly HashSet<string> SupportLocks = new HashSet<string>();
        private static readonly Dictionary<CustomGridNodeBase, float> HotFiringLanes = new Dictionary<CustomGridNodeBase, float>();

        public static void Clear()
        {
            ReservedTiles.Clear();
            ProjectedDamageByEnemyId.Clear();
            SupportLocks.Clear();
            HotFiringLanes.Clear();
        }

        public static void ReserveTile(BaseUnitEntity unit, CustomGridNodeBase? node)
        {
            if (unit == null || node == null)
            {
                return;
            }

            ReservedTiles.Add(node);

            if (unit.SizeRect.Width > 1 || unit.SizeRect.Height > 1)
            {
                NodeList occupied = GridAreaHelper.GetNodes(node, unit.SizeRect);
                foreach (CustomGridNodeBase n in occupied)
                {
                    if (n != null)
                    {
                        ReservedTiles.Add(n);
                    }
                }
            }
        }

        public static bool IsTileReserved(CustomGridNodeBase? node)
        {
            return node != null && ReservedTiles.Contains(node);
        }

        public static void AddProjectedDamage(BaseUnitEntity? enemy, int estimatedDamage)
        {
            if (enemy == null || string.IsNullOrEmpty(enemy.UniqueId) || estimatedDamage <= 0)
            {
                return;
            }

            if (ProjectedDamageByEnemyId.TryGetValue(enemy.UniqueId, out int existing))
            {
                ProjectedDamageByEnemyId[enemy.UniqueId] = existing + estimatedDamage;
            }
            else
            {
                ProjectedDamageByEnemyId[enemy.UniqueId] = estimatedDamage;
            }
        }

        public static int GetProjectedDamage(BaseUnitEntity? enemy)
        {
            if (enemy == null || string.IsNullOrEmpty(enemy.UniqueId))
            {
                return 0;
            }

            return ProjectedDamageByEnemyId.TryGetValue(enemy.UniqueId, out int dmg) ? dmg : 0;
        }

        public static int GetEffectiveHp(BaseUnitEntity? enemy)
        {
            if (enemy?.Health == null)
            {
                return 0;
            }

            return Math.Max(0, enemy.Health.HitPointsLeft - GetProjectedDamage(enemy));
        }

        public static bool TryLockSupport(BaseUnitEntity? target, string supportCategory)
        {
            if (target == null || string.IsNullOrEmpty(target.UniqueId))
            {
                return true;
            }

            string key = $"{target.UniqueId}::{supportCategory}";
            return SupportLocks.Add(key);
        }

        public static bool IsSupportLocked(BaseUnitEntity? target, string supportCategory)
        {
            if (target == null || string.IsNullOrEmpty(target.UniqueId))
            {
                return false;
            }

            return SupportLocks.Contains($"{target.UniqueId}::{supportCategory}");
        }

        public static void RegisterHotFiringLane(IEnumerable<CustomGridNodeBase> nodes, float ttlSeconds = 1.5f)
        {
            if (nodes == null)
            {
                return;
            }

            float expiresAt = Time.realtimeSinceStartup + ttlSeconds;
            foreach (CustomGridNodeBase node in nodes)
            {
                if (node != null)
                {
                    HotFiringLanes[node] = expiresAt;
                }
            }
        }

        public static bool IsHotFiringLane(CustomGridNodeBase? node)
        {
            if (node == null)
            {
                return false;
            }

            if (HotFiringLanes.TryGetValue(node, out float expiresAt))
            {
                if (Time.realtimeSinceStartup <= expiresAt)
                {
                    return true;
                }
                HotFiringLanes.Remove(node);
            }

            return false;
        }

        public static void PruneExpiredLanes()
        {
            if (HotFiringLanes.Count == 0)
            {
                return;
            }

            float now = Time.realtimeSinceStartup;
            var expired = new List<CustomGridNodeBase>();
            foreach (KeyValuePair<CustomGridNodeBase, float> kvp in HotFiringLanes)
            {
                if (now > kvp.Value)
                {
                    expired.Add(kvp.Key);
                }
            }

            for (int i = 0; i < expired.Count; i++)
            {
                HotFiringLanes.Remove(expired[i]);
            }
        }
    }
}
