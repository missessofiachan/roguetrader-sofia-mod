using System;
using System.Collections.Generic;
using SofiasAISuite.Core.Logic;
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
        private static readonly ProjectedDamageLedger ProjectedDamageByEnemyId = new ProjectedDamageLedger();
        private static readonly HashSet<string> SupportLocks = new HashSet<string>();
        private static readonly Dictionary<CustomGridNodeBase, float> HotFiringLanes = new Dictionary<CustomGridNodeBase, float>();

        public static void Clear()
        {
            ReservedTiles.Clear();
            ProjectedDamageByEnemyId.Clear();
            SupportLocks.Clear();
            HotFiringLanes.Clear();
        }

        public static bool TryReserveTile(BaseUnitEntity unit, CustomGridNodeBase? node)
        {
            if (unit == null || node == null)
            {
                return false;
            }
            if (IsFootprintReserved(unit, node)) return false;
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
            return true;
        }

        public static bool IsFootprintReserved(BaseUnitEntity unit, CustomGridNodeBase? node)
        {
            if (node == null) return false;
            if (ReservedTiles.Contains(node)) return true;
            if (unit.SizeRect.Width <= 1 && unit.SizeRect.Height <= 1) return false;
            foreach (CustomGridNodeBase occupied in GridAreaHelper.GetNodes(node, unit.SizeRect))
                if (occupied != null && ReservedTiles.Contains(occupied)) return true;
            return false;
        }

        public static void AddProjectedDamage(BaseUnitEntity? enemy, int estimatedDamage)
        {
            if (enemy == null || string.IsNullOrEmpty(enemy.UniqueId) || estimatedDamage <= 0)
            {
                return;
            }

            ProjectedDamageByEnemyId.Add(enemy.UniqueId, estimatedDamage);
        }

        public static void ReleaseProjectedDamage(string enemyId, int estimatedDamage)
        {
            ProjectedDamageByEnemyId.Release(enemyId, estimatedDamage);
        }

        public static int GetProjectedDamage(BaseUnitEntity? enemy)
        {
            if (enemy == null || string.IsNullOrEmpty(enemy.UniqueId))
            {
                return 0;
            }

            return ProjectedDamageByEnemyId.Get(enemy.UniqueId);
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
