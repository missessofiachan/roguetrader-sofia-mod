using SofiasAISuite.Core.Brain;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class AbilityOpportunityLedgerTests
    {
        [Fact]
        public void ReportsOnlyObservedUnusedAbilitiesAndTheirMostFrequentRejection()
        {
            var ledger = new AbilityOpportunityLedger();
            ledger.Observe("u", "Officer", "a", "Mark");
            ledger.Reject("u", "Officer", "a", "Mark", "Range");
            ledger.Reject("u", "Officer", "a", "Mark", "Friendly fire");
            ledger.Reject("u", "Officer", "a", "Mark", "Friendly fire");
            ledger.Observe("u", "Officer", "b", "Shot");
            ledger.MarkExecutionStarted("u", "Officer", "b", "Shot");
            ledger.Reject("u", "Officer", "c", "Unobserved", "Range");

            var missed = Assert.Single(ledger.GetMissed());
            Assert.Equal("Mark", missed.AbilityName);
            Assert.Equal("Friendly fire", missed.Reason);
            Assert.Equal(2, missed.RejectionCount);
            ledger.Clear();
            Assert.Empty(ledger.GetMissed());
        }

        [Fact]
        public void CastBeforeObservationIsNotReportedAsUnused()
        {
            var ledger = new AbilityOpportunityLedger();
            ledger.MarkExecutionStarted("u", "Unit", "a", "Ability");
            ledger.Observe("u", "Unit", "a", "Ability");
            Assert.Empty(ledger.GetMissed());
        }

        [Fact]
        public void UnknownEffectsAreReportedAlongsideTheLeadingRejection()
        {
            var ledger = new AbilityOpportunityLedger();
            ledger.Observe("u", "Unit", "a", "Ability", hasUnknownEffects: true);
            ledger.Reject("u", "Unit", "a", "Ability", "Range");

            var missed = Assert.Single(ledger.GetMissed());
            Assert.True(missed.HasUnknownEffects);
            Assert.Equal("Range", missed.Reason);
        }
    }
}
