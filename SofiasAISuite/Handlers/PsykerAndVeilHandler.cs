using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using Kingmaker.Blueprints.Classes.Experience;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;

namespace SofiasAISuite.Handlers
{
    /// <summary>
    /// Handles Psyker Veil Degradation safety, Perils risk, Psychic Trail -> Psychic Flare sequencing,
    /// and Pyromancy/Sanctic/Divination synergy combos.
    /// </summary>
    public sealed class PsykerAndVeilHandler : IMechanicHandler
    {
        public string Name => "PsykerAndVeil";

        public bool AppliesTo(BaseUnitEntity unit)
        {
            if (unit?.Abilities?.Enumerable == null)
            {
                return false;
            }

            foreach (Ability ab in unit.Abilities.Enumerable)
            {
                if (ab?.Blueprint != null && ab.Blueprint.IsPsykerAbility)
                {
                    return true;
                }
            }

            return false;
        }

        public void ModifyActionScores(HandlerTurnContext ctx, List<ScoredAction> candidates)
        {
            int maxVeil = Main.Settings?.MaxVeilDegradation ?? 15;
            bool allowRisk = Main.Settings?.AllowUnsanctionedRisk == true;
            bool isBossEmergency = HasBoss(ctx.Enemies);
            bool nearThreshold = ctx.VeilDegradation >= maxVeil - 3;
            bool overThreshold = ctx.VeilDegradation >= maxVeil;

            bool trailUsedThisTurn = false;
            foreach (string guid in ctx.PlanContext.UsedAbilityGuids)
            {
                if (guid.IndexOf("Trail", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    trailUsedThisTurn = true;
                    break;
                }
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                ScoredAction sc = candidates[i];
                if (sc.IsBlocked || sc.Action.Kind != ActionKind.UseAbility || sc.Action.Ability?.Blueprint == null)
                {
                    continue;
                }

                AbilityData ab = sc.Action.Ability;
                string bpName = ab.Blueprint.name ?? string.Empty;

                // Prioritize Veil-stabilizing abilities when near or over threshold
                if (IsVeilStabilizer(bpName))
                {
                    if (nearThreshold || overThreshold)
                    {
                        sc.Action.Score += 65f;
                    }
                    else
                    {
                        sc.Action.Score -= 25f;
                    }
                    continue;
                }

                // Block major warp powers when Veil exceeds user threshold (unless AllowUnsanctionedRisk or Boss Emergency)
                if (ab.Blueprint.IsPsykerAbility && overThreshold && !allowRisk && !isBossEmergency)
                {
                    int apCost = ab.CalculateActionPointCost();
                    if (apCost >= 1 && !ab.Blueprint.IsWeaponAbility)
                    {
                        sc.Block($"Veil={ctx.VeilDegradation} >= MaxVeil={maxVeil}");
                        continue;
                    }
                }

                // Sequence Psychic Trail before Psychic Flare (Processional of the Damned / Miraculist)
                if (bpName.IndexOf("PsychicTrail", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sc.Action.Score += trailUsedThisTurn ? -10f : 45f;
                }
                else if (bpName.IndexOf("PsychicFlare", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sc.Action.Score += trailUsedThisTurn ? 55f : -15f;
                }

                // Pyromancy / Sanctic / Divination synergy boost
                if (bpName.IndexOf("Ignite", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("Firestorm", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("WordOfTheEmperor", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("Prescience", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sc.Action.Score += 20f;
                }
            }
        }

        private static bool IsVeilStabilizer(string bpName)
        {
            return bpName.IndexOf("MendReality", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("Stabilize", StringComparison.OrdinalIgnoreCase) >= 0
                || bpName.IndexOf("VeilStabiliz", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasBoss(List<BaseUnitEntity> enemies)
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].Blueprint != null && enemies[i].Blueprint.DifficultyType >= UnitDifficultyType.Boss)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
