using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Logic
{
    public static class ThreatMapScorer
    {
        public static float ScoreTile(TileSnapshot tile, bool isMeleeRole, bool isReserved = false, bool isHotFiringLane = false)
        {
            if (!tile.FootprintClear || isReserved)
            {
                return float.MinValue;
            }

            float score = 0f;

            // Cover value
            float cover = tile.CoverVsRanged switch
            {
                CoverLevel.Full => 30f,
                CoverLevel.Half => 15f,
                CoverLevel.Invisible => 20f,
                _ => 0f
            };
            score += isMeleeRole ? cover * 0.4f : cover;

            // Hazard & hot firing lane penalties
            if (tile.InHazard) score -= 120f;
            if (isHotFiringLane) score -= 90f;

            // AoO / Melee engagement
            if (tile.AdjacentToEnemy)
            {
                score += isMeleeRole ? 25f : -40f;
            }

            // LoS
            score += tile.HasLosToEnemy ? 25f : -15f;

            // Slight MP cost tiebreaker
            score -= tile.MpCost * 0.5f;
            return score;
        }

        public static TileSnapshot? PickBestTile(List<TileSnapshot> tiles, bool isMeleeRole)
        {
            return tiles
                .Where(t => t.FootprintClear)
                .OrderByDescending(t => ScoreTile(t, isMeleeRole))
                .FirstOrDefault();
        }
    }

    public sealed class FriendlyFireEvalResult
    {
        public int EnemiesHit { get; set; }
        public int AlliesHit { get; set; }
        public bool IsAllowed { get; set; }
    }

    public static class FriendlyFireEngine
    {
        public static FriendlyFireEvalResult Evaluate(
            IEnumerable<(int X, int Y)> patternCells,
            List<(int X, int Y, bool IsEnemy)> units,
            CoreSettings settings)
        {
            var cellSet = new HashSet<(int, int)>(patternCells);
            int enemiesHit = 0;
            int alliesHit = 0;

            foreach (var u in units)
            {
                if (cellSet.Contains((u.X, u.Y)))
                {
                    if (u.IsEnemy) enemiesHit++;
                    else alliesHit++;
                }
            }

            bool allowed = alliesHit == 0 || settings.AllowFriendlyFire;
            return new FriendlyFireEvalResult
            {
                EnemiesHit = enemiesHit,
                AlliesHit = alliesHit,
                IsAllowed = allowed
            };
        }

        public static TileSnapshot? FindStepAsideTile(
            List<TileSnapshot> reachableTiles,
            Func<TileSnapshot, IEnumerable<(int X, int Y)>> projectPatternFromTile,
            List<(int X, int Y, bool IsEnemy)> units,
            CoreSettings settings,
            float maxStepMp = 3f)
        {
            TileSnapshot? best = null;
            int bestEnemies = 0;

            foreach (TileSnapshot tile in reachableTiles)
            {
                if (tile.MpCost <= 0f || tile.MpCost > maxStepMp || !tile.FootprintClear) continue;

                var eval = Evaluate(projectPatternFromTile(tile), units, settings);
                if (eval.IsAllowed && eval.EnemiesHit > bestEnemies)
                {
                    bestEnemies = eval.EnemiesHit;
                    best = tile;
                }
            }

            return best;
        }
    }
}
