using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core.Brain;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Core.Synergy;

namespace SofiasAISuite.Core.Logic
{
    public static class RoleInferenceEngine
    {
        public static CombatRole InferRole(UnitSnapshot unit, CoreSettings settings)
        {
            string key = unit.IsMainCharacter ? "MAIN_CHARACTER" : unit.UniqueId;
            CombatRole manual = settings.GetUnitRole(key);
            if (manual != CombatRole.Auto) return manual;

            bool isOfficer = unit.Archetypes.Any(a => a.IndexOf("Officer", StringComparison.OrdinalIgnoreCase) >= 0);
            bool isVanguard = unit.Archetypes.Any(a => a.IndexOf("Vanguard", StringComparison.OrdinalIgnoreCase) >= 0);
            bool isStriker = unit.Archetypes.Any(a => a.IndexOf("Assassin", StringComparison.OrdinalIgnoreCase) >= 0
                                                   || a.IndexOf("Bladedancer", StringComparison.OrdinalIgnoreCase) >= 0
                                                   || a.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0);
            int psykerCount = unit.Abilities.Count(a => a.IsPsyker);

            if (isOfficer) return psykerCount >= 3 ? CombatRole.PsykerHybrid : CombatRole.SupportOfficer;
            if (psykerCount >= 3) return CombatRole.PsykerHybrid;

            if (unit.PrimaryIsMelee)
            {
                if (isVanguard) return CombatRole.MeleeTank;
                if (isStriker) return CombatRole.MeleeStriker;
                return unit.MaxHp >= 80 ? CombatRole.MeleeTank : CombatRole.MeleeStriker;
            }

            if (unit.WeaponRange >= 14) return CombatRole.RangedSniper;
            if (unit.WeaponRateOfFire >= 3) return CombatRole.RangedBurst;
            return CombatRole.RangedBurst;
        }
    }

    public static class WeaponSetEngine
    {
        public static bool ShouldSwapWeaponSet(UnitSnapshot unit, out string reason)
        {
            if (!unit.PrimaryIsMelee && unit.EngagedInMelee && unit.HasMeleeBackupSet)
            {
                reason = "EngagedInMelee";
                return true;
            }

            if (!unit.PrimaryIsMelee && unit.PrimaryMaxAmmo > 0 && unit.PrimaryAmmo <= 0
                && unit.ReloadApCost > unit.Ap && unit.HasLoadedRangedBackupSet)
            {
                reason = "OutOfAmmoSwap";
                return true;
            }

            reason = string.Empty;
            return false;
        }
    }

    public sealed class BrainDecision
    {
        public string Kind { get; set; } = "EndTurn";
        public string ActionName { get; set; } = string.Empty;
        public string BeltItemId { get; set; } = string.Empty;
        public string TargetId { get; set; } = string.Empty;
        public int Stage { get; set; }
    }

    public static class PhasedTurnEngine
    {
        public static BrainDecision PlanNext(
            UnitSnapshot unit,
            List<UnitSnapshot> allies,
            List<UnitSnapshot> enemies,
            List<TileSnapshot> reachableTiles,
            CoreSettings settings,
            bool hasAttackedThisTurn = false,
            SquadBlackboard? squad = null,
            float synergyStrength = 1.25f,
            CoreReservationLedger? reservations = null)
        {
            // Stage 1: Emergency Heal
            foreach (UnitSnapshot patient in allies.Where(a => a.IsAlive
                && (a.HpPercent < settings.HealThresholdPercent || a.FreshInjuries > 0))
                .OrderBy(a => a.HpPercent))
            {
                AbilitySnapshot? heal = unit.Abilities.FirstOrDefault(a => a.IsAvailable && a.ApCost <= unit.Ap
                    && (unit == patient ? a.TargetsSelf : a.TargetsAllies)
                    && ((a.IsHeal && patient.HpPercent < settings.HealThresholdPercent && patient.Hp < patient.MaxHp)
                        || (a.RemovesInjuries && patient.FreshInjuries > 0))
                    && IsHpSafe(unit, a, settings) && IsVeilSafe(a, squad, settings));
                if (heal != null)
                    return new BrainDecision { Kind = "UseAbility", ActionName = heal.Name, TargetId = patient.UniqueId, Stage = 1 };
            }

            List<BeltItemSnapshot> medkits = BeltConsumableClassifier.GetPermittedBeltItems(unit, settings)
                .Where(i => i.HealsHp || i.RemovesInjuries).ToList();
            int totalMedkits = medkits.Sum(i => i.RemainingUses);
            foreach (UnitSnapshot patient in allies.Where(a => a.IsAlive
                && (a.HpPercent < settings.HealThresholdPercent || a.FreshInjuries > 0))
                .OrderBy(a => a.HpPercent))
            {
                bool emergency = MedkitReservePolicy.IsEmergency(patient.HpPercent, patient.FreshInjuries > 0,
                    settings.EmergencyMedkitBypassPercent);
                if (!MedkitReservePolicy.CanSpend(totalMedkits, settings.KeepReserveMedkits, emergency)) continue;
                BeltItemSnapshot? kit = medkits.FirstOrDefault(i => i.ApCost >= 0 && i.ApCost <= unit.Ap
                    && (unit == patient || i.Category != BeltCategory.HealSelf)
                    && ((i.HealsHp && patient.HpPercent < settings.HealThresholdPercent && patient.Hp < patient.MaxHp)
                        || (i.RemovesInjuries && patient.FreshInjuries > 0)));
                if (kit != null)
                    return new BrainDecision
                    {
                        Kind = "UseBeltItem", ActionName = kit.Name, BeltItemId = kit.Id,
                        TargetId = patient.UniqueId, Stage = 1
                    };
            }

            // Stage 2: Pre-attack Buffs / Exploits
            if (!hasAttackedThisTurn)
            {
                if (squad != null && squad.VeilDegradation >= settings.AutoStabilizeVeilAt)
                {
                    AbilitySnapshot? stabilize = unit.Abilities.FirstOrDefault(a => a.IsAvailable && a.IsVeilStabilizer
                        && a.VeilChange < 0 && a.TargetsSelf && a.ApCost <= unit.Ap && IsHpSafe(unit, a, settings));
                    if (stabilize != null)
                        return new BrainDecision { Kind = "UseAbility", ActionName = stabilize.Name, TargetId = unit.UniqueId, Stage = 2 };
                }

                foreach (AbilitySnapshot pull in unit.Abilities.Where(a => a.IsAvailable && a.IsPull
                    && a.TargetsEnemies && IsHpSafe(unit, a, settings) && IsVeilSafe(a, squad, settings)))
                {
                    PullKillBoxPlan? plan = PullKillBoxPlanner.Find(unit, pull, allies, enemies, squad, settings);
                    if (plan != null)
                        return new BrainDecision { Kind = "UseAbility", ActionName = pull.Name, TargetId = plan.PullTargetId, Stage = 2 };
                }

                foreach (AbilitySnapshot trail in unit.Abilities.Where(a => a.IsAvailable && a.IsPsychicTrail
                    && a.TargetsEnemies && a.ApCost <= unit.Ap && IsHpSafe(unit, a, settings) && IsVeilSafe(a, squad, settings)
                    && (!a.IsBurstOrAoe || (a.FriendlyFireChecked && a.AffectedPartyIds.Count == 0))))
                {
                    UnitSnapshot? target = enemies.FirstOrDefault(e => e.IsAlive && !e.PsychicTrailPrimed
                        && (!trail.IsBurstOrAoe || trail.AffectedEnemyIds.Contains(e.UniqueId))
                        && CanReach(unit, trail, e) && CanFollowTrail(unit, trail, e, allies, squad, settings));
                    if (target != null)
                        return new BrainDecision { Kind = "UseAbility", ActionName = trail.Name, TargetId = target.UniqueId, Stage = 2 };
                }

                if (unit.MotiveForceStacks < settings.MotiveEmpowerThreshold)
                {
                    foreach (AbilitySnapshot drain in unit.Abilities.Where(a => a.IsAvailable && a.IsMotiveDrain
                        && a.MotiveForceDelta > 0 && a.ApCost <= unit.Ap && IsHpSafe(unit, a, settings) && IsVeilSafe(a, squad, settings)))
                    {
                        UnitSnapshot? target = drain.TargetsEnemies
                            ? enemies.FirstOrDefault(e => e.IsAlive && drain.RangeTiles > 0
                                && unit.DistanceToEnemies.TryGetValue(e.UniqueId, out int distance)
                                && distance <= drain.RangeTiles && !unit.EnemiesOutOfSight.Contains(e.UniqueId))
                            : (drain.TargetsSelf ? unit : null);
                        if (target != null)
                            return new BrainDecision { Kind = "UseAbility", ActionName = drain.Name, TargetId = target.UniqueId, Stage = 2 };
                    }
                }

                AbilitySnapshot? augment = unit.Abilities.FirstOrDefault(a => a.IsAvailable && a.IsAugmentAbility
                    && a.TargetsSelf && a.ApCost <= unit.Ap && !unit.ActiveAugments.Contains(AbilityKey(a))
                    && IsHpSafe(unit, a, settings) && IsVeilSafe(a, squad, settings));
                if (augment != null)
                    return new BrainDecision { Kind = "UseAbility", ActionName = augment.Name, TargetId = unit.UniqueId, Stage = 2 };

                foreach (AbilitySnapshot buff in unit.Abilities.Where(a => a.IsAvailable && a.IsBuffOrExploit
                    && a.ApCost <= unit.Ap && IsHpSafe(unit, a, settings) && IsVeilSafe(a, squad, settings)))
                {
                    UnitSnapshot? recipient;
                    if (buff.IsExploitPrimer || buff.IsArmorShred)
                    {
                        recipient = enemies.Where(e => e.IsAlive
                                && buff.RangeTiles > 0
                                && unit.DistanceToEnemies.TryGetValue(e.UniqueId, out int distance)
                                && distance <= buff.RangeTiles && !unit.EnemiesOutOfSight.Contains(e.UniqueId)
                                && (!buff.IsArmorShred || !AbilityCorrectnessGuard.IsWastefulArmorShred(e.Armor, e.HpPercent))
                                && CanCapitalizeOnSetup(unit, buff, e, allies, squad, settings))
                            .OrderByDescending(e => squad != null && e.UniqueId == squad.FocusTargetId)
                            .ThenByDescending(e => e.Armor)
                            .FirstOrDefault();
                    }
                    else
                    {
                        recipient = buff.TargetsAllies
                            ? (squad != null && synergyStrength > 0f ? PickSynergyRecipient(unit, allies, enemies, settings, squad) : null)
                            : unit;
                    }
                    if (recipient != null)
                        return new BrainDecision { Kind = "UseAbility", ActionName = buff.Name, TargetId = recipient.UniqueId, Stage = 2 };
                }
            }

            if (squad != null && synergyStrength > 0f && !hasAttackedThisTurn)
            {
                AbilitySnapshot? delegation = unit.Abilities.FirstOrDefault(a => a.IsAvailable && a.IsExtraTurn
                    && a.ApCost <= unit.Ap && IsHpSafe(unit, a, settings) && IsVeilSafe(a, squad, settings));
                UnitSnapshot? recipient = delegation == null ? null : PickSynergyRecipient(unit, allies, enemies, settings, squad);
                if (recipient != null)
                    return new BrainDecision { Kind = "UseAbility", ActionName = delegation!.Name, TargetId = recipient.UniqueId, Stage = 5 };
            }

            // Stage 4: Offense (prefer guaranteed lethal kills, withhold Heroic Acts on 1 weak enemy)
            bool heroicAllowed = enemies.Count >= settings.HeroicActMinEnemies || enemies.Any(e => e.IsBossOrMiniBoss);
            AbilitySnapshot? bestAtk = null;
            UnitSnapshot? bestTarget = null;
            float bestScore = float.MinValue;

            foreach (AbilitySnapshot ab in unit.Abilities.Where(a => a.IsAvailable && a.ApCost <= unit.Ap
                && (a.IsWeaponAbility || a.IsHeroicAct || a.IsDotApplicator || a.IsDotDetonator || a.IsMotiveEmpower || a.IsPsychicFlare)))
            {
                if (ab.IsHeroicAct && !heroicAllowed) continue;
                if (!IsVeilSafe(ab, squad, settings)) continue;
                bool dynamicArea = ab.IsBurstOrAoe && ab.AreaRadius >= 0;
                if (ab.IsBurstOrAoe && !dynamicArea && (!ab.FriendlyFireChecked || ab.AffectedPartyIds.Count > 0
                    || ab.AffectedEnemyIds.Count == 0)) continue;
                if (ab.IsMotiveEmpower && (unit.MotiveForceStacks < settings.MotiveEmpowerThreshold
                    || unit.MotiveForceStacks + ab.MotiveForceDelta < 0)) continue;
                if (!IsHpSafe(unit, ab, settings)) continue;
                if (ab.IsWeaponAbility && !unit.PrimaryIsMelee && unit.PrimaryMaxAmmo > 0 && unit.PrimaryAmmo <= 0) continue;

                foreach (UnitSnapshot enemy in enemies.Where(e => e.IsAlive))
                {
                    int effectiveHp = reservations?.GetEffectiveHp(enemy) ?? enemy.Hp;
                    if (effectiveHp <= 0) continue;
                    if ((ab.IsDotApplicator || ab.IsDotDetonator || ab.IsMotiveEmpower || ab.IsPsychicFlare)
                        && (ab.RangeTiles <= 0 || !unit.DistanceToEnemies.ContainsKey(enemy.UniqueId))) continue;
                    if (unit.DistanceToEnemies.Count > 0
                        && (!unit.DistanceToEnemies.TryGetValue(enemy.UniqueId, out int distance)
                            || distance > (ab.RangeTiles > 0 ? ab.RangeTiles : unit.WeaponRange)
                            || unit.EnemiesOutOfSight.Contains(enemy.UniqueId))) continue;
                    if (ab.IsBurstOrAoe && !dynamicArea && ab.AffectedEnemyIds.Count > 0 && !ab.AffectedEnemyIds.Contains(enemy.UniqueId)) continue;
                    int areaHits = dynamicArea ? PullKillBoxPlanner.SafeHitCount(unit, ab, enemy, allies, enemies) : 1;
                    if (areaHits <= 0) continue;
                    if (ab.IsPsychicFlare && !enemy.PsychicTrailPrimed) continue;
                    if (ab.IsDotApplicator && ab.DotStacksApplied <= 0) continue;
                    if (ab.IsDotDetonator && enemy.ActiveDotStacks < settings.MinDotStacksBeforeDetonate) continue;
                    int dotDamage = ab.IsDotDetonator ? enemy.ActiveDotStacks * Math.Max(0, ab.DotDamagePerStack) : 0;
                    bool isKill = Math.Max(0, ab.EstimatedDamage + unit.AttackDamageBonus + dotDamage - enemy.Armor) >= effectiveHp;
                    float score = 50f + (isKill ? 80f : 0f) + (ab.IsHeroicAct ? 60f : 0f);
                    if (dynamicArea) score += (areaHits - 1) * 30f;
                    if (dynamicArea && squad?.KillBoxShooterId == unit.UniqueId && squad.KillBoxTargetId == enemy.UniqueId
                        && squad.KillBoxX == enemy.GridX && squad.KillBoxY == enemy.GridY) score += 35f;
                    if (ab.IsDotDetonator) score += 35f * enemy.ActiveDotStacks;
                    if (ab.IsMotiveEmpower) score += 40f;
                    if (ab.IsDotApplicator && enemy.ActiveDotStacks + ab.DotStacksApplied >= settings.MinDotStacksBeforeDetonate
                        && squad != null && allies.Any(a => a.UniqueId != unit.UniqueId && a.IsAlive && !a.IsIncapacitated
                            && squad.HasRemainingTurn(a.UniqueId) && CanDetonate(a, enemy, settings))) score += 50f;
                    if (squad != null)
                        score += SquadSynergyCoordinator.FocusBonus(squad, enemy.UniqueId, synergyStrength);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestAtk = ab;
                        bestTarget = enemy;
                    }
                }
            }

            if (bestAtk != null && bestTarget != null)
            {
                return new BrainDecision { Kind = "UseAbility", ActionName = bestAtk.Name, TargetId = bestTarget.UniqueId, Stage = 4 };
            }

            // Stage 5: Officer Extra-Turn Delegation
            AbilitySnapshot? extraTurn = unit.Abilities.FirstOrDefault(a => a.IsAvailable && a.IsExtraTurn
                && a.ApCost <= unit.Ap && IsHpSafe(unit, a, settings) && IsVeilSafe(a, squad, settings));
            if (extraTurn != null)
            {
                UnitSnapshot? delegateTarget;
                if (squad != null && synergyStrength > 0f)
                {
                    delegateTarget = PickSynergyRecipient(unit, allies, enemies, settings, squad);
                }
                else if (settings.ActiveControlMode == ControlMode.SoloProtagonist)
                {
                    delegateTarget = allies.FirstOrDefault(a => a.IsAlive && a.IsMainCharacter)
                                     ?? allies.FirstOrDefault(a => a.IsAlive && a.UniqueId != unit.UniqueId);
                }
                else
                {
                    delegateTarget = allies.Where(a => a.IsAlive && a.UniqueId != unit.UniqueId)
                        .OrderByDescending(a => a.Abilities.Where(ab => ab.IsWeaponAbility).Select(ab => ab.EstimatedDamage).DefaultIfEmpty(0).Max())
                        .FirstOrDefault();
                }

                if (delegateTarget != null)
                {
                    return new BrainDecision { Kind = "UseAbility", ActionName = extraTurn.Name, TargetId = delegateTarget.UniqueId, Stage = 5 };
                }
            }

            // Stage 6: Post-Attack Cover Retreat
            if (hasAttackedThisTurn && unit.Mp >= 1.5f)
            {
                TileSnapshot? coverTile = reachableTiles
                    .Where(t => t.MpCost > 0f && t.MpCost <= unit.Mp && t.CoverVsRanged >= CoverLevel.Half && !t.InHazard)
                    .OrderByDescending(t => ThreatMapScorer.ScoreTile(t, unit.PrimaryIsMelee))
                    .FirstOrDefault();

                if (coverTile != null)
                {
                    return new BrainDecision { Kind = "Move", ActionName = "CoverRetreat", TargetId = $"{coverTile.X},{coverTile.Y}", Stage = 6 };
                }
            }

            return new BrainDecision { Kind = "EndTurn", Stage = 6 };
        }

        private static string AbilityKey(AbilitySnapshot ability)
            => string.IsNullOrEmpty(ability.Guid) ? ability.Name : ability.Guid;

        private static bool IsHpSafe(UnitSnapshot unit, AbilitySnapshot ability, CoreSettings settings)
            => !ability.IsSelfDamage || AbilityCorrectnessGuard.CanPayHpCost(
                unit.Hp, unit.MaxHp, ability.SelfDamageCost, settings.BladedancerMinHpPercent);

        private static bool IsVeilSafe(AbilitySnapshot ability, SquadBlackboard? squad, CoreSettings settings)
            => ability.VeilChange <= 0 || settings.AllowUnsanctionedRisk
                || (squad != null && (long)squad.VeilDegradation + ability.VeilChange <= settings.MaxVeilDegradation);

        private static bool CanReach(UnitSnapshot caster, AbilitySnapshot ability, UnitSnapshot enemy)
            => ability.RangeTiles > 0 && caster.DistanceToEnemies.TryGetValue(enemy.UniqueId, out int distance)
                && distance <= ability.RangeTiles && !caster.EnemiesOutOfSight.Contains(enemy.UniqueId);

        private static bool CanFollowTrail(UnitSnapshot caster, AbilitySnapshot trail, UnitSnapshot enemy,
            List<UnitSnapshot> allies, SquadBlackboard? squad, CoreSettings settings)
        {
            if (squad == null) return false;
            long veilAfterTrail = Math.Max(0L, (long)squad.VeilDegradation + trail.VeilChange);
            foreach (UnitSnapshot ally in allies.Where(a => a.IsAlive && !a.IsIncapacitated
                && (a.UniqueId == caster.UniqueId || squad.HasRemainingTurn(a.UniqueId))))
            {
                int ap = ally.UniqueId == caster.UniqueId ? ally.Ap - trail.ApCost : ally.Ap;
                if (ally.Abilities.Any(a => a.IsAvailable && a.IsPsychicFlare && a.ApCost <= ap
                    && IsHpSafe(ally, a, settings) && CanReach(ally, a, enemy)
                    && (!a.IsWeaponAbility || ally.PrimaryIsMelee || ally.PrimaryMaxAmmo <= 0 || ally.PrimaryAmmo > 0)
                    && (!a.IsBurstOrAoe || (a.FriendlyFireChecked && a.AffectedPartyIds.Count == 0
                        && a.AffectedEnemyIds.Contains(enemy.UniqueId)))
                    && (settings.AllowUnsanctionedRisk
                        || veilAfterTrail + a.VeilChange <= settings.MaxVeilDegradation)))
                    return true;
            }
            return false;
        }

        private static bool CanDetonate(UnitSnapshot ally, UnitSnapshot enemy, CoreSettings settings)
        {
            if (!ally.DistanceToEnemies.TryGetValue(enemy.UniqueId, out int distance)
                || ally.EnemiesOutOfSight.Contains(enemy.UniqueId)) return false;
            return ally.Abilities.Any(a => a.IsAvailable && a.IsDotDetonator && a.ApCost <= ally.Ap
                && a.RangeTiles > 0 && distance <= a.RangeTiles
                && (!a.IsWeaponAbility || ally.PrimaryIsMelee || ally.PrimaryMaxAmmo <= 0 || ally.PrimaryAmmo > 0)
                && (!a.IsSelfDamage || AbilityCorrectnessGuard.CanPayHpCost(
                    ally.Hp, ally.MaxHp, a.SelfDamageCost, settings.BladedancerMinHpPercent)));
        }

        private static bool CanCapitalizeOnSetup(UnitSnapshot unit, AbilitySnapshot setup, UnitSnapshot enemy,
            List<UnitSnapshot> allies, SquadBlackboard? squad, CoreSettings settings)
        {
            var targets = new List<UnitSnapshot> { enemy };
            if (EstimateImmediateDamage(unit, targets, settings, squad, unit.Ap - setup.ApCost) > 0f)
                return true;
            return squad != null && allies.Any(a => a.UniqueId != unit.UniqueId && a.IsAlive && !a.IsIncapacitated
                && squad.HasRemainingTurn(a.UniqueId) && EstimateImmediateDamage(a, targets, settings, squad, a.Ap) > 0f);
        }

        private static UnitSnapshot? PickSynergyRecipient(
            UnitSnapshot caster, List<UnitSnapshot> allies, List<UnitSnapshot> enemies, CoreSettings settings, SquadBlackboard? squad)
        {
            UnitSnapshot? best = null;
            float bestValue = 0f;
            foreach (UnitSnapshot ally in allies.Where(a => a.IsAlive && !a.IsIncapacitated && a.UniqueId != caster.UniqueId))
            {
                float damage = EstimateImmediateDamage(ally, enemies, settings, squad);
                float value = SquadSynergyCoordinator.ExtraTurnValue(
                    damage, ally.IsMainCharacter, settings.ActiveControlMode == ControlMode.SoloProtagonist,
                    settings.LordCaptainSpotlightBonus);
                if (value > bestValue)
                {
                    best = ally;
                    bestValue = value;
                }
            }
            return best;
        }

        private static float EstimateImmediateDamage(UnitSnapshot ally, List<UnitSnapshot> enemies,
            CoreSettings settings, SquadBlackboard? squad, int maxAp = int.MaxValue)
        {
            if (!ally.PrimaryIsMelee && ally.PrimaryMaxAmmo > 0 && ally.PrimaryAmmo <= 0) return 0f;
            float best = 0f;
            foreach (AbilitySnapshot ability in ally.Abilities.Where(a => a.IsAvailable && a.IsWeaponAbility
                && a.ApCost <= maxAp && IsHpSafe(ally, a, settings) && IsVeilSafe(a, squad, settings)))
            {
                if (ability.IsBurstOrAoe && (!ability.FriendlyFireChecked || ability.AffectedPartyIds.Count > 0
                    || ability.AffectedEnemyIds.Count == 0)) continue;
                var targets = enemies.Where(e => e.IsAlive
                    && ally.DistanceToEnemies.TryGetValue(e.UniqueId, out int distance)
                    && distance <= ally.WeaponRange && !ally.EnemiesOutOfSight.Contains(e.UniqueId)).ToList();
                if (ability.IsBurstOrAoe && ability.AffectedEnemyIds.Count > 0)
                    targets = targets.Where(e => ability.AffectedEnemyIds.Contains(e.UniqueId)).ToList();
                else if (targets.Count > 1)
                    targets = targets.OrderByDescending(e => e.Hp).Take(1).ToList();
                float value = targets.Sum(e => Math.Min(e.Hp, Math.Max(0, ability.EstimatedDamage + ally.AttackDamageBonus)));
                if (value > best) best = value;
            }
            return best;
        }
    }
}
