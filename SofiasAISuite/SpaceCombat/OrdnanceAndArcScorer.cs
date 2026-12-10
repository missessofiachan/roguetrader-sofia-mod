using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.SpaceCombat.StarshipLogic.Parts;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.Utility;
using UnityEngine;
using Warhammer.SpaceCombat.Blueprints.Slots;
using Warhammer.SpaceCombat.StarshipLogic.Weapon;

namespace SofiasAISuite.SpaceCombat
{
    public static class OrdnanceAndArcScorer
    {
        /// <summary>
        /// Evaluates Launch Bay Strike Craft deployments (Interceptors, Bombers, Assault Boats),
        /// Torpedo salvo launch corridors, and Shield Strip -> Hull Punish weapon firing sequence.
        /// </summary>
        public static SpaceActionPlan? ScoreBestWeaponOrLaunchAction(
            StarshipEntity ship,
            List<StarshipEntity> enemyShips,
            List<StarshipEntity> enemySoftUnits,
            List<StarshipEntity> alliedShips,
            HashSet<string> usedKeys)
        {
            if (ship?.Hull?.WeaponSlots == null || (enemyShips.Count == 0 && enemySoftUnits.Count == 0))
            {
                return null;
            }

            try
            {
                SpaceActionPlan? best = null;

                for (int w = 0; w < ship.Hull.WeaponSlots.Count; w++)
                {
                    WeaponSlot slot = ship.Hull.WeaponSlots[w];
                    AbilityData? data = slot?.ActiveAbility?.Data;
                    if (data == null || data.Blueprint == null || !data.IsAvailable)
                    {
                        continue;
                    }

                    string bpName = data.Blueprint.name ?? string.Empty;
                    bool isLaunchBay = IsLaunchBayAbility(bpName);
                    bool isTorpedo = IsTorpedoAbility(bpName);
                    bool isBroadside = slot!.Type == WeaponSlotType.Port || slot.Type == WeaponSlotType.Starboard;
                    bool isLanceOrProw = slot.Type == WeaponSlotType.Prow || slot.Type == WeaponSlotType.Dorsal;

                    // 1. Launch Bay Strike Craft: deploy early!
                    if (isLaunchBay)
                    {
                        bool isInterceptor = bpName.IndexOf("Interceptor", StringComparison.OrdinalIgnoreCase) >= 0
                                             || bpName.IndexOf("Fury", StringComparison.OrdinalIgnoreCase) >= 0;

                        List<StarshipEntity> targetPool = (isInterceptor && enemySoftUnits.Count > 0) ? enemySoftUnits : enemyShips;
                        for (int t = 0; t < targetPool.Count; t++)
                        {
                            var target = new TargetWrapper(targetPool[t]);
                            if (!data.CanTarget(target)) continue;
                            if (usedKeys.Contains(BridgePostEvaluator.BuildDedupKey(data, target))) continue;

                            float score = isInterceptor && enemySoftUnits.Count > 0 ? 115f : 105f;
                            if (best == null || score > best.Score)
                            {
                                best = new SpaceActionPlan
                                {
                                    Ability = data,
                                    Target = target,
                                    Score = score,
                                    Summary = $"{ship.CharacterName} -> Launch {data.Name} at {targetPool[t].CharacterName}"
                                };
                            }
                        }
                        continue;
                    }

                    // 2. Torpedoes: verify clean forward corridor (no allied ship immediately in front)
                    if (isTorpedo)
                    {
                        if (HasAllyInForwardCorridor(ship, alliedShips))
                        {
                            continue;
                        }
                    }

                    // 3. Standard Weapons & Torpedoes: Shield Strip -> Hull Punish sequencing
                    for (int e = 0; e < enemyShips.Count; e++)
                    {
                        StarshipEntity enemy = enemyShips[e];
                        var target = new TargetWrapper(enemy);
                        if (!data.CanTarget(target))
                        {
                            continue;
                        }

                        if (usedKeys.Contains(BridgePostEvaluator.BuildDedupKey(data, target)))
                        {
                            continue;
                        }

                        // Inspect enemy's shield quadrant facing our flagship
                        StarshipSectorShieldsType enemyFacing = StarshipNavigator.ComputeFacingQuadrant(
                            enemy.Position, enemy.Orientation, ship.Position);
                        int enemyShieldHp = enemy.Shields?.GetCurrentShields(enemyFacing) ?? 0;
                        bool shieldDown = enemyShieldHp <= 0;

                        float score = 60f;
                        if (!shieldDown)
                        {
                            // Shield Strip phase: prioritize Dorsal/Prow multi-shot/lance shield strippers first
                            score += isLanceOrProw ? 35f : (isTorpedo ? -25f : 10f);
                        }
                        else
                        {
                            // Hull Punish phase: unleash heavy Broadsides, Torpedoes, and finishers into exposed hull
                            score += isBroadside ? 50f : (isTorpedo ? 45f : 30f);
                            score += (100f - BridgePostEvaluator.GetHullPercent(enemy)) * 0.4f;
                        }

                        if (best == null || score > best.Score)
                        {
                            string shieldStatus = shieldDown ? "Shields Down" : $"Shield={enemyShieldHp}";
                            best = new SpaceActionPlan
                            {
                                Ability = data,
                                Target = target,
                                Score = score,
                                Summary = $"{ship.CharacterName} -> {slot.Type} {data.Name} on {enemy.CharacterName} [{shieldStatus}]"
                            };
                        }
                    }
                }

                return best;
            }
            catch (Exception ex)
            {
                Main.Error($"OrdnanceAndArcScorer.ScoreBestWeaponOrLaunchAction({ship.CharacterName})", ex);
                return null;
            }
        }

        /// <summary>
        /// Lightweight chase/intercept/detonate routine for player-controlled Strike Craft or Torpedo tokens.
        /// </summary>
        public static SpaceActionPlan? PlanSoftUnitAction(
            StarshipEntity softUnit,
            List<StarshipEntity> enemyShips,
            List<StarshipEntity> enemySoftUnits,
            HashSet<string> usedKeys)
        {
            List<StarshipEntity> targets = enemyShips.Count > 0 ? enemyShips : enemySoftUnits;
            if (targets.Count == 0)
            {
                return SpaceActionPlan.End("No targets for soft unit");
            }

            // Pick closest enemy
            StarshipEntity closest = targets[0];
            float bestDist = Vector3.Distance(softUnit.Position, closest.Position);
            for (int i = 1; i < targets.Count; i++)
            {
                float d = Vector3.Distance(softUnit.Position, targets[i].Position);
                if (d < bestDist)
                {
                    bestDist = d;
                    closest = targets[i];
                }
            }

            // Try any available attack/detonate ability first
            if (softUnit.Abilities?.Enumerable != null)
            {
                foreach (Ability ab in softUnit.Abilities.Enumerable)
                {
                    AbilityData? data = ab?.Data;
                    if (data == null || !data.IsAvailable) continue;
                    var target = new TargetWrapper(closest);
                    if (data.CanTarget(target) && !usedKeys.Contains(BridgePostEvaluator.BuildDedupKey(data, target)))
                    {
                        return new SpaceActionPlan
                        {
                            Ability = data,
                            Target = target,
                            Score = 100f,
                            Summary = $"Strike/Torpedo {softUnit.CharacterName} -> {data.Name} on {closest.CharacterName}"
                        };
                    }
                }
            }

            // Otherwise move toward closest enemy
            StarshipMoveCandidate? move = StarshipNavigator.FindBestMoveEndpoint(softUnit, targets, enemySoftUnits);
            if (move != null && Vector3.Distance(softUnit.Position, move.Position) > 1f)
            {
                return new SpaceActionPlan
                {
                    IsMove = true,
                    MoveDestination = move.Position,
                    Score = 50f,
                    Summary = $"Strike/Torpedo {softUnit.CharacterName} -> Intercepting {closest.CharacterName}"
                };
            }

            return SpaceActionPlan.End("Soft unit turn complete");
        }

        private static bool IsLaunchBayAbility(string bpName)
        {
            return bpName.IndexOf("Fighter", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Bomber", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Interceptor", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("AssaultBoat", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Launch", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsTorpedoAbility(string bpName)
        {
            return bpName.IndexOf("Torpedo", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasAllyInForwardCorridor(StarshipEntity ship, List<StarshipEntity> alliedShips)
        {
            for (int i = 0; i < alliedShips.Count; i++)
            {
                StarshipEntity ally = alliedShips[i];
                if (ally == null || ally == ship) continue;

                float distHex = Vector3.Distance(ship.Position, ally.Position) / 4.5f;
                if (distHex <= 4.5f)
                {
                    StarshipSectorShieldsType quad = StarshipNavigator.ComputeFacingQuadrant(ship.Position, ship.Orientation, ally.Position);
                    if (quad == StarshipSectorShieldsType.Fore)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
