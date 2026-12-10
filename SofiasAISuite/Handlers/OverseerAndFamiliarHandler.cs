using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;

namespace SofiasAISuite.Handlers
{
    /// <summary>
    /// Handles Lex Imperialis Overseer Familiar Protocols, Cybernetic Familiars (e.g. Glaito),
    /// and Arbites Shield positioning/bash abilities.
    /// </summary>
    public sealed class OverseerAndFamiliarHandler : IMechanicHandler
    {
        public string Name => "OverseerAndFamiliar";

        public bool AppliesTo(BaseUnitEntity unit)
        {
            if (unit == null)
            {
                return false;
            }

            if (unit.IsMaster || unit.IsPet)
            {
                return true;
            }

            if (unit.Progression != null)
            {
                foreach (var (bp, _) in unit.Progression.AllCareerPaths)
                {
                    string name = bp?.name ?? string.Empty;
                    if (name.IndexOf("Overseer", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("Arbites", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public void ModifyActionScores(HandlerTurnContext ctx, List<ScoredAction> candidates)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                ScoredAction sc = candidates[i];
                if (sc.IsBlocked || sc.Action.Kind != ActionKind.UseAbility || sc.Action.Ability?.Blueprint == null)
                {
                    continue;
                }

                AbilityData ab = sc.Action.Ability;
                string bpName = ab.Blueprint.name ?? string.Empty;

                // Prioritize Overseer Familiar Protocols when owner has an active pet
                if (ctx.Unit.IsMaster && ctx.Unit.Pet != null && !ctx.Unit.Pet.LifeState.IsDead)
                {
                    if (bpName.IndexOf("Protocol", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Apprehend", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Extrapolate", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Reactivate", StringComparison.OrdinalIgnoreCase) >= 0
                        || bpName.IndexOf("Overcharge", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        sc.Action.Score += 35f;
                    }
                }

                // Arbites Shield bash / defensive stance bonus
                if (bpName.IndexOf("ShieldBash", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("Bulwark", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("Shield", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sc.Action.Score += 22f;
                }
            }
        }
    }
}
