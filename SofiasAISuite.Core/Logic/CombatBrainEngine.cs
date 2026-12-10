using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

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
            bool hasAttackedThisTurn = false)
        {
            // Stage 1: Emergency Heal
            UnitSnapshot? wounded = allies.Where(a => a.IsAlive && a.HpPercent < settings.HealThresholdPercent)
                .OrderBy(a => a.HpPercent).FirstOrDefault();
            AbilitySnapshot? heal = unit.Abilities.FirstOrDefault(a => a.IsAvailable && a.IsHeal && a.ApCost <= unit.Ap);
            if (wounded != null && heal != null)
            {
                return new BrainDecision { Kind = "UseAbility", ActionName = heal.Name, TargetId = wounded.UniqueId, Stage = 1 };
            }

            // Stage 2: Pre-attack Buffs / Exploits
            if (!hasAttackedThisTurn)
            {
                AbilitySnapshot? buff = unit.Abilities.FirstOrDefault(a => a.IsAvailable && a.IsBuffOrExploit && a.ApCost <= unit.Ap);
                if (buff != null)
                {
                    return new BrainDecision { Kind = "UseAbility", ActionName = buff.Name, TargetId = unit.UniqueId, Stage = 2 };
                }
            }

            // Stage 4: Offense (prefer guaranteed lethal kills, withhold Heroic Acts on 1 weak enemy)
            bool heroicAllowed = enemies.Count >= settings.HeroicActMinEnemies || enemies.Any(e => e.IsBossOrMiniBoss);
            AbilitySnapshot? bestAtk = null;
            UnitSnapshot? bestTarget = null;
            float bestScore = float.MinValue;

            foreach (AbilitySnapshot ab in unit.Abilities.Where(a => a.IsAvailable && a.ApCost <= unit.Ap && (a.IsWeaponAbility || a.IsHeroicAct)))
            {
                if (ab.IsHeroicAct && !heroicAllowed) continue;

                foreach (UnitSnapshot enemy in enemies.Where(e => e.IsAlive))
                {
                    bool isKill = ab.EstimatedDamage >= enemy.Hp;
                    float score = 50f + (isKill ? 80f : 0f) + (ab.IsHeroicAct ? 60f : 0f);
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
            AbilitySnapshot? extraTurn = unit.Abilities.FirstOrDefault(a => a.IsAvailable && a.IsExtraTurn && a.ApCost <= unit.Ap);
            if (extraTurn != null)
            {
                UnitSnapshot? delegateTarget;
                if (settings.ActiveControlMode == ControlMode.SoloProtagonist)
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
    }
}
