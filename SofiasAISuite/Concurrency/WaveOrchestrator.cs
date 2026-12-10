using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Brain;
using SofiasAISuite.Core;
using SofiasAISuite.Core.Brain;
using SofiasAISuite.Core.Synergy;
using SofiasAISuite.Handlers;
using SofiasAISuite.Spatial;
using HarmonyLib;
using Kingmaker.Controllers.TurnBased;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Pathfinding;
using Kingmaker.UnitLogic.Abilities.Components.Patterns;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.View;
using UnityEngine;

namespace SofiasAISuite.Concurrency
{
    public enum WaveUnitState
    {
        Ready,
        Animating,
        Done
    }

    internal sealed class WaveMember
    {
        public BaseUnitEntity Unit { get; }
        public TurnPlanContext Context { get; } = new TurnPlanContext();
        public WaveUnitState State { get; set; } = WaveUnitState.Ready;
        public int ActionsTaken { get; set; }
        public int ReplanAttempts { get; set; }
        public float NextAllowedDispatchTime { get; set; }
        public string LastShortAction { get; set; } = "Ready";
        public string ProjectedTargetId { get; set; } = string.Empty;
        public int ProjectedDamage { get; set; }
        public int OrderingId { get; set; }
        public int LastActionStage { get; set; }

        public WaveMember(BaseUnitEntity unit)
        {
            Unit = unit;
        }
    }

    public static class WaveOrchestrator
    {
        public static bool IsWaveActive { get; private set; }
        public static string LiveWaveTicker { get; private set; } = string.Empty;

        private static readonly List<WaveMember> ActiveWave = new List<WaveMember>();
        private static readonly System.Random Rng = new System.Random();

        private static BaseUnitEntity? _leadUnit;
        private static int _waveRound = -1;
        private static float _waveStartRealtime;
        private static bool _waveEndDispatched;
        private static bool _initialOrdering;
        private static WaveInitialOrderGate? _initialOrderGate;

        public static void Reset(string? reason = null)
        {
            if (IsWaveActive && !string.IsNullOrEmpty(reason))
            {
                Main.LogVerbose($"[Wave] Reset: {reason}");
            }

            IsWaveActive = false;
            ActiveWave.Clear();
            WaveReservationLedger.Clear();
            _leadUnit = null;
            _waveRound = -1;
            _waveStartRealtime = 0f;
            _waveEndDispatched = false;
            _initialOrdering = false;
            _initialOrderGate = null;
        }

        /// <summary>
        /// Attempts to run a concurrent wave for the current ground turn.
        /// Returns true if WaveOrchestrator owns this turn; returns false to fall back to sequential TurnOrchestrator.
        /// </summary>
        public static bool TryTickWave(TurnController turnController)
        {
            try
            {
                if (!Main.IsEnabled || Main.Settings == null || ControlModeState.IsPaused)
                {
                    if (IsWaveActive) Reset("Mod disabled or paused");
                    return false;
                }

                if (Main.Settings.ActiveWaveMode == WaveMode.Off)
                {
                    if (IsWaveActive) Reset("WaveMode set to Off");
                    return false;
                }

                if (turnController == null
                    || !turnController.TurnBasedModeActive
                    || turnController.IsSpaceCombat
                    || turnController.IsRoamingTurn
                    || turnController.IsPreparationTurn
                    || !turnController.IsPlayerTurn)
                {
                    if (IsWaveActive) Reset("Not an active ground player turn");
                    return false;
                }

                if (!(turnController.CurrentUnit is BaseUnitEntity currentUnit) || currentUnit is StarshipEntity)
                {
                    if (IsWaveActive) Reset("Current unit is not a ground BaseUnitEntity");
                    return false;
                }

                if (!ControlModeState.ShouldAiControlUnit(currentUnit))
                {
                    if (IsWaveActive) Reset("Current unit is manual");
                    return false;
                }

                // Circuit-Breaker 1: Cutscenes, Dialogue & Boss Phases
                if (WaveInterruptListener.IsGlobalInterruptActive())
                {
                    return IsWaveActive;
                }

                // Circuit-Breaker 2: Extra-Turn Solo Interrupt (e.g. Bring It Down! / Finest Hour!)
                if (WaveInterruptListener.IsExtraTurnInterruptActive(turnController, IsWaveActive ? _leadUnit : null))
                {
                    Main.LogVerbose("[Wave CB2] Extra-Turn / Interrupt detected; pausing wave for sequential resolution.");
                    return false;
                }

                // Start a new wave if none is active for this lead unit/round
                if (!IsWaveActive || _leadUnit != currentUnit || _waveRound != turnController.CombatRound)
                {
                    List<BaseUnitEntity> cluster = GatherConsecutiveWaveUnits(turnController, currentUnit);
                    if (cluster.Count < 2)
                    {
                        // Single unit: delegate straight to sequential TurnOrchestrator
                        return false;
                    }

                    BeginWave(turnController, currentUnit, cluster);
                }

                // Hard Wave Watchdog Timer (default 14s)
                float elapsed = Time.realtimeSinceStartup - _waveStartRealtime;
                if (elapsed >= Main.Settings.WaveWatchdogSeconds)
                {
                    Main.Log($"[Wave Watchdog] Wave exceeded {Main.Settings.WaveWatchdogSeconds:F1}s. Completing wave cleanly.");
                    CompleteWave(turnController);
                    return true;
                }

                WaveReservationLedger.PruneExpiredLanes();
                TickWaveMembers(turnController);

                if (ActiveWave.All(m => m.State == WaveUnitState.Done))
                {
                    CompleteWave(turnController);
                }

                return true;
            }
            catch (Exception ex)
            {
                Main.Error("WaveOrchestrator.TryTickWave()", ex);
                try
                {
                    if (turnController != null && turnController.IsPlayerTurn)
                    {
                        CompleteWave(turnController);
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
                return true;
            }
        }

        private static List<BaseUnitEntity> GatherConsecutiveWaveUnits(TurnController turnController, BaseUnitEntity leadUnit)
        {
            var cluster = new List<BaseUnitEntity> { leadUnit };

            bool foundLead = false;
            foreach (MechanicEntity entity in turnController.TurnOrder.CurrentRoundUnitsOrder)
            {
                if (entity == leadUnit)
                {
                    foundLead = true;
                    continue;
                }

                if (!foundLead)
                {
                    continue;
                }

                // Mode A: stop immediately upon hitting any non-AI unit, enemy, dead/incapacitated unit, or manual Lord Captain
                if (!(entity is BaseUnitEntity nextUnit)
                    || nextUnit is StarshipEntity
                    || !nextUnit.IsInGame
                    || nextUnit.LifeState.IsDead
                    || !nextUnit.IsInPlayerParty
                    || !ControlModeState.ShouldAiControlUnit(nextUnit))
                {
                    break;
                }

                cluster.Add(nextUnit);
            }

            return cluster;
        }

        private static void BeginWave(TurnController turnController, BaseUnitEntity leadUnit, List<BaseUnitEntity> cluster)
        {
            Reset();
            IsWaveActive = true;
            _leadUnit = leadUnit;
            _waveRound = turnController.CombatRound;
            _waveStartRealtime = Time.realtimeSinceStartup;
            _waveEndDispatched = false;

            int minMs = Math.Max(50, Main.Settings.WaveStaggerMinMs);
            int maxMs = Math.Max(minMs + 10, Main.Settings.WaveStaggerMaxMs);

            var early = new bool[cluster.Count];
            var setupCandidates = new bool[cluster.Count];
            bool hasSetup = false;
            if (Main.SuiteSettings.CombatGlobal.SynergyMicroOrderingInWaves)
            {
                List<BaseUnitEntity> allies = Game.Instance?.Player?.PartyAndPets ?? cluster;
                for (int i = 0; i < cluster.Count; i++)
                {
                    try
                    {
                        BaseUnitEntity unit = cluster[i];
                        using (CurrentUnitScope.Focus(turnController, unit))
                        {
                            var used = new HashSet<string>();
                            bool emergency = UtilityScorer.ScoreBestSurvivalAction(unit, allies, used) != null;
                            bool setup = UtilityScorer.ScoreBestPreOffenseSetup(
                                unit, RoleDetector.DetectRole(unit), ThreatMap.GetLivingEnemies(unit), allies, used) != null;
                            early[i] = emergency || setup;
                            setupCandidates[i] = setup;
                            hasSetup |= setup;
                        }
                    }
                    catch (Exception ex)
                    {
                        Main.Error($"WaveOrchestrator initial ordering ({cluster[i].CharacterName})", ex);
                        early[i] = true;
                    }
                }
            }

            float now = Time.realtimeSinceStartup;
            _initialOrdering = hasSetup;
            _initialOrderGate = hasSetup ? new WaveInitialOrderGate() : null;
            for (int i = 0; i < cluster.Count; i++)
            {
                if (early[i]) _initialOrderGate?.Register(i, setupCandidates[i]);
                var member = new WaveMember(cluster[i])
                {
                    OrderingId = i,
                    NextAllowedDispatchTime = now + (hasSetup
                        ? WaveMicroOrdering.InitialDelayMilliseconds(early[i], i) / 1000f
                        : (i == 0 ? 0f : (Rng.Next(minMs, maxMs) / 1000f) * i))
                };
                ActiveWave.Add(member);
            }

            string names = string.Join(", ", cluster.Select(u => u.CharacterName));
            Main.Log($"[Wave] Started Mode A concurrent wave ({cluster.Count} units, Round {_waveRound}): {names}");
        }

        private static void TickWaveMembers(TurnController turnController)
        {
            float now = Time.realtimeSinceStartup;
            int maxActions = Main.Settings.MaxActionsPerTurn;
            int minMs = Math.Max(50, Main.Settings.WaveStaggerMinMs);
            int maxMs = Math.Max(minMs + 10, Main.Settings.WaveStaggerMaxMs);

            List<WaveMember> dispatchOrder = _initialOrdering
                ? ActiveWave.OrderBy(m => m.ActionsTaken == 0 ? m.NextAllowedDispatchTime : float.MaxValue).ToList()
                : ActiveWave;
            for (int i = 0; i < dispatchOrder.Count; i++)
            {
                WaveMember member = dispatchOrder[i];
                if (member.State == WaveUnitState.Done)
                {
                    continue;
                }

                BaseUnitEntity unit = member.Unit;
                // Circuit-Breaker 3: AoO & Downed-Unit Isolation
                if (WaveInterruptListener.IsUnitIncapacitated(unit))
                {
                    ReleaseProjectedDamage(member);
                    _initialOrderGate?.TurnCompleted(member.OrderingId);
                    member.State = WaveUnitState.Done;
                    member.LastShortAction = "Downed/Incapacitated";
                    continue;
                }

                bool busy = unit.IsBusy || (unit.Commands != null && unit.Commands.HasRunningOrQueuedCommands);
                if (member.State == WaveUnitState.Animating)
                {
                    if (!busy)
                    {
                        ReleaseProjectedDamage(member);
                        _initialOrderGate?.ActionCompleted(member.OrderingId, member.LastActionStage);
                        member.State = WaveUnitState.Ready;
                        // Circuit-Breaker 4: Early Target-Death Re-Plan (instant re-plan if AP/MP remains)
                        bool hasUnusedAp = (unit.CombatState?.ActionPointsYellow ?? 0) > 0;
                        if (hasUnusedAp && member.ReplanAttempts < WaveInterruptListener.MaxReplanAttemptsPerUnit)
                        {
                            member.ReplanAttempts++;
                            member.NextAllowedDispatchTime = now;
                        }
                        else
                        {
                            member.NextAllowedDispatchTime = now + (Rng.Next(minMs, maxMs) / 1000f);
                        }
                    }
                    continue;
                }

                if (member.ActionsTaken >= maxActions)
                {
                    _initialOrderGate?.TurnCompleted(member.OrderingId);
                    member.State = WaveUnitState.Done;
                    continue;
                }

                if (busy || now < member.NextAllowedDispatchTime)
                {
                    continue;
                }

                if (_initialOrderGate?.HasPending == true && !_initialOrderGate.IsPending(member.OrderingId))
                {
                    continue;
                }

                // Serialized Intent, Concurrent Playback: focus CurrentUnitScope for planning + Rulebook dispatch
                using (CurrentUnitScope.Focus(turnController, unit))
                {
                    PlannedAction action = PhasedTurnPlanner.PlanNextAction(unit, member.Context);
                    if (action == null || action.Kind == ActionKind.EndTurn)
                    {
                        Main.LogVerbose($"[Wave:{unit.CharacterName}] Done ({action?.Reason ?? "No actions"})");
                        _initialOrderGate?.TurnCompleted(member.OrderingId);
                        member.State = WaveUnitState.Done;
                        continue;
                    }

                    DispatchWaveAction(unit, member, action);
                    member.LastActionStage = action.Stage;
                    member.ActionsTaken++;
                    member.State = WaveUnitState.Animating;
                }
            }
        }

        private static void DispatchWaveAction(BaseUnitEntity unit, WaveMember member, PlannedAction action)
        {
            member.LastShortAction = action.Kind == ActionKind.UseAbility
                ? (action.Reason.Contains("[Synergy]") ? "[Synergy] " : "") + (action.Ability?.Name ?? "Ability")
                : action.Kind.ToString();
            LiveWaveTicker = $"Wave [{ActiveWave.Count} Allies]: " + string.Join(" | ", ActiveWave.Select(m => $"{m.Unit.CharacterName}: {m.LastShortAction}"));
            Main.Log($"[Wave:{unit.CharacterName}] {action.Reason} (Score={action.Score:F0})");

            switch (action.Kind)
            {
                case ActionKind.Move:
                    if (action.MoveTile != null && unit.MovementAgent != null)
                    {
                        float maxMp = unit.CombatState?.ActionPointsBlue ?? 0f;
                        ForcedPath? forced = PathBuilder.BuildCombatMovePath(unit, action.MoveTile.Node, maxMp);
                        if (forced != null && WaveReservationLedger.TryReserveTile(unit, action.MoveTile.Node))
                        {
                            unit.Commands.Run(new UnitMoveToProperParams(forced, 1f));
                        }
                        else
                        {
                            Main.Log($"[Wave:{unit.CharacterName}] Move not dispatched: path unavailable or destination footprint reserved.");
                        }
                    }
                    break;

                case ActionKind.SwapWeaponSet:
                    if (action.SwapSetIndex >= 0 && unit.Body != null)
                    {
                        unit.Body.CurrentHandEquipmentSetIndex = action.SwapSetIndex;
                    }
                    break;

                case ActionKind.UseAbility:
                    if (action.Ability != null && action.Target != null)
                    {
                        if (action.Ability.Blueprint != null)
                        {
                            member.Context.UsedAbilityGuids.Add(action.Ability.Blueprint.AssetGuid);
                        }

                        // Record projected overkill damage & hot firing lanes
                        if (action.Target.Entity is BaseUnitEntity targetUnit)
                        {
                            if (unit.CombatGroup.IsEnemy(targetUnit))
                            {
                                if (!string.IsNullOrEmpty(targetUnit.UniqueId) && action.Ability.Blueprint != null
                                    && (action.Ability.Blueprint.IsWeaponAbility || action.Ability.Weapon != null
                                        || LiveAbilityTagClassifier.Classify(action.Ability.Blueprint).Contains(AbilityTag.DirectDamage)))
                                {
                                    var weapon = action.Ability.Weapon ?? unit.GetFirstWeapon();
                                    int estDmg = weapon?.Blueprint != null
                                        ? Math.Max(1, (weapon.Blueprint.WarhammerDamage + weapon.Blueprint.WarhammerMaxDamage) / 2)
                                        : 15;
                                    WaveReservationLedger.AddProjectedDamage(targetUnit, estDmg);
                                    member.ProjectedTargetId = targetUnit.UniqueId;
                                    member.ProjectedDamage = estDmg;
                                }
                            }

                            else if (action.Stage == 1)
                            {
                                WaveReservationLedger.TryLockSupport(targetUnit, "Heal");
                            }
                            else if (action.Stage == 2)
                            {
                                WaveReservationLedger.TryLockSupport(targetUnit, action.Ability.Blueprint?.AssetGuid ?? "Buff");
                            }
                        }

                        OrientedPatternData pattern = action.Ability.GetPattern(action.Target, unit.Position);
                        if (!pattern.IsEmpty)
                        {
                            WaveReservationLedger.RegisterHotFiringLane(pattern.Nodes, 1.5f);
                        }

                        ArchMilitantVersatilityHandler.RecordAttackUsed(unit, action.Ability);
                        unit.Commands.Run(new UnitUseAbilityParams(action.Ability, action.Target));
                    }
                    break;
            }
        }

        private static void ReleaseProjectedDamage(WaveMember member)
        {
            if (member.ProjectedDamage <= 0) return;
            WaveReservationLedger.ReleaseProjectedDamage(member.ProjectedTargetId, member.ProjectedDamage);
            member.ProjectedTargetId = string.Empty;
            member.ProjectedDamage = 0;
        }

        private static void CompleteWave(TurnController turnController)
        {
            if (_waveEndDispatched)
            {
                return;
            }

            _waveEndDispatched = true;

            // Mark non-lead wave units as having acted this round so TurnController advances cleanly past the batch
            for (int i = 1; i < ActiveWave.Count; i++)
            {
                BaseUnitEntity u = ActiveWave[i].Unit;
                if (u != null && u.Initiative != null)
                {
                    u.Initiative.LastTurn = turnController.GameRound;
                }
            }

            Main.LogVerbose($"[Wave] Completed wave ({ActiveWave.Count} units). Advancing TurnController.");

            if (_leadUnit != null && turnController.CanEndTurn)
            {
                turnController.TryEndPlayerTurn(_leadUnit);
            }
            else
            {
                turnController.RequestEndTurn();
            }

            Reset();
        }
    }

    [HarmonyPatch(typeof(CameraRig), nameof(CameraRig.ScrollTo), new[] { typeof(Vector3) })]
    internal static class CameraRig_ScrollTo_WaveSuppress_Patch
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            if (WaveOrchestrator.IsWaveActive && Main.Settings?.SuppressWaveCameraSnap == true)
            {
                return false;
            }
            return true;
        }
    }
}
