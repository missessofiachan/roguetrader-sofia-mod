using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;

namespace SofiasAISuite.Handlers
{
    /// <summary>
    /// Handles Void Shadows Bladedancer & Executioner mechanics:
    /// strict HP safety floor on self-damage abilities, DoT application -> detonation sequencing,
    /// and Death from Above kill-reset chaining.
    /// </summary>
    public sealed class BladedancerExecutionerHandler : IMechanicHandler
    {
        public string Name => "BladedancerExecutioner";

        public bool AppliesTo(BaseUnitEntity unit)
        {
            if (unit?.Progression == null)
            {
                return false;
            }

            foreach (var (bp, _) in unit.Progression.AllCareerPaths)
            {
                string name = bp?.name ?? string.Empty;
                if (name.IndexOf("Bladedancer", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public void ModifyActionScores(HandlerTurnContext ctx, List<ScoredAction> candidates)
        {
            float hpPct = UtilityScorer.GetHpPercent(ctx.Unit);
            float minHpFloor = Main.Settings?.BladedancerMinHpPercent ?? 35f;

            for (int i = 0; i < candidates.Count; i++)
            {
                ScoredAction sc = candidates[i];
                if (sc.IsBlocked || sc.Action.Kind != ActionKind.UseAbility || sc.Action.Ability?.Blueprint == null)
                {
                    continue;
                }

                AbilityData ab = sc.Action.Ability;
                string bpName = ab.Blueprint.name ?? string.Empty;

                // 1. Strict HP floor on self-damage / HP-spending abilities
                if (IsHpSpendingAbility(bpName) && hpPct <= minHpFloor)
                {
                    sc.Block($"HP {hpPct:F0}% <= BladedancerMinHpFloor {minHpFloor:F0}%");
                    continue;
                }

                BaseUnitEntity? targetUnit = sc.Action.Target?.Entity as BaseUnitEntity;
                if (targetUnit == null)
                {
                    continue;
                }

                int dotCount = CountActiveDotBuffs(targetUnit);

                // 2. DoT application vs detonation sequencing
                if (IsDotDetonator(bpName))
                {
                    sc.Action.Score += dotCount > 0 ? (35f * dotCount) : -35f;
                }
                else if (IsDotApplicator(bpName) && dotCount == 0)
                {
                    sc.Action.Score += 25f;
                }

                // 3. Multi-hop melee kill-reset chaining (Death from Above)
                if (bpName.IndexOf("DeathFromAbove", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    float targetHpPct = UtilityScorer.GetHpPercent(targetUnit);
                    if (targetHpPct <= 40f)
                    {
                        sc.Action.Score += 50f;
                    }
                }
            }
        }

        private static bool IsHpSpendingAbility(string bpName)
        {
            return bpName.IndexOf("BloodOath", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Reckless", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("SelfDamage", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Sacrifice", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsDotDetonator(string bpName)
        {
            return bpName.IndexOf("WhereItHurts", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("CarnivalOfMisery", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Detonate", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Inflame", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsDotApplicator(string bpName)
        {
            return bpName.IndexOf("Bleed", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Toxin", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Burn", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("ForcedRepentance", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static int CountActiveDotBuffs(BaseUnitEntity target)
        {
            if (target?.Buffs?.Enumerable == null)
            {
                return 0;
            }

            int count = 0;
            foreach (Buff buff in target.Buffs.Enumerable)
            {
                string name = buff?.Blueprint?.name ?? string.Empty;
                if (name.IndexOf("Bleed", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Burn", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Toxin", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Poison", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    count++;
                }
            }
            return count;
        }
    }
}
