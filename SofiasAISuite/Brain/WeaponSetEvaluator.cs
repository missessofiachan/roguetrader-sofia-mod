using System;
using System.Collections.Generic;
using SofiasAISuite.Spatial;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using UnityEngine;

namespace SofiasAISuite.Brain
{
    public readonly struct WeaponSwapDecision
    {
        public readonly bool ShouldSwap;
        public readonly int TargetSetIndex;
        public readonly string Reason;

        public WeaponSwapDecision(bool shouldSwap, int targetSetIndex, string reason)
        {
            ShouldSwap = shouldSwap;
            TargetSetIndex = targetSetIndex;
            Reason = reason;
        }

        public static WeaponSwapDecision None => new WeaponSwapDecision(false, -1, string.Empty);
    }

    public static class WeaponSetEvaluator
    {
        public static WeaponSwapDecision Evaluate(BaseUnitEntity unit, CombatRole role, List<BaseUnitEntity> enemies)
        {
            if (unit?.Body?.HandsEquipmentSets == null || unit.Body.HandsEquipmentSets.Count < 2)
            {
                return WeaponSwapDecision.None;
            }

            try
            {
                int currentIdx = unit.Body.CurrentHandEquipmentSetIndex;
                int altIdx = currentIdx == 0 ? 1 : 0;

                var currentSet = unit.Body.HandsEquipmentSets[currentIdx];
                var altSet = unit.Body.HandsEquipmentSets[altIdx];
                if (currentSet == null || altSet == null)
                {
                    return WeaponSwapDecision.None;
                }

                ItemEntityWeapon? curPrimary = currentSet.PrimaryHand?.MaybeWeapon;
                ItemEntityWeapon? altPrimary = altSet.PrimaryHand?.MaybeWeapon;
                if (altPrimary?.Blueprint == null)
                {
                    return WeaponSwapDecision.None;
                }

                bool curIsMelee = curPrimary?.Blueprint?.IsMelee ?? true;
                bool altIsMelee = altPrimary.Blueprint.IsMelee;
                bool curIsRanged = !curIsMelee;
                bool altIsRanged = !altIsMelee;

                int adjacentEnemies = CountAdjacentEnemies(unit, enemies);

                // 1. Ranged unit engaged in melee: swap to melee/pistol set if available
                if (curIsRanged && adjacentEnemies > 0 && altIsMelee)
                {
                    return new WeaponSwapDecision(true, altIdx, "Engaged in melee -> swapping to melee set");
                }

                // 2. Ranged unit out of ammo: swap to loaded backup ranged weapon if available
                if (curIsRanged && curPrimary != null && curPrimary.Blueprint.WarhammerMaxAmmo > 0 && curPrimary.CurrentAmmo <= 0)
                {
                    if (altIsRanged && (altPrimary.Blueprint.WarhammerMaxAmmo <= 0 || altPrimary.CurrentAmmo > 0))
                    {
                        return new WeaponSwapDecision(true, altIdx, "Primary out of ammo -> swapping to loaded backup set");
                    }
                }

                // 3. Melee/AdaptiveHybrid unit with no adjacent enemies and ranged backup set available
                if (curIsMelee && adjacentEnemies == 0 && altIsRanged && role == CombatRole.AdaptiveHybrid)
                {
                    if (altPrimary.Blueprint.WarhammerMaxAmmo <= 0 || altPrimary.CurrentAmmo > 0)
                    {
                        return new WeaponSwapDecision(true, altIdx, "AdaptiveHybrid alternating to ranged set for Versatility/reach");
                    }
                }
            }
            catch (Exception ex)
            {
                Main.Error($"WeaponSetEvaluator.Evaluate({unit.CharacterName})", ex);
            }

            return WeaponSwapDecision.None;
        }

        private static int CountAdjacentEnemies(BaseUnitEntity unit, List<BaseUnitEntity> enemies)
        {
            int count = 0;
            for (int i = 0; i < enemies.Count; i++)
            {
                float distTiles = Vector3.Distance(unit.Position, enemies[i].Position) / 1.35f;
                if (distTiles <= 1.7f)
                {
                    count++;
                }
            }
            return count;
        }
    }
}
