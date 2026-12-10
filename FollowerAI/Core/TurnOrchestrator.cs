using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using FollowerAI.Spatial;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.TurnBased;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.UnitLogic.Abilities;
using UnityEngine;

namespace FollowerAI.Core
{
    public enum OrchestratorState
    {
        Idle,
        Thinking,
        ExecutingAction,
        WaitingForAnimation,
        Complete
    }

    public static class TurnOrchestrator
    {
        public static OrchestratorState State { get; private set; } = OrchestratorState.Idle;

        private static string? _activeUnitId;
        private static int _activeCombatRound = -1;
        private static int _actionsTakenThisTurn;
        private static float _turnStartRealtime;
        private static bool _endTurnDispatched;

        public static void Reset(string? reason = null)
        {
            if (State != OrchestratorState.Idle && !string.IsNullOrEmpty(reason))
            {
                Main.LogVerbose($"TurnOrchestrator reset: {reason}");
            }

            State = OrchestratorState.Idle;
            _activeUnitId = null;
            _activeCombatRound = -1;
            _actionsTakenThisTurn = 0;
            _turnStartRealtime = 0f;
            _endTurnDispatched = false;
        }

        public static void Tick(TurnController turnController)
        {
            try
            {
                if (!Main.IsEnabled || Main.Settings == null || ControlModeState.IsPaused)
                {
                    if (State != OrchestratorState.Idle)
                    {
                        Reset("Mod disabled or paused");
                    }
                    return;
                }

                // Never interfere with Space Combat / Voidship turns, roaming turns, preparation/deployment, or non-player turns.
                if (turnController == null
                    || !turnController.TurnBasedModeActive
                    || turnController.IsSpaceCombat
                    || turnController.IsRoamingTurn
                    || turnController.IsPreparationTurn
                    || !turnController.IsPlayerTurn)
                {
                    if (State != OrchestratorState.Idle)
                    {
                        Reset("Not an active ground player turn");
                    }
                    return;
                }

                if (!(turnController.CurrentUnit is BaseUnitEntity unit) || unit is StarshipEntity)
                {
                    if (State != OrchestratorState.Idle)
                    {
                        Reset("Current unit is not a ground BaseUnitEntity");
                    }
                    return;
                }

                if (!ControlModeState.ShouldAiControlUnit(unit))
                {
                    if (State != OrchestratorState.Idle)
                    {
                        Reset($"Unit {unit.CharacterName} is manual under mode {Main.Settings.ActiveControlMode}");
                    }
                    return;
                }

                // Detect new turn for this unit (or round change)
                if (_activeUnitId != unit.UniqueId || _activeCombatRound != turnController.CombatRound)
                {
                    _activeUnitId = unit.UniqueId;
                    _activeCombatRound = turnController.CombatRound;
                    _actionsTakenThisTurn = 0;
                    _turnStartRealtime = Time.realtimeSinceStartup;
                    _endTurnDispatched = false;
                    State = OrchestratorState.Thinking;

                    Main.LogVerbose($"Intercepted turn for {unit.CharacterName} (Round {_activeCombatRound}, Mode={Main.Settings.ActiveControlMode}).");
                }

                // Softlock Watchdog check
                float elapsed = Time.realtimeSinceStartup - _turnStartRealtime;
                if (elapsed >= Main.Settings.TurnWatchdogSeconds)
                {
                    Main.Log($"[Watchdog] Turn for {unit.CharacterName} exceeded {Main.Settings.TurnWatchdogSeconds:F1}s (State={State}, Actions={_actionsTakenThisTurn}). Forcing turn end.");
                    ForceEndTurn(turnController, unit);
                    return;
                }

                // MaxActionsPerTurn cap check
                if (_actionsTakenThisTurn >= Main.Settings.MaxActionsPerTurn && State != OrchestratorState.Complete)
                {
                    Main.Log($"[Cap] Unit {unit.CharacterName} reached MaxActionsPerTurn ({Main.Settings.MaxActionsPerTurn}). Ending turn.");
                    State = OrchestratorState.Complete;
                }

                switch (State)
                {
                    case OrchestratorState.Idle:
                        State = OrchestratorState.Thinking;
                        break;

                    case OrchestratorState.Thinking:
                        if (IsUnitBusy(unit))
                        {
                            State = OrchestratorState.WaitingForAnimation;
                            break;
                        }

                        // Phase 1 Diagnostic Stub: log unit state and cleanly end turn.
                        LogPhase1Diagnostic(unit);
                        State = OrchestratorState.ExecutingAction;
                        break;

                    case OrchestratorState.ExecutingAction:
                        // Phase 1 has no combat action dispatch yet; increment stub counter and transition.
                        _actionsTakenThisTurn++;
                        State = OrchestratorState.WaitingForAnimation;
                        break;

                    case OrchestratorState.WaitingForAnimation:
                        if (IsUnitBusy(unit))
                        {
                            return;
                        }

                        // Phase 1 stub completes after 1 diagnostic pass.
                        State = OrchestratorState.Complete;
                        break;

                    case OrchestratorState.Complete:
                        TryFinishTurn(turnController, unit);
                        break;
                }
            }
            catch (Exception ex)
            {
                Main.Error("TurnOrchestrator.Tick()", ex);
                try
                {
                    if (turnController != null && turnController.IsPlayerTurn && turnController.CurrentUnit is BaseUnitEntity currentUnit)
                    {
                        ForceEndTurn(turnController, currentUnit);
                    }
                    else
                    {
                        Reset("Recovered from exception");
                    }
                }
                catch (Exception innerEx)
                {
                    Main.Error("TurnOrchestrator.Tick() recovery failed", innerEx);
                    Reset("Recovery failed");
                }
            }
        }

        private static bool IsUnitBusy(BaseUnitEntity unit)
        {
            if (unit.IsBusy)
            {
                return true;
            }

            if (unit.Commands != null && unit.Commands.HasRunningOrQueuedCommands)
            {
                return true;
            }

            return false;
        }

        private static void TryFinishTurn(TurnController turnController, BaseUnitEntity unit)
        {
            if (_endTurnDispatched || turnController.EndTurnRequested || turnController.EndingTurn)
            {
                return;
            }

            if (turnController.CanEndTurn)
            {
                _endTurnDispatched = true;
                turnController.TryEndPlayerTurn(unit);
                Main.LogVerbose($"Cleanly ended turn for {unit.CharacterName} via TryEndPlayerTurn.");
            }
        }

        private static void ForceEndTurn(TurnController turnController, BaseUnitEntity unit)
        {
            _endTurnDispatched = true;
            State = OrchestratorState.Complete;

            if (turnController.CanEndTurn)
            {
                turnController.TryEndPlayerTurn(unit);
            }
            else
            {
                turnController.RequestEndTurn();
            }
        }

        private static void LogPhase1Diagnostic(BaseUnitEntity unit)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"=== Phase 1 Turn Diagnostic: {unit.CharacterName} ===");
            sb.AppendLine($"  UniqueId: {unit.UniqueId} | IsMainCharacter: {unit.IsMainCharacter} | IsPet: {unit.IsPet} (Master: {unit.Master?.CharacterName ?? "None"})");

            // Archetypes / Career Paths
            var archetypes = new List<string>();
            if (unit.Progression != null)
            {
                foreach (var (bp, rank) in unit.Progression.AllCareerPaths)
                {
                    if (bp != null)
                    {
                        archetypes.Add($"{bp.Name} (Rank {rank})");
                    }
                }
            }
            sb.AppendLine($"  Archetypes: {(archetypes.Count > 0 ? string.Join(", ", archetypes) : "None")}");

            // AP / MP
            int ap = unit.CombatState?.ActionPointsYellow ?? 0;
            int apMax = unit.CombatState?.ActionPointsYellowMax ?? 0;
            float mp = unit.CombatState?.ActionPointsBlue ?? 0f;
            float mpMax = unit.CombatState?.ActionPointsBlueMax ?? 0f;
            sb.AppendLine($"  AP: {ap}/{apMax} | MP: {mp:F1}/{mpMax:F1}");

            // HP%
            int hpLeft = unit.Health?.HitPointsLeft ?? 0;
            int hpMax = unit.Health?.MaxHitPoints ?? 1;
            float hpPct = hpMax > 0 ? (hpLeft * 100f / hpMax) : 0f;
            sb.AppendLine($"  HP: {hpLeft}/{hpMax} ({hpPct:F1}%)");

            // Equipped Weapon Sets
            if (unit.Body?.HandsEquipmentSets != null)
            {
                int activeSetIdx = unit.Body.CurrentHandEquipmentSetIndex;
                var sets = new List<string>();
                for (int i = 0; i < unit.Body.HandsEquipmentSets.Count; i++)
                {
                    var set = unit.Body.HandsEquipmentSets[i];
                    string primary = set?.PrimaryHand?.MaybeItem?.Name ?? "Empty";
                    string secondary = set?.SecondaryHand?.MaybeItem?.Name ?? "Empty";
                    string activeTag = i == activeSetIdx ? "*" : "";
                    sets.Add($"Set{i}{activeTag}[{primary} / {secondary}]");
                }
                sb.AppendLine($"  Weapon Sets: {string.Join(" | ", sets)}");
            }

            // Belt-slot / QuickSlots items
            var beltItems = new List<string>();
            if (unit.Body?.QuickSlots != null)
            {
                for (int i = 0; i < unit.Body.QuickSlots.Length; i++)
                {
                    UsableSlot slot = unit.Body.QuickSlots[i];
                    ItemEntity? item = slot?.MaybeItem;
                    if (item != null)
                    {
                        beltItems.Add($"Slot{i}:{item.Name} (x{item.Count})");
                    }
                }
            }
            sb.AppendLine($"  Belt Items: {(beltItems.Count > 0 ? string.Join(", ", beltItems) : "None")}");

            // Usable Abilities
            var usableAbilities = new List<string>();
            if (unit.Abilities?.Enumerable != null)
            {
                foreach (Ability ability in unit.Abilities.Enumerable)
                {
                    if (ability?.Data != null && ability.Data.IsAvailable)
                    {
                        usableAbilities.Add($"{ability.Name} ({ability.Data.CalculateActionPointCost()}AP)");
                    }
                }
            }
            sb.AppendLine($"  Usable Abilities ({usableAbilities.Count}): {(usableAbilities.Count > 0 ? string.Join(", ", usableAbilities) : "None")}");

            Main.Log(sb.ToString());

            // Phase 3 Spatial Reasoning diagnostic: log top 3 candidate tiles and factor breakdowns
            ThreatMap threatMap = ThreatMap.Build(unit);
            threatMap.LogTopCandidates(3);
        }
    }

    [HarmonyPatch(typeof(TurnController), nameof(TurnController.Tick))]
    internal static class TurnController_Tick_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(TurnController __instance)
        {
            TurnOrchestrator.Tick(__instance);
        }
    }
}
