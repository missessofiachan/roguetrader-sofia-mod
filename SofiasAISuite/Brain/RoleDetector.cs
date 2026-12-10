using System;
using SofiasAISuite.Core;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Abilities;

namespace SofiasAISuite.Brain
{
    public enum CombatRole
    {
        Auto = 0,
        MeleeTank,
        MeleeStriker,
        RangedBurst,
        RangedSniper,
        SupportOfficer,
        PsykerHybrid,
        AdaptiveHybrid
    }

    public static class RoleDetector
    {
        public static CombatRole DetectRole(BaseUnitEntity unit)
        {
            if (unit == null)
            {
                return CombatRole.RangedBurst;
            }

            try
            {
                // Respect manual role override if configured
                if (Main.Settings != null)
                {
                    string key = ControlModeState.GetUnitKey(unit);
                    CombatRole overrideRole = Main.Settings.GetUnitRoleOverride(key);
                    if (overrideRole != CombatRole.Auto)
                    {
                        return overrideRole;
                    }
                }

                // Inspect career paths dynamically by name (works for base, DLC, mercenaries, custom Lord Captains)
                bool isOfficer = false;
                bool isStrategistOrTactician = false;
                bool isArchMilitant = false;
                bool isAssassinOrBladedancer = false;
                bool isVanguard = false;
                bool isOperativeOrBountyHunter = false;
                bool isSoldier = false;

                if (unit.Progression != null)
                {
                    foreach (var (bp, _) in unit.Progression.AllCareerPaths)
                    {
                        string name = bp?.name ?? string.Empty;
                        if (ContainsIgnoreCase(name, "Officer")) isOfficer = true;
                        if (ContainsIgnoreCase(name, "Strategist") || ContainsIgnoreCase(name, "Tactician")) isStrategistOrTactician = true;
                        if (ContainsIgnoreCase(name, "ArchMilitant") || ContainsIgnoreCase(name, "Arch-Militant")) isArchMilitant = true;
                        if (ContainsIgnoreCase(name, "Assassin") || ContainsIgnoreCase(name, "Bladedancer") || ContainsIgnoreCase(name, "Executioner")) isAssassinOrBladedancer = true;
                        if (ContainsIgnoreCase(name, "Vanguard")) isVanguard = true;
                        if (ContainsIgnoreCase(name, "Operative") || ContainsIgnoreCase(name, "Adept") || ContainsIgnoreCase(name, "BountyHunter")) isOperativeOrBountyHunter = true;
                        if (ContainsIgnoreCase(name, "Soldier") || ContainsIgnoreCase(name, "Marksman")) isSoldier = true;
                    }
                }

                // Inspect equipped weapon sets
                bool hasMeleeSet = false;
                bool hasRangedSet = false;
                bool hasLongRangeWeapon = false;
                bool hasBurstWeapon = false;

                if (unit.Body?.HandsEquipmentSets != null)
                {
                    for (int i = 0; i < unit.Body.HandsEquipmentSets.Count; i++)
                    {
                        var set = unit.Body.HandsEquipmentSets[i];
                        InspectWeapon(set?.PrimaryHand?.MaybeWeapon, ref hasMeleeSet, ref hasRangedSet, ref hasLongRangeWeapon, ref hasBurstWeapon);
                        InspectWeapon(set?.SecondaryHand?.MaybeWeapon, ref hasMeleeSet, ref hasRangedSet, ref hasLongRangeWeapon, ref hasBurstWeapon);
                    }
                }

                // Count active psychic powers
                int psykerAbilities = 0;
                if (unit.Abilities?.Enumerable != null)
                {
                    foreach (Ability ab in unit.Abilities.Enumerable)
                    {
                        if (ab?.Blueprint != null && ab.Blueprint.IsPsykerAbility)
                        {
                            psykerAbilities++;
                        }
                    }
                }

                if (isOfficer || isStrategistOrTactician)
                {
                    return psykerAbilities >= 3 ? CombatRole.PsykerHybrid : CombatRole.SupportOfficer;
                }

                if (psykerAbilities >= 3)
                {
                    return CombatRole.PsykerHybrid;
                }

                if (isArchMilitant && hasMeleeSet && hasRangedSet)
                {
                    return CombatRole.AdaptiveHybrid;
                }

                ItemEntityWeapon? primary = unit.GetFirstWeapon();
                bool primaryIsMelee = primary == null || primary.Blueprint == null || primary.Blueprint.IsMelee;

                if (primaryIsMelee)
                {
                    if (isVanguard)
                    {
                        return CombatRole.MeleeTank;
                    }

                    if (isAssassinOrBladedancer)
                    {
                        return CombatRole.MeleeStriker;
                    }

                    // High HP / armor melee defaults to tank, otherwise striker
                    int maxHp = unit.Health?.MaxHitPoints ?? 50;
                    return maxHp >= 80 ? CombatRole.MeleeTank : CombatRole.MeleeStriker;
                }

                if (hasLongRangeWeapon || (isOperativeOrBountyHunter && !hasBurstWeapon))
                {
                    return CombatRole.RangedSniper;
                }

                if (hasBurstWeapon || isSoldier)
                {
                    return CombatRole.RangedBurst;
                }

                if (hasMeleeSet && hasRangedSet)
                {
                    return CombatRole.AdaptiveHybrid;
                }

                return CombatRole.RangedBurst;
            }
            catch (Exception ex)
            {
                Main.Error($"RoleDetector.DetectRole({unit.CharacterName})", ex);
                return CombatRole.RangedBurst;
            }
        }

        private static void InspectWeapon(
            ItemEntityWeapon? weapon,
            ref bool hasMelee,
            ref bool hasRanged,
            ref bool hasLongRange,
            ref bool hasBurst)
        {
            if (weapon?.Blueprint == null)
            {
                return;
            }

            if (weapon.Blueprint.IsMelee)
            {
                hasMelee = true;
            }
            else
            {
                hasRanged = true;
                if (weapon.Blueprint.WarhammerMaxDistance >= 14)
                {
                    hasLongRange = true;
                }
                if (weapon.Blueprint.RateOfFire >= 3)
                {
                    hasBurst = true;
                }
            }
        }

        private static bool ContainsIgnoreCase(string source, string value)
        {
            return !string.IsNullOrEmpty(source) && source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
