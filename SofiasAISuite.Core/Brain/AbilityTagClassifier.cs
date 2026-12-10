using System;
using System.Collections.Generic;

namespace SofiasAISuite.Core.Brain
{
    public enum AbilityTag
    {
        Unclassified,
        DirectDamage,
        Heal,
        InjuryRemoval,
        WoundRemoval,
        TraumaRemoval,
        ApplyFact,
        DotApplication,
        DotDamageTrigger,
        ForcedMovement,
        PotentialSelfDamage,
        ExtraTurn,
        ResourceMechanic,
        ResourceSpendConfigured,
        VeilChange
    }

    public static class AbilityTagClassifier
    {
        public static HashSet<AbilityTag> Classify(IEnumerable<AbilityTag> evidence, bool effectsFullyKnown)
        {
            if (evidence == null) throw new ArgumentNullException(nameof(evidence));

            var tags = new HashSet<AbilityTag>(evidence);
            if (!effectsFullyKnown || tags.Count == 0)
                tags.Add(AbilityTag.Unclassified);
            return tags;
        }

        public static bool HasHealingWithoutKnownDamage(HashSet<AbilityTag> tags)
        {
            if (tags == null) throw new ArgumentNullException(nameof(tags));
            return tags.Contains(AbilityTag.Heal) && !tags.Contains(AbilityTag.DirectDamage);
        }
    }
}
