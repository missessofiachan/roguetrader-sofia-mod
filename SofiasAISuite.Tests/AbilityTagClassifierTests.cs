using SofiasAISuite.Core.Brain;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class AbilityTagClassifierTests
    {
        [Fact]
        public void MixedEffectsAreRetainedAndIncompleteEvidenceIsFlagged()
        {
            var tags = AbilityTagClassifier.Classify(
                new[] { AbilityTag.Heal, AbilityTag.InjuryRemoval, AbilityTag.Heal },
                effectsFullyKnown: false);

            Assert.Equal(3, tags.Count);
            Assert.Contains(AbilityTag.Heal, tags);
            Assert.Contains(AbilityTag.InjuryRemoval, tags);
            Assert.Contains(AbilityTag.Unclassified, tags);
        }

        [Fact]
        public void EmptyEvidenceIsUnclassifiedEvenWhenInspectionCompleted()
        {
            var tags = AbilityTagClassifier.Classify(System.Array.Empty<AbilityTag>(), effectsFullyKnown: true);
            Assert.Single(tags);
            Assert.Contains(AbilityTag.Unclassified, tags);
        }

        [Fact]
        public void HealingWithDirectDamageIsNotDiscardedAsHealingOnly()
        {
            var mixed = AbilityTagClassifier.Classify(
                new[] { AbilityTag.Heal, AbilityTag.DirectDamage }, effectsFullyKnown: false);
            var heal = AbilityTagClassifier.Classify(new[] { AbilityTag.Heal }, effectsFullyKnown: false);

            Assert.False(AbilityTagClassifier.HasHealingWithoutKnownDamage(mixed));
            Assert.True(AbilityTagClassifier.HasHealingWithoutKnownDamage(heal));
        }
    }
}
