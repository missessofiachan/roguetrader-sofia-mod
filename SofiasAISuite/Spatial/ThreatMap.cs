using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SofiasAISuite.Concurrency;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.Pathfinding;
using Kingmaker.View;
using Kingmaker.View.Covers;
using Pathfinding;
using UnityEngine;

namespace SofiasAISuite.Spatial
{
    public enum RangeBand
    {
        Melee,
        PointBlank,
        MidRange,
        LongRange
    }

    public sealed class TileScore
    {
        public CustomGridNodeBase Node { get; }
        public Vector3 Position { get; }
        public float MpCost { get; }
        public float CoverScore { get; set; }
        public float HazardPenalty { get; set; }
        public float AoOScore { get; set; }
        public float RangeAndLosScore { get; set; }
        public float TotalScore => CoverScore + HazardPenalty + AoOScore + RangeAndLosScore - (MpCost * 0.5f);

        public TileScore(CustomGridNodeBase node, Vector3 position, float mpCost)
        {
            Node = node;
            Position = position;
            MpCost = mpCost;
        }
    }

    public sealed class ThreatMap
    {
        public BaseUnitEntity Unit { get; }
        public RangeBand PreferredRangeBand { get; }
        public List<TileScore> Tiles { get; } = new List<TileScore>();
        public TileScore? BestTile => Tiles.Count > 0 ? Tiles[0] : null;

        private ThreatMap(BaseUnitEntity unit, RangeBand rangeBand)
        {
            Unit = unit;
            PreferredRangeBand = rangeBand;
        }

        public static ThreatMap Build(BaseUnitEntity unit, float? overrideMaxMp = null)
        {
            RangeBand rangeBand = DetectRangeBand(unit);
            var map = new ThreatMap(unit, rangeBand);

            try
            {
                float maxMp = overrideMaxMp ?? (unit.CombatState?.ActionPointsBlue ?? 0f);
                List<BaseUnitEntity> enemies = GetLivingEnemies(unit);
                List<AreaEffectEntity> hazards = GetActiveAreaEffects();

                // Gather reachable standable nodes
                var candidateNodes = new Dictionary<CustomGridNodeBase, (Vector3 pos, float mp)>();

                CustomGridNodeBase? currentNode = unit.CurrentUnwalkableNode ?? (CustomGridNodeBase?)ObstacleAnalyzer.GetNearestNode(unit.Position).node;
                if (currentNode != null)
                {
                    candidateNodes[currentNode] = (unit.Position, 0f);
                }

                if (maxMp > 0.1f && unit.MovementAgent != null)
                {
                    WarhammerPathPlayer path = PathfindingService.Instance.ConstructWhPlayerPath(
                        unit.MovementAgent,
                        unit.Position,
                        maxMp,
                        destination: null,
                        targetEntity: null,
                        ignoreThreateningAreaCost: false,
                        ignoreBlockers: false);

                    PathfindingService.Instance.FindPath_Blocking(path, new PathfindingService.Options());

                    if (path?.CalculatedPath != null)
                    {
                        foreach (WarhammerPathPlayerCell cell in path.CalculatedPath)
                        {
                            if (!cell.IsCanStand || cell.Length > maxMp)
                            {
                                continue;
                            }

                            if (cell.Node is CustomGridNodeBase gridNode && !candidateNodes.ContainsKey(gridNode))
                            {
                                if (IsFootprintSafe(unit, gridNode))
                                {
                                    candidateNodes[gridNode] = (cell.Position, cell.Length);
                                }
                            }
                        }
                    }
                }

                bool isMeleeRole = rangeBand == RangeBand.Melee;

                foreach (KeyValuePair<CustomGridNodeBase, (Vector3 pos, float mp)> kvp in candidateNodes)
                {
                    CustomGridNodeBase node = kvp.Key;
                    if (kvp.Value.mp > 0.01f && WaveReservationLedger.IsFootprintReserved(unit, node))
                    {
                        continue; // Already claimed by another ally in the active concurrent wave
                    }

                    var score = new TileScore(node, kvp.Value.pos, kvp.Value.mp);

                    score.HazardPenalty = EvaluateHazardPenalty(node, hazards);
                    if (WaveReservationLedger.IsHotFiringLane(node))
                    {
                        score.HazardPenalty -= 90f; // Avoid sprinting into live allied gunfire
                    }
                    score.CoverScore = EvaluateCoverScore(unit, node, enemies, isMeleeRole);
                    score.AoOScore = EvaluateAoOScore(unit, node, enemies, isMeleeRole);
                    score.RangeAndLosScore = EvaluateRangeAndLosScore(unit, node, enemies, rangeBand);

                    map.Tiles.Add(score);
                }

                map.Tiles.Sort((a, b) => b.TotalScore.CompareTo(a.TotalScore));
            }
            catch (Exception ex)
            {
                Main.Error($"ThreatMap.Build({unit.CharacterName})", ex);
            }

            return map;
        }

        public void LogTopCandidates(int count = 3)
        {
            if (Main.Settings == null || !Main.Settings.VerboseLogging || Tiles.Count == 0)
            {
                return;
            }

            int take = Math.Min(count, Tiles.Count);
            var sb = new StringBuilder();
            sb.AppendLine($"[ThreatMap] Top {take} tiles for {Unit.CharacterName} (Role={PreferredRangeBand}, Evaluated={Tiles.Count}):");

            for (int i = 0; i < take; i++)
            {
                TileScore t = Tiles[i];
                sb.AppendLine($"  #{i + 1}: Pos=({t.Position.x:F1},{t.Position.z:F1}) MP={t.MpCost:F1} Total={t.TotalScore:F1} " +
                              $"[Cover={t.CoverScore:F1}, LoS/Range={t.RangeAndLosScore:F1}, AoO={t.AoOScore:F1}, Hazard={t.HazardPenalty:F1}]");
            }

            Main.LogVerbose(sb.ToString());
        }

        public static RangeBand DetectRangeBand(BaseUnitEntity unit)
        {
            ItemEntityWeapon? weapon = unit.GetFirstWeapon();
            if (weapon == null || weapon.Blueprint == null)
            {
                return RangeBand.Melee;
            }

            if (weapon.Blueprint.IsMelee)
            {
                return RangeBand.Melee;
            }

            int range = weapon.Blueprint.WarhammerMaxDistance;
            if (range <= 5)
            {
                return RangeBand.PointBlank;
            }

            if (range >= 14)
            {
                return RangeBand.LongRange;
            }

            return RangeBand.MidRange;
        }

        public static bool IsFootprintSafe(BaseUnitEntity unit, CustomGridNodeBase node)
        {
            if (node == null || !node.Walkable)
            {
                return false;
            }

            IntRect size = unit.SizeRect;
            if (size.Width <= 1 && size.Height <= 1)
            {
                return true;
            }

            // Validate multi-tile footprint (e.g., 2x2 units like Ulfar or large familiars)
            NodeList occupied = GridAreaHelper.GetNodes(node, size);
            if (unit.MovementAgent?.Blocker != null && WarhammerBlockManager.Instance != null)
            {
                if (WarhammerBlockManager.Instance.NodeContainsAnyExcept(in occupied, unit.MovementAgent.Blocker))
                {
                    return false;
                }
            }

            return true;
        }

        private static float EvaluateHazardPenalty(CustomGridNodeBase node, List<AreaEffectEntity> hazards)
        {
            float penalty = 0f;
            for (int i = 0; i < hazards.Count; i++)
            {
                AreaEffectEntity effect = hazards[i];
                if (effect != null && effect.Contains(node))
                {
                    penalty -= 120f;
                }
            }
            return penalty;
        }

        private static float EvaluateCoverScore(BaseUnitEntity unit, CustomGridNodeBase node, List<BaseUnitEntity> enemies, bool isMeleeRole)
        {
            if (enemies.Count == 0)
            {
                return 0f;
            }

            float totalCover = 0f;
            int rangedEnemies = 0;

            for (int i = 0; i < enemies.Count; i++)
            {
                BaseUnitEntity enemy = enemies[i];
                ItemEntityWeapon? enemyWeapon = enemy.GetFirstWeapon();
                bool enemyIsRanged = enemyWeapon == null || !enemyWeapon.Blueprint.IsMelee;
                if (!enemyIsRanged)
                {
                    continue;
                }

                CustomGridNodeBase? enemyNode = enemy.CurrentUnwalkableNode ?? (CustomGridNodeBase?)ObstacleAnalyzer.GetNearestNode(enemy.Position).node;
                if (enemyNode == null)
                {
                    continue;
                }

                rangedEnemies++;
                LosCalculations.CoverType cover = LosCalculations.GetWarhammerLos(enemyNode, enemy.SizeRect, node, unit.SizeRect);
                switch (cover)
                {
                    case LosCalculations.CoverType.Full:
                        totalCover += 30f;
                        break;
                    case LosCalculations.CoverType.Half:
                        totalCover += 15f;
                        break;
                    case LosCalculations.CoverType.Invisible:
                        totalCover += 20f;
                        break;
                }
            }

            if (rangedEnemies == 0)
            {
                return 0f;
            }

            float avgCover = totalCover / rangedEnemies;
            return isMeleeRole ? avgCover * 0.4f : avgCover;
        }

        private static float EvaluateAoOScore(BaseUnitEntity unit, CustomGridNodeBase node, List<BaseUnitEntity> enemies, bool isMeleeRole)
        {
            float score = 0f;
            Vector3 tilePos = node.Vector3Position;

            for (int i = 0; i < enemies.Count; i++)
            {
                BaseUnitEntity enemy = enemies[i];
                float distTiles = Vector3.Distance(tilePos, enemy.Position) / 1.35f;

                if (distTiles <= 1.6f)
                {
                    if (isMeleeRole)
                    {
                        // Melee units want to lock down enemy ranged shooters
                        ItemEntityWeapon? enemyWeapon = enemy.GetFirstWeapon();
                        bool enemyIsRanged = enemyWeapon != null && !enemyWeapon.Blueprint.IsMelee;
                        score += enemyIsRanged ? 25f : 10f;
                    }
                    else
                    {
                        // Ranged/support units strongly avoid melee engagement / AoO zones
                        score -= 40f;
                    }
                }
            }

            return score;
        }

        private static float EvaluateRangeAndLosScore(BaseUnitEntity unit, CustomGridNodeBase node, List<BaseUnitEntity> enemies, RangeBand rangeBand)
        {
            if (enemies.Count == 0)
            {
                return 0f;
            }

            float bestTargetScore = -20f;
            Vector3 tilePos = node.Vector3Position;

            for (int i = 0; i < enemies.Count; i++)
            {
                BaseUnitEntity enemy = enemies[i];
                CustomGridNodeBase? enemyNode = enemy.CurrentUnwalkableNode ?? (CustomGridNodeBase?)ObstacleAnalyzer.GetNearestNode(enemy.Position).node;
                if (enemyNode == null)
                {
                    continue;
                }

                float distTiles = Vector3.Distance(tilePos, enemy.Position) / 1.35f;
                bool hasLos = LosCalculations.HasLos(node, unit.SizeRect, enemyNode, enemy.SizeRect);

                float targetScore = 0f;
                if (rangeBand == RangeBand.Melee)
                {
                    if (distTiles <= 1.6f)
                    {
                        targetScore = 45f;
                    }
                    else
                    {
                        targetScore = Math.Max(-10f, 30f - distTiles * 2.5f);
                    }
                }
                else
                {
                    if (!hasLos)
                    {
                        targetScore = -15f;
                    }
                    else
                    {
                        targetScore = 25f;
                        switch (rangeBand)
                        {
                            case RangeBand.PointBlank:
                                targetScore += (distTiles >= 1.5f && distTiles <= 4.5f) ? 20f : -Math.Abs(distTiles - 3f) * 2f;
                                break;
                            case RangeBand.MidRange:
                                targetScore += (distTiles >= 4f && distTiles <= 10f) ? 18f : -Math.Abs(distTiles - 7f) * 1.5f;
                                break;
                            case RangeBand.LongRange:
                                targetScore += (distTiles >= 8f && distTiles <= 18f) ? 22f : -Math.Abs(distTiles - 12f) * 1.5f;
                                break;
                        }
                    }
                }

                if (targetScore > bestTargetScore)
                {
                    bestTargetScore = targetScore;
                }
            }

            return bestTargetScore;
        }

        public static List<BaseUnitEntity> GetLivingEnemies(BaseUnitEntity unit)
        {
            var enemies = new List<BaseUnitEntity>();
            if (Game.Instance?.State?.AllBaseAwakeUnits == null)
            {
                return enemies;
            }

            foreach (BaseUnitEntity other in Game.Instance.State.AllBaseAwakeUnits)
            {
                if (other == null || !other.IsInGame || !other.IsInCombat || other.LifeState.IsDead || other is StarshipEntity)
                {
                    continue;
                }

                if (unit.CombatGroup.IsEnemy(other))
                {
                    enemies.Add(other);
                }
            }

            return enemies;
        }

        private static List<AreaEffectEntity> GetActiveAreaEffects()
        {
            var list = new List<AreaEffectEntity>();
            if (Game.Instance?.State?.AreaEffects == null)
            {
                return list;
            }

            foreach (AreaEffectEntity effect in Game.Instance.State.AreaEffects)
            {
                if (effect != null && effect.IsInGame)
                {
                    list.Add(effect);
                }
            }

            return list;
        }
    }
}
