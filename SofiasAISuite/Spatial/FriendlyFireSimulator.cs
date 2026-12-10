using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Pathfinding;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components.Patterns;
using Kingmaker.Utility;
using Kingmaker.View;
using UnityEngine;

namespace SofiasAISuite.Spatial
{
    public sealed class FriendlyFireReport
    {
        public int EnemiesHit { get; set; }
        public int AlliesHit { get; set; }
        public bool SelfHit { get; set; }
        public int KillCountEstimate { get; set; }
        public bool IsAllowed { get; set; }
        public string DisqualifyReason { get; set; } = string.Empty;
    }

    public static class FriendlyFireSimulator
    {
        /// <summary>
        /// Evaluates an AoE, Cone, Blast, Overpenetration, or Burst ability from a candidate caster position
        /// and counts exact EnemiesHit, AlliesHit, SelfHit, and KillCountEstimate.
        /// </summary>
        public static FriendlyFireReport Evaluate(
            BaseUnitEntity caster,
            AbilityData ability,
            TargetWrapper target,
            Vector3? fromPosition = null)
        {
            var report = new FriendlyFireReport { IsAllowed = true };

            if (caster == null || ability == null || target == null)
            {
                report.IsAllowed = false;
                report.DisqualifyReason = "Invalid parameters";
                return report;
            }

            try
            {
                Vector3 origin = fromPosition ?? caster.Position;
                OrientedPatternData pattern = ability.GetPattern(target, origin);

                var affectedNodes = new HashSet<CustomGridNodeBase>();
                if (!pattern.IsEmpty)
                {
                    foreach (CustomGridNodeBase node in pattern.Nodes)
                    {
                        if (node != null)
                        {
                            affectedNodes.Add(node);
                        }
                    }
                }
                else if (target.Entity is BaseUnitEntity singleTarget)
                {
                    CustomGridNodeBase? tNode = singleTarget.CurrentUnwalkableNode ?? (CustomGridNodeBase?)ObstacleAnalyzer.GetNearestNode(singleTarget.Position).node;
                    if (tNode != null)
                    {
                        affectedNodes.Add(tNode);
                    }
                }

                if (affectedNodes.Count == 0)
                {
                    return report;
                }

                int estimatedDamage = EstimateAbilityDamage(caster, ability);
                bool grazingPermitted = Main.Settings?.AllowGrazingShots == true;
                bool ffPermitted = Main.Settings?.AllowFriendlyFire == true;

                bool allAlliesGrazedOnly = true;

                foreach (BaseUnitEntity unit in Game.Instance.State.AllBaseAwakeUnits)
                {
                    if (unit == null || !unit.IsInGame || unit.LifeState.IsDead || unit is StarshipEntity)
                    {
                        continue;
                    }

                    if (!IsUnitInNodes(unit, affectedNodes))
                    {
                        continue;
                    }

                    if (unit == caster)
                    {
                        report.SelfHit = true;
                        continue;
                    }

                    if (caster.CombatGroup.IsEnemy(unit))
                    {
                        report.EnemiesHit++;
                        if (unit.Health != null && unit.Health.HitPointsLeft <= estimatedDamage)
                        {
                            report.KillCountEstimate++;
                        }
                    }
                    else if (unit.IsInPlayerParty || !caster.CombatGroup.IsEnemy(unit))
                    {
                        report.AlliesHit++;
                        int allyMaxHp = Math.Max(1, unit.Health?.MaxHitPoints ?? 100);
                        if (estimatedDamage >= allyMaxHp * 0.10f)
                        {
                            allAlliesGrazedOnly = false;
                        }
                    }
                }

                if (report.SelfHit && !ffPermitted)
                {
                    report.IsAllowed = false;
                    report.DisqualifyReason = "SelfHit";
                }
                else if (report.AlliesHit > 0 && !ffPermitted)
                {
                    if (grazingPermitted && allAlliesGrazedOnly)
                    {
                        report.IsAllowed = true;
                    }
                    else
                    {
                        report.IsAllowed = false;
                        report.DisqualifyReason = $"AlliesHit={report.AlliesHit}";
                    }
                }
            }
            catch (Exception ex)
            {
                Main.Error($"FriendlyFireSimulator.Evaluate({caster.CharacterName}, {ability.Name})", ex);
                report.IsAllowed = false;
                report.DisqualifyReason = "SimulationException";
            }

            return report;
        }

        /// <summary>
        /// Step-Aside Search: if a strong burst/AoE is blocked by an ally in front,
        /// checks reachable tiles within 1-3 MP to find a clean firing lane.
        /// </summary>
        public static TileScore? FindStepAsideTile(
            BaseUnitEntity caster,
            AbilityData ability,
            TargetWrapper target,
            ThreatMap threatMap,
            float maxStepMp = 3f)
        {
            if (caster == null || ability == null || target == null || threatMap == null)
            {
                return null;
            }

            TileScore? bestStep = null;
            float bestCombinedScore = float.MinValue;

            for (int i = 0; i < threatMap.Tiles.Count; i++)
            {
                TileScore tile = threatMap.Tiles[i];
                if (tile.MpCost <= 0.01f || tile.MpCost > maxStepMp)
                {
                    continue;
                }

                FriendlyFireReport report = Evaluate(caster, ability, target, tile.Position);
                if (!report.IsAllowed || report.EnemiesHit <= 0)
                {
                    continue;
                }

                float combined = (report.EnemiesHit * 35f) + (report.KillCountEstimate * 50f) + tile.TotalScore;
                if (combined > bestCombinedScore)
                {
                    bestCombinedScore = combined;
                    bestStep = tile;
                }
            }

            return bestStep;
        }

        private static bool IsUnitInNodes(BaseUnitEntity unit, HashSet<CustomGridNodeBase> nodes)
        {
            CustomGridNodeBase? unitNode = unit.CurrentUnwalkableNode ?? (CustomGridNodeBase?)ObstacleAnalyzer.GetNearestNode(unit.Position).node;
            if (unitNode == null)
            {
                return false;
            }

            if (nodes.Contains(unitNode))
            {
                return true;
            }

            if (unit.SizeRect.Width > 1 || unit.SizeRect.Height > 1)
            {
                NodeList occupied = GridAreaHelper.GetNodes(unitNode, unit.SizeRect);
                foreach (CustomGridNodeBase n in occupied)
                {
                    if (nodes.Contains(n))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static int EstimateAbilityDamage(BaseUnitEntity caster, AbilityData ability)
        {
            var weapon = ability.Weapon ?? caster.GetFirstWeapon();
            if (weapon?.Blueprint != null)
            {
                return Math.Max(1, (weapon.Blueprint.WarhammerDamage + weapon.Blueprint.WarhammerMaxDamage) / 2);
            }

            return 15;
        }
    }
}
