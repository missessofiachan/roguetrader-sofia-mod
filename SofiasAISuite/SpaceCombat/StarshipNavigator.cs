using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Pathfinding;
using Kingmaker.SpaceCombat.StarshipLogic.Parts;
using Kingmaker.Utility;
using Pathfinding;
using UnityEngine;
using Warhammer.SpaceCombat.Blueprints.Slots;
using Warhammer.SpaceCombat.StarshipLogic.Weapon;

namespace SofiasAISuite.SpaceCombat
{
    public sealed class StarshipMoveCandidate
    {
        public CustomGridNodeBase Node { get; }
        public Vector3 Position { get; }
        public float HeadingDegrees { get; }
        public float FiringArcScore { get; set; }
        public float ShieldFacingScore { get; set; }
        public float HazardAndStanceScore { get; set; }
        public float RamScore { get; set; }
        public float TotalScore => FiringArcScore + ShieldFacingScore + HazardAndStanceScore + RamScore;
        public StarshipSectorShieldsType BestPresentedQuadrant { get; set; }

        public StarshipMoveCandidate(CustomGridNodeBase node, Vector3 position, float headingDegrees)
        {
            Node = node;
            Position = position;
            HeadingDegrees = headingDegrees;
        }
    }

    public static class StarshipNavigator
    {
        public static StarshipMoveCandidate? FindBestMoveEndpoint(
            StarshipEntity ship,
            List<StarshipEntity> enemyShips,
            List<StarshipEntity> enemySoftUnits)
        {
            if (ship?.Navigation == null || enemyShips.Count == 0)
            {
                return null;
            }

            try
            {
                ship.Navigation.UpdateReachableTiles_Blocking();
                Dictionary<GraphNode, ShipPath.PathCell>? endNodes = ship.Navigation.GetEndNodes();
                if (endNodes == null || endNodes.Count == 0)
                {
                    return null;
                }

                SpaceTacticalStance stance = Main.Settings?.SpaceStance ?? SpaceTacticalStance.Balanced;
                bool allowRam = Main.Settings?.AllowAggressiveRamming == true
                                && BridgePostEvaluator.GetHullPercent(ship) >= 60f
                                && ship.Shields.GetCurrentShields(StarshipSectorShieldsType.Fore) > 0;

                StarshipMoveCandidate? best = null;

                foreach (KeyValuePair<GraphNode, ShipPath.PathCell> kvp in endNodes)
                {
                    if (!(kvp.Key is CustomGridNodeBase gridNode))
                    {
                        continue;
                    }

                    Vector3 pos = gridNode.Vector3Position;
                    float headingDeg = kvp.Value.Direction * 60f;
                    var candidate = new StarshipMoveCandidate(gridNode, pos, headingDeg);

                    candidate.FiringArcScore = EvaluateFiringArcs(ship, pos, headingDeg, enemyShips);
                    candidate.ShieldFacingScore = EvaluateShieldFacing(ship, pos, headingDeg, enemyShips, out StarshipSectorShieldsType presented);
                    candidate.BestPresentedQuadrant = presented;
                    candidate.HazardAndStanceScore = EvaluateHazardsAndStance(pos, enemyShips, enemySoftUnits, stance);

                    if (allowRam)
                    {
                        candidate.RamScore = EvaluateRamOpportunity(pos, enemyShips);
                    }

                    if (best == null || candidate.TotalScore > best.TotalScore)
                    {
                        best = candidate;
                    }
                }

                return best;
            }
            catch (Exception ex)
            {
                Main.Error($"StarshipNavigator.FindBestMoveEndpoint({ship.CharacterName})", ex);
                return null;
            }
        }

        public static StarshipSectorShieldsType ComputeFacingQuadrant(Vector3 shipPos, float shipHeadingDeg, Vector3 threatPos)
        {
            Vector3 toThreat = threatPos - shipPos;
            float threatAngle = Mathf.Atan2(toThreat.x, toThreat.z) * Mathf.Rad2Deg;
            float rel = Mathf.DeltaAngle(shipHeadingDeg, threatAngle);

            if (Mathf.Abs(rel) <= 45f) return StarshipSectorShieldsType.Fore;
            if (Mathf.Abs(rel) >= 135f) return StarshipSectorShieldsType.Aft;
            return rel > 0f ? StarshipSectorShieldsType.Starboard : StarshipSectorShieldsType.Port;
        }

        private static float EvaluateFiringArcs(StarshipEntity ship, Vector3 pos, float headingDeg, List<StarshipEntity> enemies)
        {
            if (ship.Hull?.WeaponSlots == null)
            {
                return 0f;
            }

            float score = 0f;
            bool broadsideHit = false;
            bool prowOrDorsalHit = false;

            for (int w = 0; w < ship.Hull.WeaponSlots.Count; w++)
            {
                WeaponSlot slot = ship.Hull.WeaponSlots[w];
                if (slot?.ActiveAbility?.Data == null || !slot.ActiveAbility.Data.IsAvailable)
                {
                    continue;
                }

                for (int e = 0; e < enemies.Count; e++)
                {
                    float distHex = Vector3.Distance(pos, enemies[e].Position) / 4.5f;
                    if (distHex > 14f)
                    {
                        continue;
                    }

                    StarshipSectorShieldsType arc = ComputeFacingQuadrant(pos, headingDeg, enemies[e].Position);
                    bool inArc = (slot.Type == WeaponSlotType.Dorsal)
                        || (slot.Type == WeaponSlotType.Prow && arc == StarshipSectorShieldsType.Fore)
                        || (slot.Type == WeaponSlotType.Port && arc == StarshipSectorShieldsType.Port)
                        || (slot.Type == WeaponSlotType.Starboard && arc == StarshipSectorShieldsType.Starboard);

                    if (inArc)
                    {
                        score += 28f;
                        if (slot.Type == WeaponSlotType.Port || slot.Type == WeaponSlotType.Starboard) broadsideHit = true;
                        if (slot.Type == WeaponSlotType.Prow || slot.Type == WeaponSlotType.Dorsal) prowOrDorsalHit = true;
                        break;
                    }
                }
            }

            // Strong bonus for bringing BOTH a Broadside and a Prow/Dorsal weapon onto targets in the same turn
            if (broadsideHit && prowOrDorsalHit)
            {
                score += 45f;
            }

            return score;
        }

        private static float EvaluateShieldFacing(
            StarshipEntity ship,
            Vector3 pos,
            float headingDeg,
            List<StarshipEntity> enemies,
            out StarshipSectorShieldsType primaryPresented)
        {
            primaryPresented = StarshipSectorShieldsType.Fore;
            if (ship.Shields == null || enemies.Count == 0)
            {
                return 0f;
            }

            float score = 0f;
            float closestDist = float.MaxValue;

            for (int i = 0; i < enemies.Count; i++)
            {
                float dist = Vector3.Distance(pos, enemies[i].Position);
                StarshipSectorShieldsType quad = ComputeFacingQuadrant(pos, headingDeg, enemies[i].Position);
                if (dist < closestDist)
                {
                    closestDist = dist;
                    primaryPresented = quad;
                }

                StarshipSectorShields sector = ship.Shields.GetShields(quad);
                if (sector.Current <= 0)
                {
                    // Heavy penalty for exposing a collapsed shield quadrant
                    score -= 45f;
                }
                else
                {
                    float ratio = sector.Max > 0 ? ((float)sector.Current / sector.Max) : 1f;
                    score += ratio * 35f;
                }
            }

            return score / enemies.Count;
        }

        private static float EvaluateHazardsAndStance(
            Vector3 pos,
            List<StarshipEntity> enemies,
            List<StarshipEntity> enemySoftUnits,
            SpaceTacticalStance stance)
        {
            float score = 0f;

            // Avoid ending adjacent to enemy torpedo salvos / mines
            for (int i = 0; i < enemySoftUnits.Count; i++)
            {
                float distHex = Vector3.Distance(pos, enemySoftUnits[i].Position) / 4.5f;
                if (distHex <= 2.2f)
                {
                    score -= 80f;
                }
            }

            // Distance preference by Space Tactical Stance
            float nearestEnemyHex = float.MaxValue;
            for (int i = 0; i < enemies.Count; i++)
            {
                float d = Vector3.Distance(pos, enemies[i].Position) / 4.5f;
                if (d < nearestEnemyHex) nearestEnemyHex = d;
            }

            switch (stance)
            {
                case SpaceTacticalStance.BroadsideBrawler:
                    score += (nearestEnemyHex >= 2f && nearestEnemyHex <= 5f) ? 25f : -Mathf.Abs(nearestEnemyHex - 3.5f) * 4f;
                    break;
                case SpaceTacticalStance.LongRangeSniper:
                    score += (nearestEnemyHex >= 7f && nearestEnemyHex <= 13f) ? 25f : -Mathf.Abs(nearestEnemyHex - 10f) * 3f;
                    break;
                case SpaceTacticalStance.CarrierKiter:
                    score += (nearestEnemyHex >= 8f) ? 25f : -(8f - nearestEnemyHex) * 5f;
                    break;
                default: // Balanced
                    score += (nearestEnemyHex >= 4f && nearestEnemyHex <= 8f) ? 20f : -Mathf.Abs(nearestEnemyHex - 6f) * 2.5f;
                    break;
            }

            return score;
        }

        private static float EvaluateRamOpportunity(Vector3 pos, List<StarshipEntity> enemies)
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                float distHex = Vector3.Distance(pos, enemies[i].Position) / 4.5f;
                if (distHex <= 1.2f && BridgePostEvaluator.GetHullPercent(enemies[i]) <= 40f)
                {
                    return 65f;
                }
            }
            return 0f;
        }
    }
}
