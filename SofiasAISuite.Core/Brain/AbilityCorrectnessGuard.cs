namespace SofiasAISuite.Core.Brain
{
    public static class AbilityCorrectnessGuard
    {
        public static bool IsRedundantBuff(bool ignoresDuplicate, int remainingRounds, bool hasIndependentEffects)
        {
            return ignoresDuplicate && remainingRounds >= 1 && !hasIndependentEffects;
        }

        public static bool HelpsPatient(bool healsHp, bool healsWounds, bool missingHp, bool hasWounds)
            => (healsHp && missingHp) || (healsWounds && hasWounds);

        public static bool IsWastefulArmorShred(int armor, float hpPercent)
            => armor <= 0 || hpPercent <= 15f;

        public static bool CanPayHpCost(int currentHp, int maxHp, int? cost, int floorPercent)
            => maxHp > 0 && cost.HasValue && cost.Value >= 0
                && currentHp - (long)cost.Value > 0
                && (currentHp - (long)cost.Value) * 100 >= (long)maxHp * floorPercent;
    }
}
