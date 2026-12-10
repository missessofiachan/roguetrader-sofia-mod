using System.Collections.Generic;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase3_SpatialAndFriendlyFireTests
    {
        [Fact]
        public void ThreatMap_PrefersFullOverHalfOverExposed_PenalizesHazards_AndValidates2x2Footprint()
        {
            var exposed = new TileSnapshot { X = 0, Y = 0, CoverVsRanged = CoverLevel.None };
            var half = new TileSnapshot { X = 1, Y = 0, CoverVsRanged = CoverLevel.Half };
            var full = new TileSnapshot { X = 2, Y = 0, CoverVsRanged = CoverLevel.Full };
            var hazard = new TileSnapshot { X = 3, Y = 0, CoverVsRanged = CoverLevel.Full, InHazard = true };
            var blocked2x2 = new TileSnapshot { X = 4, Y = 0, CoverVsRanged = CoverLevel.Full, FootprintClear = false };

            Assert.True(ThreatMapScorer.ScoreTile(full, isMeleeRole: false) > ThreatMapScorer.ScoreTile(half, isMeleeRole: false));
            Assert.True(ThreatMapScorer.ScoreTile(half, isMeleeRole: false) > ThreatMapScorer.ScoreTile(exposed, isMeleeRole: false));
            Assert.True(ThreatMapScorer.ScoreTile(hazard, isMeleeRole: false) < ThreatMapScorer.ScoreTile(exposed, isMeleeRole: false));
            Assert.Equal(float.MinValue, ThreatMapScorer.ScoreTile(blocked2x2, isMeleeRole: true));
        }

        [Fact]
        public void ThreatMap_PenalizesMeleeEngagementForRanged_RewardsForMeleeTank()
        {
            var engaged = new TileSnapshot { X = 1, Y = 1, AdjacentToEnemy = true };
            var safe = new TileSnapshot { X = 2, Y = 1, AdjacentToEnemy = false };

            Assert.True(ThreatMapScorer.ScoreTile(engaged, isMeleeRole: false) < ThreatMapScorer.ScoreTile(safe, isMeleeRole: false));
            Assert.True(ThreatMapScorer.ScoreTile(engaged, isMeleeRole: true) > ThreatMapScorer.ScoreTile(safe, isMeleeRole: true));
        }

        [Fact]
        public void FriendlyFire_BlocksAllyHits_AllowsWhenEnabled_AndFindsStepAsideLane()
        {
            var settings = new CoreSettings { AllowFriendlyFire = false };
            var units = new List<(int X, int Y, bool IsEnemy)>
            {
                (1, 0, false), // Ally blocking corridor
                (3, 0, true),  // Enemy 1
                (4, 0, true)   // Enemy 2
            };

            var blockedPattern = new[] { (1, 0), (2, 0), (3, 0), (4, 0) };
            var evalBlocked = FriendlyFireEngine.Evaluate(blockedPattern, units, settings);
            Assert.False(evalBlocked.IsAllowed);
            Assert.Equal(1, evalBlocked.AlliesHit);

            settings.AllowFriendlyFire = true;
            Assert.True(FriendlyFireEngine.Evaluate(blockedPattern, units, settings).IsAllowed);

            // Step-aside search with AllowFriendlyFire = false
            settings.AllowFriendlyFire = false;
            var tiles = new List<TileSnapshot>
            {
                new TileSnapshot { X = 0, Y = 0, MpCost = 0f },
                new TileSnapshot { X = 0, Y = 1, MpCost = 1f } // Stepping to Y=1 avoids ally at (1,0)
            };

            var stepTile = FriendlyFireEngine.FindStepAsideTile(
                tiles,
                t => t.Y == 1 ? new[] { (2, 1), (3, 0), (4, 0) } : blockedPattern,
                units,
                settings);

            Assert.NotNull(stepTile);
            Assert.Equal(1, stepTile!.Y);
        }
    }
}
