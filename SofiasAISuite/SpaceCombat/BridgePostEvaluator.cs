using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.SpaceCombat.StarshipLogic.Parts;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.Utility;
using Warhammer.SpaceCombat.StarshipLogic.Posts;

namespace SofiasAISuite.SpaceCombat
{
    public enum SpaceTacticalStance
    {
        Balanced = 0,
        BroadsideBrawler,
        LongRangeSniper,
        CarrierKiter
    }

    public enum BridgePostWindow
    {
        PreMovement,
        PreFire,
        PostMovementDefensive
    }

    public sealed class SpaceActionPlan
    {
        public bool IsMove { get; set; }
        public bool IsEndTurn { get; set; }
        public AbilityData? Ability { get; set; }
        public TargetWrapper? Target { get; set; }
        public UnityEngine.Vector3 MoveDestination { get; set; }
        public float Score { get; set; }
        public string Summary { get; set; } = string.Empty;

        public static SpaceActionPlan End(string reason) => new SpaceActionPlan
        {
            IsEndTurn = true,
            Summary = reason
        };
    }

    public static class BridgePostEvaluator
    {
        public static SpaceActionPlan? EvaluateWindow(
            StarshipEntity ship,
            BridgePostWindow window,
            List<StarshipEntity> enemyShips,
            HashSet<string> usedKeys)
        {
            if (ship?.Hull?.Posts == null)
            {
                return null;
            }

            try
            {
                float hullPct = GetHullPercent(ship);
                bool hasCollapsedShield = HasCollapsedShield(ship);
                int repairThreshold = Main.Settings?.SpaceRepairThresholdPercent ?? 65;

                SpaceActionPlan? best = null;

                // 1. Dynamically discover all unlocked abilities across every staffed Bridge Post
                for (int i = 0; i < ship.Hull.Posts.Count; i++)
                {
                    Post post = ship.Hull.Posts[i];
                    if (post == null || post.NoUnit())
                    {
                        continue;
                    }

                    foreach (Ability ab in post.UnlockedAbilities())
                    {
                        AbilityData? data = ab?.Data;
                        if (data == null || data.Blueprint == null || !data.IsAvailable)
                        {
                            continue;
                        }

                        string bpName = data.Blueprint.name ?? string.Empty;
                        if (!MatchesWindow(post.PostType, bpName, window, hullPct, repairThreshold, hasCollapsedShield))
                        {
                            continue;
                        }

                        TargetWrapper? target = ResolveTarget(ship, data, enemyShips);
                        if (target == null)
                        {
                            continue;
                        }

                        string dedupKey = BuildDedupKey(data, target);
                        if (usedKeys.Contains(dedupKey))
                        {
                            continue;
                        }

                        float score = ScorePostAbility(post.PostType, bpName, window, hullPct, hasCollapsedShield);
                        if (best == null || score > best.Score)
                        {
                            best = new SpaceActionPlan
                            {
                                Ability = data,
                                Target = target,
                                Score = score,
                                Summary = $"Bridge [{post.PostType}] -> {data.Name}"
                            };
                        }
                    }
                }

                // 2. Voidship Ultimates / Momentum abilities in Window B (PreFire)
                if (window == BridgePostWindow.PreFire && Main.Settings?.AutoUseSpaceUltimates == true && enemyShips.Count >= 2)
                {
                    if (ship.Abilities?.Enumerable != null)
                    {
                        foreach (Ability ab in ship.Abilities.Enumerable)
                        {
                            AbilityData? data = ab?.Data;
                            if (data == null || data.Blueprint == null || !data.IsAvailable)
                            {
                                continue;
                            }

                            if (!data.IsHeroicAct && !data.IsDesperateMeasure)
                            {
                                continue;
                            }

                            TargetWrapper? target = ResolveTarget(ship, data, enemyShips);
                            if (target == null)
                            {
                                continue;
                            }

                            string dedupKey = BuildDedupKey(data, target);
                            if (usedKeys.Contains(dedupKey))
                            {
                                continue;
                            }

                            float score = 130f;
                            if (best == null || score > best.Score)
                            {
                                best = new SpaceActionPlan
                                {
                                    Ability = data,
                                    Target = target,
                                    Score = score,
                                    Summary = $"Voidship Ultimate -> {data.Name}"
                                };
                            }
                        }
                    }
                }

                return best;
            }
            catch (Exception ex)
            {
                Main.Error($"BridgePostEvaluator.EvaluateWindow({ship.CharacterName}, {window})", ex);
                return null;
            }
        }

        private static bool MatchesWindow(
            PostType postType,
            string bpName,
            BridgePostWindow window,
            float hullPct,
            int repairThreshold,
            bool hasCollapsedShield)
        {
            switch (window)
            {
                case BridgePostWindow.PreMovement:
                    // Enginseer repair / shield restart
                    if (bpName.IndexOf("Repair", StringComparison.OrdinalIgnoreCase) >= 0 && hullPct < repairThreshold)
                    {
                        return true;
                    }
                    if (bpName.IndexOf("RestartShield", StringComparison.OrdinalIgnoreCase) >= 0 && hasCollapsedShield)
                    {
                        return true;
                    }
                    // Helmsman maneuverability boosts
                    if (postType == PostType.SupremeCommander || bpName.IndexOf("Swing", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Heading", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("FullAhead", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                    return false;

                case BridgePostWindow.PreFire:
                    if (bpName.IndexOf("Ordnance", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Reload", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Target", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Focused", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Strafe", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Weak", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Warp", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                    return false;

                case BridgePostWindow.PostMovementDefensive:
                    if (bpName.IndexOf("Shield", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Reinforce", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Brace", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }

        private static TargetWrapper? ResolveTarget(StarshipEntity ship, AbilityData data, List<StarshipEntity> enemyShips)
        {
            if (data.CanTargetSelf)
            {
                var self = new TargetWrapper(ship);
                if (data.CanTarget(self))
                {
                    return self;
                }
            }

            if (data.CanTargetEnemies && enemyShips.Count > 0)
            {
                for (int i = 0; i < enemyShips.Count; i++)
                {
                    var enemyTarget = new TargetWrapper(enemyShips[i]);
                    if (data.CanTarget(enemyTarget))
                    {
                        return enemyTarget;
                    }
                }
            }

            return null;
        }

        private static float ScorePostAbility(PostType postType, string bpName, BridgePostWindow window, float hullPct, bool hasCollapsedShield)
        {
            float score = 60f;
            if (window == BridgePostWindow.PreMovement && bpName.IndexOf("Repair", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                score += (100f - hullPct);
            }
            if (hasCollapsedShield && bpName.IndexOf("Shield", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                score += 40f;
            }
            return score;
        }

        public static string BuildDedupKey(AbilityData data, TargetWrapper target)
        {
            string guid = data.Blueprint?.AssetGuid ?? data.Name;
            string tId = target.Entity?.UniqueId ?? $"{target.Point.x:F0},{target.Point.z:F0}";
            return $"{guid}::{tId}";
        }

        public static float GetHullPercent(StarshipEntity ship)
        {
            if (ship?.Health == null || ship.Health.MaxHitPoints <= 0)
            {
                return 100f;
            }
            return (ship.Health.HitPointsLeft * 100f) / ship.Health.MaxHitPoints;
        }

        public static bool HasCollapsedShield(StarshipEntity ship)
        {
            if (ship?.Shields == null)
            {
                return false;
            }

            return ship.Shields.GetCurrentShields(StarshipSectorShieldsType.Fore) <= 0
                || ship.Shields.GetCurrentShields(StarshipSectorShieldsType.Port) <= 0
                || ship.Shields.GetCurrentShields(StarshipSectorShieldsType.Starboard) <= 0
                || ship.Shields.GetCurrentShields(StarshipSectorShieldsType.Aft) <= 0;
        }
    }
}
