using System;
using System.Collections.Generic;
using SofiasAISuite.Core.Brain;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Logic
{
    public sealed class ScoredAbilityCandidate
    {
        public AbilitySnapshot Ability { get; set; } = new AbilitySnapshot();
        public UnitSnapshot? Target { get; set; }
        public float Score { get; set; } = 50f;
        public bool IsBlocked { get; set; }
    }

    public static class DlcHandlersEngine
    {
        public static void ApplyPsykerVeil(
            List<ScoredAbilityCandidate> candidates,
            int veilDegradation,
            CoreSettings settings,
            bool isBossEmergency,
            bool psychicTrailAlreadyUsed)
        {
            bool overThreshold = veilDegradation >= settings.MaxVeilDegradation;

            foreach (var c in candidates)
            {
                if (c.Ability.IsPsyker && overThreshold && !settings.AllowUnsanctionedRisk && !isBossEmergency && c.Ability.ApCost >= 1)
                {
                    c.IsBlocked = true;
                    c.Score = float.MinValue;
                    continue;
                }

                if (c.Ability.Name.IndexOf("PsychicTrail", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    c.Score += psychicTrailAlreadyUsed ? -10f : 45f;
                }
                else if (c.Ability.Name.IndexOf("PsychicFlare", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    c.Score += psychicTrailAlreadyUsed ? 55f : -15f;
                }
            }
        }

        public static void ApplyBladedancerExecutioner(
            UnitSnapshot unit,
            List<ScoredAbilityCandidate> candidates,
            CoreSettings settings)
        {
            foreach (var c in candidates)
            {
                if (c.Ability.IsSelfDamage && !AbilityCorrectnessGuard.CanPayHpCost(
                    unit.Hp, unit.MaxHp, c.Ability.SelfDamageCost, settings.BladedancerMinHpPercent))
                {
                    c.IsBlocked = true;
                    c.Score = float.MinValue;
                    continue;
                }

                int targetDots = c.Target?.ActiveDotStacks ?? 0;
                if (c.Ability.IsDotDetonator)
                {
                    c.Score += targetDots > 0 ? (35f * targetDots) : -35f;
                }
                else if (c.Ability.IsDotApplicator && targetDots == 0)
                {
                    c.Score += 25f;
                }
            }
        }

        public static bool ShouldFamiliarInheritOwnerAi(UnitSnapshot familiar, UnitSnapshot owner, CoreSettings settings, bool isPaused)
        {
            if (isPaused || !settings.GlobalAiEnabled || !familiar.IsInPlayerParty || !familiar.IsAlive) return false;
            if (settings.FamiliarsInheritOwnerAiToggle && familiar.IsPet && familiar.MasterUnitId == owner.UniqueId)
            {
                return ControlEvaluator.ShouldAiControl(owner, settings, isPaused, isSpaceCombat: false);
            }
            return ControlEvaluator.ShouldAiControl(familiar, settings, isPaused, isSpaceCombat: false);
        }

        public static void ApplyOverseerFamiliarProtocols(UnitSnapshot unit, List<ScoredAbilityCandidate> candidates)
        {
            if (!unit.IsMaster) return;
            foreach (var c in candidates)
            {
                if (c.Ability.IsFamiliarProtocol)
                {
                    c.Score += 35f;
                }
            }
        }

        public static void ApplyMotiveForceAndAugments(UnitSnapshot unit, List<ScoredAbilityCandidate> candidates)
        {
            foreach (var c in candidates)
            {
                if (c.Ability.IsMotiveDrain)
                {
                    c.Score += unit.MotiveForceStacks <= 2 ? 35f : -10f;
                }
                else if (c.Ability.IsMotiveEmpower)
                {
                    c.Score += unit.MotiveForceStacks >= 4 ? 40f : -15f;
                }

                if (c.Ability.IsAugmentAbility)
                {
                    c.Score += 20f;
                }
            }
        }

        public static void ApplyArchMilitantVersatility(AttackCategory lastCategory, List<ScoredAbilityCandidate> candidates)
        {
            if (lastCategory == AttackCategory.None) return;

            foreach (var c in candidates)
            {
                if (!c.Ability.IsWeaponAbility) continue;
                AttackCategory cat = c.Ability.IsMelee
                    ? (c.Ability.IsBurstOrAoe ? AttackCategory.AoeMelee : AttackCategory.SingleMelee)
                    : (c.Ability.IsBurstOrAoe ? AttackCategory.BurstOrAoeRanged : AttackCategory.SingleRanged);

                if (cat != lastCategory)
                {
                    c.Score += 35f;
                }
            }
        }
    }
}
