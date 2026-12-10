using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;

namespace SofiasAISuite.Handlers
{
    /// <summary>
    /// Handles The Infinite Museion Motive Force economy (Drain when low, Empower/Discharge when high)
    /// and dynamically scores active abilities granted by Augmentation / Ferrum Sanctum cybernetics.
    /// </summary>
    public sealed class MotiveForceAndAugmentHandler : IMechanicHandler
    {
        public string Name => "MotiveForceAndAugment";

        public bool AppliesTo(BaseUnitEntity unit)
        {
            if (unit?.Abilities?.Enumerable == null)
            {
                return false;
            }

            foreach (Ability ab in unit.Abilities.Enumerable)
            {
                string name = ab?.Blueprint?.name ?? string.Empty;
                if (name.IndexOf("MotiveForce", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Augment", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Ferrum", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("MachineSpirit", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public void ModifyActionScores(HandlerTurnContext ctx, List<ScoredAction> candidates)
        {
            int motiveForceStacks = GetMotiveForceStacks(ctx.Unit);

            for (int i = 0; i < candidates.Count; i++)
            {
                ScoredAction sc = candidates[i];
                if (sc.IsBlocked || sc.Action.Kind != ActionKind.UseAbility || sc.Action.Ability?.Blueprint == null)
                {
                    continue;
                }

                string bpName = sc.Action.Ability.Blueprint.name ?? string.Empty;

                // Drain when Motive Force is low
                if (bpName.IndexOf("Drain", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("Siphon", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sc.Action.Score += motiveForceStacks <= 2 ? 35f : -10f;
                }
                // Empower / Discharge when Motive Force is high
                else if (bpName.IndexOf("Empower", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("Discharge", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("Overload", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sc.Action.Score += motiveForceStacks >= 4 ? 40f : -15f;
                }

                // Active Augmentation / Ferrum Sanctum cybernetic abilities
                if (bpName.IndexOf("Augment", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("Ferrum", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sc.Action.Score += 20f;
                }
            }
        }

        private static int GetMotiveForceStacks(BaseUnitEntity unit)
        {
            if (unit?.Buffs?.Enumerable == null)
            {
                return 0;
            }

            foreach (Buff buff in unit.Buffs.Enumerable)
            {
                string name = buff?.Blueprint?.name ?? string.Empty;
                if (buff != null && name.IndexOf("MotiveForce", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return Math.Max(1, buff.Rank);
                }
            }

            return 0;
        }
    }
}
