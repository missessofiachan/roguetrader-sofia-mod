using System;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UI.Models;
using Kingmaker.UI.Selection;
using Kingmaker.View;
using UnityEngine;

namespace SofiasAISuite.Exploration
{
    public static class SoloSelectionController
    {
        private static bool _manualOverrideActive;
        private static bool _isInternalSelection;
        private static bool _wasInCombat;
        private static float _nextCheckTime;

        public static bool IsManualOverrideActive => _manualOverrideActive;

        public static void Reset()
        {
            _manualOverrideActive = false;
            _isInternalSelection = false;
            _wasInCombat = false;
            _nextCheckTime = 0f;
        }

        public static void NotifyManualUnitSelection(BaseUnitEntity? selectedUnit)
        {
            if (_isInternalSelection || selectedUnit == null)
            {
                return;
            }

            if (selectedUnit.IsMainCharacter)
            {
                if (_manualOverrideActive)
                {
                    _manualOverrideActive = false;
                    Main.LogVerbose("SoloSelectionController: Lord Captain re-selected; resuming solo auto-focus.");
                }
            }
            else if (selectedUnit.IsInPlayerParty)
            {
                if (!_manualOverrideActive)
                {
                    _manualOverrideActive = true;
                    Main.LogVerbose($"SoloSelectionController: Manual companion selection ({selectedUnit.CharacterName}); suspending auto-focus.");
                }
            }
        }

        public static void Update()
        {
            try
            {
                if (!Main.IsEnabled || Main.Settings == null || !Main.Settings.SkyrimSoloExploration)
                {
                    return;
                }

                Game? game = Game.Instance;
                if (game?.Player == null || game.TurnController == null || game.RootUiContext == null)
                {
                    return;
                }

                bool inCombat = game.Player.IsInCombat || game.TurnController.TurnBasedModeActive;
                if (_wasInCombat && !inCombat)
                {
                    // Combat just ended: clear manual override so exploration returns to Lord Captain
                    _manualOverrideActive = false;
                }
                _wasInCombat = inCombat;

                if (inCombat)
                {
                    return;
                }

                // Pause completely during dialogue, cutscenes, world map, space combat, star system, fullscreen UI, or ship bridge management
                if (game.CurrentMode != GameModeType.Default)
                {
                    return;
                }

                if (game.RootUiContext.FullScreenUIType != FullScreenUIType.Unknown)
                {
                    return;
                }

                if (game.Player.CapitalPartyMode)
                {
                    return;
                }

                // Detect party-select hotkeys (F1-F6 or 1-6)
                CheckPartyHotkeys();

                if (_manualOverrideActive)
                {
                    return;
                }

                // Throttle selection enforcement slightly to avoid per-frame UI churn
                float now = Time.realtimeSinceStartup;
                if (now < _nextCheckTime)
                {
                    return;
                }
                _nextCheckTime = now + 0.25f;

                EnforceLordCaptainSelection(game);
            }
            catch (Exception ex)
            {
                Main.Error("SoloSelectionController.Update()", ex);
            }
        }

        private static void CheckPartyHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.F1) || Input.GetKeyDown(KeyCode.Alpha1))
            {
                if (_manualOverrideActive)
                {
                    _manualOverrideActive = false;
                    Main.LogVerbose("SoloSelectionController: Party hotkey 1/F1 pressed; resuming solo auto-focus.");
                }
                return;
            }

            if (Input.GetKeyDown(KeyCode.F2) || Input.GetKeyDown(KeyCode.F3)
                || Input.GetKeyDown(KeyCode.F4) || Input.GetKeyDown(KeyCode.F5)
                || Input.GetKeyDown(KeyCode.F6)
                || Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Alpha3)
                || Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Alpha5)
                || Input.GetKeyDown(KeyCode.Alpha6))
            {
                if (!_manualOverrideActive)
                {
                    _manualOverrideActive = true;
                    Main.LogVerbose("SoloSelectionController: Companion hotkey pressed; suspending auto-focus.");
                }
            }
        }

        private static void EnforceLordCaptainSelection(Game game)
        {
            BaseUnitEntity? mc = game.Player.MainCharacterEntity;
            if (mc == null || !mc.IsInGame || mc.LifeState.IsDead || mc.View == null)
            {
                return;
            }

            SelectionManagerBase? selectionManager = SelectionManagerBase.Instance;
            if (selectionManager == null)
            {
                return;
            }

            var selectedUnits = game.SelectionCharacter?.SelectedUnits;
            if (selectedUnits != null && selectedUnits.Count == 1 && selectedUnits[0] == mc)
            {
                return;
            }

            try
            {
                _isInternalSelection = true;
                selectionManager.SelectUnit(mc.View, single: true, sendSelectionEvent: true, ask: false);
            }
            finally
            {
                _isInternalSelection = false;
            }
        }
    }

    [HarmonyPatch(typeof(SelectionManagerBase), nameof(SelectionManagerBase.SwitchSelectionUnitInGroup))]
    internal static class SelectionManagerBase_SwitchSelectionUnitInGroup_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(BaseUnitEntity data)
        {
            try
            {
                SoloSelectionController.NotifyManualUnitSelection(data);
            }
            catch (Exception ex)
            {
                Main.Error("SelectionManagerBase_SwitchSelectionUnitInGroup_Patch", ex);
            }
        }
    }

    [HarmonyPatch(typeof(SelectionManagerBase), nameof(SelectionManagerBase.SelectUnit))]
    internal static class SelectionManagerBase_SelectUnit_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(UnitEntityView unit)
        {
            try
            {
                if (unit?.Data is BaseUnitEntity baseUnit)
                {
                    SoloSelectionController.NotifyManualUnitSelection(baseUnit);
                }
            }
            catch (Exception ex)
            {
                Main.Error("SelectionManagerBase_SelectUnit_Patch", ex);
            }
        }
    }
}
