using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using SofiasAISuite.Concurrency;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Handlers;
using SofiasAISuite.SpaceCombat;
using SofiasAISuite.Spatial;
using HarmonyLib;
using Kingmaker.Controllers.TurnBased;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Pathfinding;
using Kingmaker.UnitLogic.Commands;
using UnityEngine;

namespace SofiasAISuite.Core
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
        public static string LastDecisionSummary { get; private set; } = "Idle — waiting for AI turn";

        private static string? _activeUnitId;
        private static int _activeCombatRound = -1;
        private static int _actionsTakenThisTurn;
        private static float _turnStartRealtime;
        private static bool _endTurnDispatched;
        private static TurnPlanContext _turnContext = new TurnPlanContext();
        private static PlannedAction? _pendingAction;
        private static string? _lastDispatchedActionKey;
        private static int _apBeforeLastAction;
        private static float _mpBeforeLastAction;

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
            _pendingAction = null;
            _turnContext = new TurnPlanContext();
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
                    _pendingAction = null;
                    _turnContext = new TurnPlanContext();
                    State = OrchestratorState.Thinking;

                    CombatRole role = RoleDetector.DetectRole(unit);
                    Main.LogVerbose($"Intercepted turn for {unit.CharacterName} (Round {_activeCombatRound}, Role={role}, Mode={Main.Settings.ActiveControlMode}).");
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

                        _pendingAction = PhasedTurnPlanner.PlanNextAction(unit, _turnContext);
                        if (_pendingAction == null || _pendingAction.Kind == ActionKind.EndTurn)
                        {
                            Main.LogVerbose($"[{unit.CharacterName}] Ending turn: {_pendingAction?.Reason ?? "No action"}");
                            State = OrchestratorState.Complete;
                        }
                        else
                        {
                            State = OrchestratorState.ExecutingAction;
                        }
                        break;

                    case OrchestratorState.ExecutingAction:
                        ExecutePlannedAction(unit, _pendingAction);
                        _pendingAction = null;
                        _actionsTakenThisTurn++;
                        State = OrchestratorState.WaitingForAnimation;
                        break;

                    case OrchestratorState.WaitingForAnimation:
                        if (IsUnitBusy(unit))
                        {
                            return;
                        }

                        // Zero-state-change loop guard: if an ability didn't spend AP or MP, mark it failed for this turn
                        if (!string.IsNullOrEmpty(_lastDispatchedActionKey))
                        {
                            int curAp = unit.CombatState?.ActionPointsYellow ?? 0;
                            float curMp = unit.CombatState?.ActionPointsBlue ?? 0f;
                            if (curAp == _apBeforeLastAction && Math.Abs(curMp - _mpBeforeLastAction) < 0.01f)
                            {
                                _turnContext.FailedActionKeys.Add(_lastDispatchedActionKey!);
                            }
                            _lastDispatchedActionKey = null;
                        }

                        // Re-evaluate live state after every completed action
                        State = OrchestratorState.Thinking;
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

        private static void ExecutePlannedAction(BaseUnitEntity unit, PlannedAction? action)
        {
            if (action == null)
            {
                return;
            }

            string summary = $"{unit.CharacterName} [{RoleDetector.DetectRole(unit)}] -> {action.Reason} (Score: {action.Score:F0})";
            LastDecisionSummary = summary;
            Main.Log($"[AI] {summary}");

            switch (action.Kind)
            {
                case ActionKind.UseAbility:
                    if (action.Ability != null && action.Target != null)
                    {
                        string guid = action.Ability.Blueprint?.AssetGuid ?? action.Ability.Name;
                        if (action.Ability.Blueprint != null)
                        {
                            _turnContext.UsedAbilityGuids.Add(guid);
                        }
                        _apBeforeLastAction = unit.CombatState?.ActionPointsYellow ?? 0;
                        _mpBeforeLastAction = unit.CombatState?.ActionPointsBlue ?? 0f;
                        _lastDispatchedActionKey = $"{guid}::{action.Target.Entity?.UniqueId ?? "pt"}";
                        ArchMilitantVersatilityHandler.RecordAttackUsed(unit, action.Ability);
                        unit.Commands.Run(new UnitUseAbilityParams(action.Ability, action.Target));
                    }
                    break;

                case ActionKind.SwapWeaponSet:
                    if (action.SwapSetIndex >= 0 && unit.Body != null)
                    {
                        unit.Body.CurrentHandEquipmentSetIndex = action.SwapSetIndex;
                    }
                    break;

                case ActionKind.Move:
                    if (action.MoveTile != null && unit.MovementAgent != null)
                    {
                        float maxMp = unit.CombatState?.ActionPointsBlue ?? 0f;
                        ForcedPath? forced = PathBuilder.BuildCombatMovePath(unit, action.MoveTile.Node, maxMp);
                        if (forced != null)
                        {
                            unit.Commands.Run(new UnitMoveToProperParams(forced, 1f));
                        }
                    }
                    break;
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
    }

    internal static class CriticalHealthAutoPause
    {
        private static readonly CriticalHealthPauseGuard Guard = new CriticalHealthPauseGuard();

        public static void Reset() => Guard.Reset();

        public static void Update(TurnController controller)
        {
            var general = Main.SuiteSettings?.General;
            bool enabled = Main.IsEnabled && Main.Settings?.ActiveControlMode == ControlMode.FullAutoBattler
                && general?.AutoPauseOnLordCaptainCritical == true;
            BaseUnitEntity? captain = Kingmaker.Game.Instance?.Player?.MainCharacterEntity;
            bool captainAlive = captain != null && !captain.LifeState.IsDead && captain.Health != null;
            float hpPercent = captainAlive ? UtilityScorer.GetHpPercent(captain!) : 0f;
            int threshold = general?.LordCaptainCriticalPausePercent ?? 25;
            if (!Guard.ShouldPause(enabled, controller.InCombat && !controller.IsSpaceCombat,
                ControlModeState.IsPaused, captainAlive, hpPercent, threshold)) return;

            ControlModeState.IsPaused = true;
            TurnOrchestrator.Reset("Lord Captain reached critical HP");
            WaveOrchestrator.Reset("Lord Captain reached critical HP");
            Hotkeys.Notify($"CRITICAL ALERT: Lord Captain <= {threshold}% HP — AI PAUSED (F8 to resume)");
        }
    }

    [HarmonyPatch(typeof(TurnController), nameof(TurnController.Tick))]
    internal static class TurnController_Tick_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(TurnController __instance)
        {
            if (__instance == null)
            {
                return;
            }

            try
            {
                CriticalHealthAutoPause.Update(__instance);
                if (__instance.IsSpaceCombat)
                {
                    SpaceCombatOrchestrator.Tick(__instance);
                }
                else if (__instance.IsAiTurn)
                {
                    EnemySwarmRunner.TryTickSwarm(__instance);
                }
                else if (!WaveOrchestrator.TryTickWave(__instance))
                {
                    TurnOrchestrator.Tick(__instance);
                }
            }
            catch (Exception ex)
            {
                Main.Error("TurnController_Tick_Patch.Postfix()", ex);
            }
        }
    }
}
