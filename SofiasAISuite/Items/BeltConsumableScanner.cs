using System;
using System.Collections.Generic;
using SofiasAISuite.Core;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace SofiasAISuite.Items
{
    public enum BeltConsumableCategory
    {
        Unknown = 0,
        HealSelf,
        HealAlly,
        InjuryRemoval,
        CombatStimm,
        OffensiveGrenade,
        UtilityDeployable
    }

    public sealed class BeltConsumableInfo
    {
        public int SlotIndex { get; }
        public ItemEntity Item { get; }
        public AbilityData AbilityData { get; }
        public BeltConsumableCategory Category { get; }
        public int RemainingUses { get; }
        public bool RemovesInjuries { get; }
        public bool HealsHp { get; }

        public BeltConsumableInfo(
            int slotIndex,
            ItemEntity item,
            AbilityData abilityData,
            BeltConsumableCategory category,
            int remainingUses,
            bool removesInjuries,
            bool healsHp)
        {
            SlotIndex = slotIndex;
            Item = item;
            AbilityData = abilityData;
            Category = category;
            RemainingUses = remainingUses;
            RemovesInjuries = removesInjuries;
            HealsHp = healsHp;
        }
    }

    public static class BeltConsumableScanner
    {
        /// <summary>
        /// Scans ONLY the unit's equipped belt/quick slots. Never accesses shared cargo or backpack inventory.
        /// </summary>
        public static List<BeltConsumableInfo> ScanEquippedBelt(BaseUnitEntity unit, bool respectPermissions = true)
        {
            var results = new List<BeltConsumableInfo>();
            if (unit?.Body?.QuickSlots == null)
            {
                return results;
            }

            try
            {
                UsableSlot[] quickSlots = unit.Body.QuickSlots;
                for (int i = 0; i < quickSlots.Length; i++)
                {
                    UsableSlot slot = quickSlots[i];
                    ItemEntity? item = slot?.MaybeItem;
                    if (item == null)
                    {
                        continue;
                    }

                    int remainingUses = GetRemainingUses(item);
                    if (remainingUses <= 0 || item.Abilities == null || item.Abilities.Count == 0)
                    {
                        continue;
                    }

                    for (int a = 0; a < item.Abilities.Count; a++)
                    {
                        Ability? ability = item.Abilities[a];
                        AbilityData? abilityData = ability?.Data;
                        if (abilityData == null || abilityData.Blueprint == null)
                        {
                            continue;
                        }

                        ClassifyAbility(abilityData.Blueprint, out BeltConsumableCategory category, out bool removesInjuries, out bool healsHp);
                        if (category == BeltConsumableCategory.Unknown)
                        {
                            continue;
                        }

                        if (respectPermissions && !IsAllowedBySettings(unit, category))
                        {
                            continue;
                        }

                        results.Add(new BeltConsumableInfo(
                            i,
                            item,
                            abilityData,
                            category,
                            remainingUses,
                            removesInjuries,
                            healsHp));
                    }
                }
            }
            catch (Exception ex)
            {
                Main.Error($"BeltConsumableScanner.ScanEquippedBelt({unit.CharacterName})", ex);
            }

            return results;
        }

        public static bool IsAllowedBySettings(BaseUnitEntity unit, BeltConsumableCategory category)
        {
            if (Main.Settings == null)
            {
                return false;
            }

            // Separate toggle for whether the Lord Captain can burn belt consumables (e.g. in FullAutoBattler mode)
            if (unit.IsMainCharacter && !Main.Settings.AllowLordCaptainBeltConsumables)
            {
                return false;
            }

            // Per-unit Belt Consumables toggle from HUD Party Drawer / Settings
            if (!Main.Settings.GetUnitBeltAllowed(ControlModeState.GetUnitKey(unit)))
            {
                return false;
            }

            switch (category)
            {
                case BeltConsumableCategory.HealSelf:
                case BeltConsumableCategory.HealAlly:
                case BeltConsumableCategory.InjuryRemoval:
                    return Main.Settings.AllowBeltMedkits;

                case BeltConsumableCategory.CombatStimm:
                    return Main.Settings.AllowBeltStimms;

                case BeltConsumableCategory.OffensiveGrenade:
                case BeltConsumableCategory.UtilityDeployable:
                    return Main.Settings.AllowBeltGrenades;

                default:
                    return false;
            }
        }

        public static int GetRemainingUses(ItemEntity item)
        {
            if (item == null)
            {
                return 0;
            }

            if (item.Blueprint is BlueprintItemEquipment usableBp && usableBp.SpendCharges)
            {
                return Math.Max(0, item.Charges) * Math.Max(1, item.Count);
            }

            return Math.Max(0, item.Count);
        }

        public static int CountTotalMedkitUses(BaseUnitEntity unit)
        {
            int total = 0;
            List<BeltConsumableInfo> items = ScanEquippedBelt(unit, respectPermissions: false);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].HealsHp || items[i].RemovesInjuries)
                {
                    total += items[i].RemainingUses;
                }
            }
            return total;
        }

        private static void ClassifyAbility(
            BlueprintAbility bp,
            out BeltConsumableCategory category,
            out bool removesInjuries,
            out bool healsHp)
        {
            category = BeltConsumableCategory.Unknown;
            removesInjuries = false;
            healsHp = false;

            bool dealsDamage = false;
            bool appliesBuff = false;
            bool spawnsEntity = false;

            if (bp.ComponentsArray != null)
            {
                for (int i = 0; i < bp.ComponentsArray.Length; i++)
                {
                    BlueprintComponent comp = bp.ComponentsArray[i];
                    if (comp is AbilityEffectRunAction runAction && runAction.Actions?.Actions != null)
                    {
                        InspectActions(runAction.Actions.Actions, ref healsHp, ref removesInjuries, ref dealsDamage, ref appliesBuff, ref spawnsEntity);
                    }
                }
            }

            if (healsHp || removesInjuries)
            {
                if (removesInjuries && !healsHp)
                {
                    category = BeltConsumableCategory.InjuryRemoval;
                }
                else if (bp.CanTargetFriends)
                {
                    category = BeltConsumableCategory.HealAlly;
                }
                else
                {
                    category = BeltConsumableCategory.HealSelf;
                }
                return;
            }

            if (spawnsEntity)
            {
                category = BeltConsumableCategory.UtilityDeployable;
                return;
            }

            if (bp.IsGrenade || dealsDamage || bp.EffectOnEnemy == AbilityEffectOnUnit.Harmful)
            {
                category = BeltConsumableCategory.OffensiveGrenade;
                return;
            }

            if (appliesBuff || bp.EffectOnAlly == AbilityEffectOnUnit.Helpful)
            {
                category = BeltConsumableCategory.CombatStimm;
                return;
            }

            if (bp.CanTargetPoint && !bp.CanTargetSelf && !bp.CanTargetFriends)
            {
                category = BeltConsumableCategory.UtilityDeployable;
            }
        }

        private static void InspectActions(
            GameAction[] actions,
            ref bool healsHp,
            ref bool removesInjuries,
            ref bool dealsDamage,
            ref bool appliesBuff,
            ref bool spawnsEntity)
        {
            for (int i = 0; i < actions.Length; i++)
            {
                GameAction action = actions[i];
                if (action == null)
                {
                    continue;
                }

                string typeName = action.GetType().Name;
                if (action is ContextActionHealTarget || typeName.IndexOf("Heal", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    healsHp = true;
                }

                if (typeName.IndexOf("Wound", StringComparison.OrdinalIgnoreCase) >= 0
                    || typeName.IndexOf("Injury", StringComparison.OrdinalIgnoreCase) >= 0
                    || typeName.IndexOf("Trauma", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    removesInjuries = true;
                }

                if (action is ContextActionDealDamage || typeName.IndexOf("Damage", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    dealsDamage = true;
                }

                if (action is ContextActionApplyBuff)
                {
                    appliesBuff = true;
                }

                if (typeName.IndexOf("Spawn", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    spawnsEntity = true;
                }
            }
        }
    }
}
