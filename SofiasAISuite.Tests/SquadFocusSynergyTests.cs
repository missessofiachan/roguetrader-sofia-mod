using SofiasAISuite.Core.Synergy;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class SquadFocusSynergyTests
    {
        [Fact]
        public void FocusTracksHighestPriorityAndMovesWhenThreatDisappears()
        {
            var board = new SquadBlackboard();
            board.Refresh(new[]
            {
                new SquadThreat { Id = "ordinary", Priority = 2 },
                new SquadThreat { Id = "boss", Priority = 40 }
            });
            Assert.Equal("boss", board.FocusTargetId);
            Assert.Equal(20f, SquadSynergyCoordinator.FocusBonus(board, "boss", 1.25f));
            Assert.Equal(0f, SquadSynergyCoordinator.FocusBonus(board, "ordinary", 1.25f));

            board.Refresh(new[] { new SquadThreat { Id = "ordinary", Priority = 2 } });
            Assert.Equal("ordinary", board.FocusTargetId);
            board.Refresh(System.Array.Empty<SquadThreat>());
            Assert.Null(board.FocusTargetId);
        }

        [Fact]
        public void EqualThreatKeepsFocusAndStrengthCanDisableOrLimitBonus()
        {
            var board = new SquadBlackboard();
            board.Refresh(new[] { new SquadThreat { Id = "second", Priority = 5 } });
            board.Refresh(new[]
            {
                new SquadThreat { Id = "first", Priority = 5 },
                new SquadThreat { Id = "second", Priority = 5 }
            });

            Assert.Equal("second", board.FocusTargetId);
            Assert.Equal(0f, SquadSynergyCoordinator.FocusBonus(board, "second", 0f));
            Assert.Equal(32f, SquadSynergyCoordinator.FocusBonus(board, "second", 3f));
        }

        [Fact]
        public void ExtraTurnSpotlightOnlyBoostsTheCaptainWhenTheyCanDealDamageInSolo()
        {
            Assert.Equal(40f, SquadSynergyCoordinator.ExtraTurnValue(40, false, false, 100));
            Assert.Equal(10f, SquadSynergyCoordinator.ExtraTurnValue(10, true, false, 100));
            Assert.Equal(110f, SquadSynergyCoordinator.ExtraTurnValue(10, true, true, 100));
            Assert.Equal(0f, SquadSynergyCoordinator.ExtraTurnValue(0, true, true, 100));
        }
    }
}
