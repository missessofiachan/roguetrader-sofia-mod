using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using UnityEngine;

namespace SofiasAISuite.Exploration
{
    /// <summary>
    /// 1 second after ground combat ends, automatically reloads any partially empty ranged weapon sets
    /// on all living party members (outside combat, zero AP cost).
    /// </summary>
    public static class PostCombatAutoReload
    {
        private const float DelayAfterCombatSeconds = 1.0f;

        private static bool _wasInGroundCombat;
        private static float _reloadScheduledAt = -1f;

        public static void Reset()
        {
            _wasInGroundCombat = false;
            _reloadScheduledAt = -1f;
        }

        public static void Update()
        {
            try
            {
                if (!Main.IsEnabled || Main.SuiteSettings == null || !Main.SuiteSettings.Exploration.PostCombatAutoReload)
                {
                    return;
                }

                Game? game = Game.Instance;
                if (game?.Player == null || game.TurnController == null)
                {
                    return;
                }

                bool inGroundCombat = (game.Player.IsInCombat || game.TurnController.TurnBasedModeActive)
                                      && !game.TurnController.IsSpaceCombat;

                if (_wasInGroundCombat && !inGroundCombat)
                {
                    _reloadScheduledAt = Time.realtimeSinceStartup + DelayAfterCombatSeconds;
                }
                _wasInGroundCombat = inGroundCombat;

                if (inGroundCombat || _reloadScheduledAt < 0f)
                {
                    return;
                }

                if (Time.realtimeSinceStartup >= _reloadScheduledAt)
                {
                    _reloadScheduledAt = -1f;
                    ReloadAllPartyWeapons(game.Player.Party);
                }
            }
            catch (Exception ex)
            {
                Main.Error("PostCombatAutoReload.Update()", ex);
            }
        }

        private static void ReloadAllPartyWeapons(List<BaseUnitEntity>? party)
        {
            if (party == null) return;

            int reloadedCount = 0;
            for (int i = 0; i < party.Count; i++)
            {
                BaseUnitEntity unit = party[i];
                if (unit == null || !unit.IsInGame || unit.LifeState.IsDead || unit.Body?.HandsEquipmentSets == null)
                {
                    continue;
                }

                for (int s = 0; s < unit.Body.HandsEquipmentSets.Count; s++)
                {
                    var set = unit.Body.HandsEquipmentSets[s];
                    reloadedCount += TryReloadWeapon(set?.PrimaryHand?.MaybeWeapon);
                    reloadedCount += TryReloadWeapon(set?.SecondaryHand?.MaybeWeapon);
                }
            }

            if (reloadedCount > 0)
            {
                Main.LogVerbose($"[PostCombatAutoReload] Automatically reloaded {reloadedCount} weapon(s) across party.");
            }
        }

        private static int TryReloadWeapon(ItemEntityWeapon? weapon)
        {
            if (weapon?.Blueprint == null || weapon.Blueprint.IsMelee)
            {
                return 0;
            }

            if (weapon.Blueprint.WarhammerMaxAmmo > 0 && weapon.CurrentAmmo < weapon.Blueprint.WarhammerMaxAmmo)
            {
                weapon.Reload();
                return 1;
            }

            return 0;
        }
    }
}
