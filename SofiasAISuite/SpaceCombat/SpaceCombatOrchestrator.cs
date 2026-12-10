using System;
using System.Collections.Generic;
using SofiasAISuite.Core;
using Kingmaker;
using Kingmaker.Controllers.TurnBased;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Pathfinding;
using Kingmaker.UnitLogic.Commands;
using UnityEngine;

namespace SofiasAISuite.SpaceCombat
{
    public static class SpaceCombatOrchestrator
    {
        public static OrchestratorState State { get; private set; } = OrchestratorState.Idle;
        public static string LastBridgeThought { get; private set; } = "Bridge standing by";

        private static string? _activeShipId;
        private static int _activeRound = -1;
        private static int _actionsTaken;
        private static float _turnStartRealtime;
        private static bool _endTurnDispatched;
        private static bool _hasMovedThisTurn;
        private static readonly HashSet<string> UsedKeys = new HashSet<string>();
        private static SpaceActionPlan? _pendingPlan;

        public static void Reset(string? reason = null)
        {
            if (State != OrchestratorState.Idle && !string.IsNullOrEmpty(reason))
            {
                Main.LogVerbose($"SpaceCombatOrchestrator reset: {reason}");
            }

            State = OrchestratorState.Idle;
            _activeShipId = null;
            _activeRound = -1;
            _actionsTaken = 0;
            _turnStartRealtime = 0f;
            _endTurnDispatched = false;
            _hasMovedThisTurn = false;
            _pendingPlan = null;
            UsedKeys.Clear();
        }

        public static void Tick(TurnController turnController)
        {
            try
            {
                if (!Main.IsEnabled || Main.Settings == null || !Main.Settings.EnableSpaceCombatAI || ControlModeState.IsPaused)
                {
                    if (State != OrchestratorState.Idle)
                    {
                        Reset("Space AI disabled or paused");
                    }
                    return;
                }

                if (turnController == null
                    || !turnController.TurnBasedModeActive
                    || !turnController.IsSpaceCombat
                    || !turnController.IsPlayerTurn)
                {
                    if (State != OrchestratorState.Idle)
                    {
                        Reset("Not an active player Space Combat turn");
                    }
                    return;
                }

                if (!(turnController.CurrentUnit is StarshipEntity ship))
                {
                    return;
                }

                if (_activeShipId != ship.UniqueId || _activeRound != turnController.CombatRound)
                {
                    _activeShipId = ship.UniqueId;
                    _activeRound = turnController.CombatRound;
                    _actionsTaken = 0;
                    _turnStartRealtime = Time.realtimeSinceStartup;
                    _endTurnDispatched = false;
                    _hasMovedThisTurn = false;
                    _pendingPlan = null;
                    UsedKeys.Clear();
                    State = OrchestratorState.Thinking;
                    Main.LogVerbose($"[SpaceAI] Intercepted turn for {ship.CharacterName} (SoftUnit={ship.IsSoftUnit}, Round {_activeRound}).");
                }

                // Wall-clock watchdog (default 10s for longer ship volleys/movement)
                float elapsed = Time.realtimeSinceStartup - _turnStartRealtime;
                if (elapsed >= Main.Settings.SpaceTurnWatchdogSeconds)
                {
                    Main.Log($"[SpaceAI Watchdog] {ship.CharacterName} exceeded {Main.Settings.SpaceTurnWatchdogSeconds:F1}s. Forcing turn end.");
                    ForceEndTurn(turnController, ship);
                    return;
                }

                if (_actionsTaken >= Main.Settings.MaxSpaceActionsPerTurn && State != OrchestratorState.Complete)
                {
                    Main.Log($"[SpaceAI Cap] {ship.CharacterName} reached MaxSpaceActionsPerTurn ({Main.Settings.MaxSpaceActionsPerTurn}).");
                    State = OrchestratorState.Complete;
                }

                switch (State)
                {
                    case OrchestratorState.Idle:
                        State = OrchestratorState.Thinking;
                        break;

                    case OrchestratorState.Thinking:
                        if (IsShipBusy(ship))
                        {
                            State = OrchestratorState.WaitingForAnimation;
                            break;
                        }

                        _pendingPlan = PlanNextSpaceAction(ship);
                        if (_pendingPlan == null || _pendingPlan.IsEndTurn)
                        {
                            State = OrchestratorState.Complete;
                        }
                        else
                        {
                            State = OrchestratorState.ExecutingAction;
                        }
                        break;

                    case OrchestratorState.ExecutingAction:
                        ExecuteSpacePlan(ship, _pendingPlan);
                        _pendingPlan = null;
                        _actionsTaken++;
                        State = OrchestratorState.WaitingForAnimation;
                        break;

                    case OrchestratorState.WaitingForAnimation:
                        if (IsShipBusy(ship))
                        {
                            return;
                        }
                        State = OrchestratorState.Thinking;
                        break;

                    case OrchestratorState.Complete:
                        TryFinishTurn(turnController, ship);
                        break;
                }
            }
            catch (Exception ex)
            {
                Main.Error("SpaceCombatOrchestrator.Tick()", ex);
                try
                {
                    if (turnController != null && turnController.IsPlayerTurn && turnController.CurrentUnit is StarshipEntity currentShip)
                    {
                        ForceEndTurn(turnController, currentShip);
                    }
                    else
                    {
                        Reset("Recovered from exception");
                    }
                }
                catch
                {
                    Reset("Recovery failed");
                }
            }
        }

        private static SpaceActionPlan PlanNextSpaceAction(StarshipEntity ship)
        {
            CollectSpaceEntities(ship, out List<StarshipEntity> enemyShips, out List<StarshipEntity> enemySoftUnits, out List<StarshipEntity> alliedShips);

            if (enemyShips.Count == 0 && enemySoftUnits.Count == 0)
            {
                return SpaceActionPlan.End("All hostiles neutralized");
            }

            if (ship.IsSoftUnit)
            {
                return OrdnanceAndArcScorer.PlanSoftUnitAction(ship, enemyShips, enemySoftUnits, UsedKeys)
                       ?? SpaceActionPlan.End("Soft unit complete");
            }

            // Window A (Pre-Movement): Helmsman boosts & Enginseer repairs
            if (!_hasMovedThisTurn)
            {
                SpaceActionPlan? preMove = BridgePostEvaluator.EvaluateWindow(ship, BridgePostWindow.PreMovement, enemyShips, UsedKeys);
                if (preMove != null)
                {
                    return preMove;
                }
            }

            // Window B (Pre-Fire): Ordnance/Whispers buffs & Voidship Ultimates
            SpaceActionPlan? preFire = BridgePostEvaluator.EvaluateWindow(ship, BridgePostWindow.PreFire, enemyShips, UsedKeys);
            if (preFire != null)
            {
                return preFire;
            }

            // Weapon Fire & Launch Bay deployment (if targets are in arc right now)
            SpaceActionPlan? fire = OrdnanceAndArcScorer.ScoreBestWeaponOrLaunchAction(ship, enemyShips, enemySoftUnits, alliedShips, UsedKeys);
            if (fire != null)
            {
                return fire;
            }

            // Movement: navigate to optimal (Hex, FinalFacing) for arcs + shield facing
            if (!_hasMovedThisTurn)
            {
                StarshipMoveCandidate? move = StarshipNavigator.FindBestMoveEndpoint(ship, enemyShips, enemySoftUnits);
                if (move != null && Vector3.Distance(ship.Position, move.Position) > 1.0f)
                {
                    _hasMovedThisTurn = true;
                    return new SpaceActionPlan
                    {
                        IsMove = true,
                        MoveDestination = move.Position,
                        Score = move.TotalScore,
                        Summary = $"{ship.CharacterName} -> Maneuver & Pivot {move.BestPresentedQuadrant} Shield to hostiles"
                    };
                }
                _hasMovedThisTurn = true;
            }

            // Window C (Post-Movement / Defensive): Shield reinforcement/redistribution
            SpaceActionPlan? postDef = BridgePostEvaluator.EvaluateWindow(ship, BridgePostWindow.PostMovementDefensive, enemyShips, UsedKeys);
            if (postDef != null)
            {
                return postDef;
            }

            return SpaceActionPlan.End("All weapons fired & shields angled");
        }

        private static void ExecuteSpacePlan(StarshipEntity ship, SpaceActionPlan? plan)
        {
            if (plan == null)
            {
                return;
            }

            LastBridgeThought = plan.Summary;
            Main.Log($"[SpaceAI] {plan.Summary}");

            if (plan.IsMove)
            {
                ForcedPath? path = ship.Navigation?.FindPath(plan.MoveDestination);
                if (path != null && path.vectorPath != null && path.vectorPath.Count > 1)
                {
                    ship.Commands.Run(new UnitMoveToProperParams(path, 1f));
                }
                return;
            }

            if (plan.Ability != null && plan.Target != null)
            {
                UsedKeys.Add(BridgePostEvaluator.BuildDedupKey(plan.Ability, plan.Target));
                ship.Commands.Run(new UnitUseAbilityParams(plan.Ability, plan.Target));
            }
        }

        private static void CollectSpaceEntities(
            StarshipEntity self,
            out List<StarshipEntity> enemyShips,
            out List<StarshipEntity> enemySoftUnits,
            out List<StarshipEntity> alliedShips)
        {
            enemyShips = new List<StarshipEntity>();
            enemySoftUnits = new List<StarshipEntity>();
            alliedShips = new List<StarshipEntity>();

            if (Game.Instance?.State?.AllBaseAwakeUnits == null)
            {
                return;
            }

            foreach (BaseUnitEntity u in Game.Instance.State.AllBaseAwakeUnits)
            {
                if (!(u is StarshipEntity other) || !other.IsInGame || other.LifeState.IsDead)
                {
                    continue;
                }

                if (self.CombatGroup.IsEnemy(other))
                {
                    if (other.IsSoftUnit) enemySoftUnits.Add(other);
                    else enemyShips.Add(other);
                }
                else
                {
                    alliedShips.Add(other);
                }
            }
        }

        private static bool IsShipBusy(StarshipEntity ship)
        {
            return ship.IsBusy || (ship.Commands != null && ship.Commands.HasRunningOrQueuedCommands);
        }

        private static void TryFinishTurn(TurnController turnController, StarshipEntity ship)
        {
            if (_endTurnDispatched || turnController.EndTurnRequested || turnController.EndingTurn)
            {
                return;
            }

            if (turnController.CanEndTurn)
            {
                _endTurnDispatched = true;
                turnController.TryEndPlayerTurn(ship);
            }
        }

        private static void ForceEndTurn(TurnController turnController, StarshipEntity ship)
        {
            _endTurnDispatched = true;
            State = OrchestratorState.Complete;

            if (turnController.CanEndTurn)
            {
                turnController.TryEndPlayerTurn(ship);
            }
            else
            {
                turnController.RequestEndTurn();
            }
        }
    }
}
