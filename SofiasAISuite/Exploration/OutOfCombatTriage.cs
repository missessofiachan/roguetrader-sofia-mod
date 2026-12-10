using System;
using System.Collections.Generic;
using SofiasAISuite.Core;
using SofiasAISuite.Items;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats.Base;
using Kingmaker.GameModes;
using Kingmaker.UI.Models;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using UnityEngine;

namespace SofiasAISuite.Exploration
{
    public static class OutOfCombatTriage
    {
        private const float PostCombatDelaySeconds = 1.5f;
        private const float ExplorationCheckIntervalSeconds = 2.0f;
        private const float EmergencyHpPercent = 35f;

        private static bool _wasInGroundCombat;
        private static float _nextCheckRealtime;

        public static void Reset()
        {
            _wasInGroundCombat = false;
            _nextCheckRealtime = 0f;
        }

        public static void TriggerManualTriage()
        {
            try
            {
                Game? game = Game.Instance;
                if (game?.Player == null || game.Player.IsInCombat || game.TurnController?.TurnBasedModeActive == true)
                {
                    return;
                }

                RunTriagePass(game);
            }
            catch (Exception ex)
            {
                Main.Error("OutOfCombatTriage.TriggerManualTriage()", ex);
            }
        }

        public static void Update()
        {
            try
            {
                bool triageEnabled = Main.SuiteSettings?.Exploration?.EnableOutOfCombatTriage ?? (Main.Settings?.SkyrimSoloExploration == true);
                if (!Main.IsEnabled || Main.Settings == null || ControlModeState.IsPaused || !triageEnabled)
                {
                    return;
                }

                Game? game = Game.Instance;
                if (game?.Player == null || game.TurnController == null || game.RootUiContext == null)
                {
                    return;
                }

                bool inGroundCombat = (game.Player.IsInCombat || game.TurnController.TurnBasedModeActive)
                                      && !game.TurnController.IsSpaceCombat;

                float now = Time.realtimeSinceStartup;

                if (_wasInGroundCombat && !inGroundCombat)
                {
                    // Schedule triage 1.5 seconds after ground combat ends
                    _nextCheckRealtime = now + PostCombatDelaySeconds;
                    _wasInGroundCombat = false;
                    return;
                }

                _wasInGroundCombat = inGroundCombat;

                if (inGroundCombat)
                {
                    return;
                }

                if (game.CurrentMode != GameModeType.Default
                    || game.RootUiContext.FullScreenUIType != FullScreenUIType.Unknown
                    || game.Player.CapitalPartyMode)
                {
                    return;
                }

                if (now < _nextCheckRealtime)
                {
                    return;
                }

                _nextCheckRealtime = now + ExplorationCheckIntervalSeconds;
                RunTriagePass(game);
            }
            catch (Exception ex)
            {
                Main.Error("OutOfCombatTriage.Update()", ex);
            }
        }

        private static void RunTriagePass(Game game)
        {
            List<BaseUnitEntity>? party = game.Player.PartyAndPets;
            if (party == null || party.Count == 0)
            {
                return;
            }

            // Don't interrupt if any party member is already executing a command
            for (int i = 0; i < party.Count; i++)
            {
                BaseUnitEntity member = party[i];
                if (member != null && member.IsInGame && !member.LifeState.IsDead)
                {
                    if (member.IsBusy || (member.Commands != null && member.Commands.HasRunningOrQueuedCommands))
                    {
                        return;
                    }
                }
            }

            // Find the most urgent patient (fresh injury or lowest HP% below OutOfCombatHealThresholdPercent)
            BaseUnitEntity? patient = FindMostUrgentPatient(party, out bool patientHasFreshInjury, out float patientHpPct);
            if (patient == null)
            {
                return;
            }

            bool isEmergency = patientHasFreshInjury || patientHpPct < EmergencyHpPercent;

            // 1. Prioritize free/renewable healing abilities first
            if (TryUseFreeHealingAbility(party, patient, patientHasFreshInjury))
            {
                return;
            }

            // 2. Otherwise pick highest Medicae companion with an equipped belt Medkit (respecting Reserve Medkits)
            if (Main.Settings.AllowBeltMedkits)
            {
                TryUseBestBeltMedkit(party, patient, patientHasFreshInjury, isEmergency);
            }
        }

        private static BaseUnitEntity? FindMostUrgentPatient(
            List<BaseUnitEntity> party,
            out bool hasFreshInjury,
            out float lowestHpPct)
        {
            BaseUnitEntity? best = null;
            hasFreshInjury = false;
            lowestHpPct = 100f;
            float threshold = Main.Settings.OutOfCombatHealThresholdPercent;

            for (int i = 0; i < party.Count; i++)
            {
                BaseUnitEntity unit = party[i];
                if (unit == null || !unit.IsInGame || unit.LifeState.IsDead || unit is StarshipEntity || unit.Health == null)
                {
                    continue;
                }

                int maxHp = Math.Max(1, unit.Health.MaxHitPoints);
                float hpPct = (unit.Health.HitPointsLeft * 100f) / maxHp;
                bool injured = unit.Health.WoundFreshStacks > 0;

                if (!injured && hpPct >= threshold)
                {
                    continue;
                }

                if (best == null || (injured && !hasFreshInjury) || (injured == hasFreshInjury && hpPct < lowestHpPct))
                {
                    best = unit;
                    hasFreshInjury = injured;
                    lowestHpPct = hpPct;
                }
            }

            return best;
        }

        private static bool TryUseFreeHealingAbility(List<BaseUnitEntity> party, BaseUnitEntity patient, bool needsInjuryRemoval)
        {
            BaseUnitEntity? bestHealer = null;
            AbilityData? bestAbility = null;
            int bestMedicae = int.MinValue;

            for (int i = 0; i < party.Count; i++)
            {
                BaseUnitEntity candidate = party[i];
                if (candidate == null || !candidate.IsInGame || candidate.LifeState.IsDead || candidate is StarshipEntity || candidate.Abilities == null)
                {
                    continue;
                }

                if (!SpottedTrapAvoidance.IsPathSafeFromHazards(candidate, patient))
                {
                    continue;
                }

                int medicae = GetMedicaeSkill(candidate);

                foreach (Ability ability in candidate.Abilities.Enumerable)
                {
                    AbilityData? data = ability?.Data;
                    if (data == null || data.Blueprint == null || data.SourceItem != null || !data.IsAvailable)
                    {
                        continue;
                    }

                    if (!IsFreeHealAbility(data.Blueprint, needsInjuryRemoval))
                    {
                        continue;
                    }

                    var target = new TargetWrapper(patient);
                    if (!data.CanTarget(target))
                    {
                        continue;
                    }

                    if (medicae > bestMedicae)
                    {
                        bestMedicae = medicae;
                        bestHealer = candidate;
                        bestAbility = data;
                    }
                }
            }

            if (bestHealer != null && bestAbility != null)
            {
                Main.Log($"[Triage] {bestHealer.CharacterName} casting free heal '{bestAbility.Name}' on {patient.CharacterName}.");
                bestHealer.Commands.Run(new UnitUseAbilityParams(bestAbility, new TargetWrapper(patient)));
                return true;
            }

            return false;
        }

        private static bool TryUseBestBeltMedkit(
            List<BaseUnitEntity> party,
            BaseUnitEntity patient,
            bool needsInjuryRemoval,
            bool isEmergency)
        {
            BaseUnitEntity? bestHealer = null;
            BeltConsumableInfo? bestMedkit = null;
            int bestScore = int.MinValue;

            for (int i = 0; i < party.Count; i++)
            {
                BaseUnitEntity candidate = party[i];
                if (candidate == null || !candidate.IsInGame || candidate.LifeState.IsDead || candidate is StarshipEntity)
                {
                    continue;
                }

                int totalMedkits = BeltConsumableScanner.CountTotalMedkitUses(candidate);
                if (!isEmergency && totalMedkits <= Main.Settings.KeepReserveMedkits)
                {
                    continue;
                }

                List<BeltConsumableInfo> consumables = BeltConsumableScanner.ScanEquippedBelt(candidate, respectPermissions: true);
                int medicae = GetMedicaeSkill(candidate);

                for (int j = 0; j < consumables.Count; j++)
                {
                    BeltConsumableInfo info = consumables[j];
                    if (info.Category != BeltConsumableCategory.HealAlly
                        && info.Category != BeltConsumableCategory.HealSelf
                        && info.Category != BeltConsumableCategory.InjuryRemoval)
                    {
                        continue;
                    }

                    if (needsInjuryRemoval && !info.RemovesInjuries && !info.HealsHp)
                    {
                        continue;
                    }

                    if (!info.AbilityData.IsAvailable)
                    {
                        continue;
                    }

                    var target = new TargetWrapper(patient);
                    if (!info.AbilityData.CanTarget(target))
                    {
                        continue;
                    }

                    // Prefer highest Medicae; slight bonus for injury removal when needed; slight penalty for self-heal fallback if a dedicated medic exists
                    int score = medicae * 10 + (needsInjuryRemoval && info.RemovesInjuries ? 500 : 0) + (candidate == patient ? 0 : 20);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestHealer = candidate;
                        bestMedkit = info;
                    }
                }
            }

            if (bestHealer != null && bestMedkit != null)
            {
                Main.Log($"[Triage] {bestHealer.CharacterName} (Medicae {GetMedicaeSkill(bestHealer)}) using belt '{bestMedkit.Item.Name}' on {patient.CharacterName} (Emergency={isEmergency}).");
                bestHealer.Commands.Run(new UnitUseAbilityParams(bestMedkit.AbilityData, new TargetWrapper(patient)));
                return true;
            }

            return false;
        }

        private static int GetMedicaeSkill(BaseUnitEntity unit)
        {
            return unit.Stats?.GetStatOptional(StatType.SkillMedicae)?.ModifiedValue ?? 0;
        }

        private static bool IsFreeHealAbility(BlueprintAbility bp, bool needsInjuryRemoval)
        {
            if (bp.ComponentsArray == null)
            {
                return false;
            }

            bool heals = false;
            bool removesInjury = false;

            for (int i = 0; i < bp.ComponentsArray.Length; i++)
            {
                if (bp.ComponentsArray[i] is AbilityEffectRunAction runAction && runAction.Actions?.Actions != null)
                {
                    GameAction[] actions = runAction.Actions.Actions;
                    for (int j = 0; j < actions.Length; j++)
                    {
                        GameAction action = actions[j];
                        if (action == null)
                        {
                            continue;
                        }

                        string typeName = action.GetType().Name;
                        if (action is ContextActionHealTarget || typeName.IndexOf("Heal", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            heals = true;
                        }
                        if (typeName.IndexOf("Wound", StringComparison.OrdinalIgnoreCase) >= 0
                            || typeName.IndexOf("Injury", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            removesInjury = true;
                        }
                    }
                }
            }

            return needsInjuryRemoval ? (removesInjury || heals) : heals;
        }
    }
}
