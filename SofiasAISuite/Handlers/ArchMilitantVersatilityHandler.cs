using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;

namespace SofiasAISuite.Handlers
{
    public enum AttackCategory
    {
        None = 0,
        SingleRanged,
        BurstOrAoeRanged,
        SingleMelee,
        AoeMelee
    }

    /// <summary>
    /// Tracks the last attack category used per Arch-Militant and awards a significant bonus
    /// to a different attack category to build Versatility stacks automatically.
    /// </summary>
    public sealed class ArchMilitantVersatilityHandler : IMechanicHandler
    {
        private static readonly Dictionary<string, AttackCategory> LastAttackByUnit = new Dictionary<string, AttackCategory>();

        public string Name => "ArchMilitantVersatility";

        public static void RecordAttackUsed(BaseUnitEntity unit, AbilityData ability)
        {
            if (unit == null || ability?.Blueprint == null || !ability.Blueprint.IsWeaponAbility)
            {
                return;
            }

            AttackCategory cat = ClassifyAttack(ability);
            if (cat != AttackCategory.None && !string.IsNullOrEmpty(unit.UniqueId))
            {
                LastAttackByUnit[unit.UniqueId] = cat;
            }
        }

        public bool AppliesTo(BaseUnitEntity unit)
        {
            if (unit?.Progression == null)
            {
                return false;
            }

            foreach (var (bp, _) in unit.Progression.AllCareerPaths)
            {
                string name = bp?.name ?? string.Empty;
                if (name.IndexOf("ArchMilitant", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Arch-Militant", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public void ModifyActionScores(HandlerTurnContext ctx, List<ScoredAction> candidates)
        {
            AttackCategory lastCat = AttackCategory.None;
            if (!string.IsNullOrEmpty(ctx.Unit.UniqueId))
            {
                LastAttackByUnit.TryGetValue(ctx.Unit.UniqueId, out lastCat);
            }

            if (lastCat == AttackCategory.None)
            {
                return;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                ScoredAction sc = candidates[i];
                if (sc.IsBlocked || sc.Action.Kind != ActionKind.UseAbility || sc.Action.Ability?.Blueprint == null)
                {
                    continue;
                }

                if (!sc.Action.Ability.Blueprint.IsWeaponAbility)
                {
                    continue;
                }

                AttackCategory cat = ClassifyAttack(sc.Action.Ability);
                if (cat != AttackCategory.None && cat != lastCat)
                {
                    sc.Action.Score += 35f;
                }
            }
        }

        private static AttackCategory ClassifyAttack(AbilityData ability)
        {
            bool isMelee = ability.Weapon?.Blueprint?.IsMelee ?? false;
            bool isAoeOrBurst = ability.IsBurstAttack || ability.GetPatternSettings() != null;

            if (isMelee)
            {
                return isAoeOrBurst ? AttackCategory.AoeMelee : AttackCategory.SingleMelee;
            }

            return isAoeOrBurst ? AttackCategory.BurstOrAoeRanged : AttackCategory.SingleRanged;
        }
    }
}
