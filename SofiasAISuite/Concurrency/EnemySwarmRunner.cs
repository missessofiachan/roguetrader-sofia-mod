using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core;
using Kingmaker.Blueprints.Classes.Experience;
using Kingmaker.Controllers.TurnBased;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;

namespace SofiasAISuite.Concurrency
{
    /// <summary>
    /// Optional Enemy Swarm Concurrency: groups 2+ consecutive non-boss enemy units into a staggered
    /// concurrent wave using Owlcat's native PartUnitBrain.Tick() inside CurrentUnitScope.
    /// Automatically excludes Bosses, Mini-Bosses, and Scripted Named Units.
    /// </summary>
    public static class EnemySwarmRunner
    {
        public static bool IsSwarmActive { get; private set; }

        private static readonly List<BaseUnitEntity> ActiveSwarm = new List<BaseUnitEntity>();
        private static readonly HashSet<string> DoneUnitIds = new HashSet<string>();
        private static BaseUnitEntity? _leadEnemy;
        private static int _swarmRound = -1;
        private static float _swarmStartRealtime;
        private static bool _swarmEndDispatched;

        public static void Reset(string? reason = null)
        {
            if (IsSwarmActive && !string.IsNullOrEmpty(reason))
            {
                Main.LogVerbose($"[EnemySwarm] Reset: {reason}");
            }

            IsSwarmActive = false;
            ActiveSwarm.Clear();
            DoneUnitIds.Clear();
            _leadEnemy = null;
            _swarmRound = -1;
            _swarmStartRealtime = 0f;
            _swarmEndDispatched = false;
        }

        public static bool TryTickSwarm(TurnController turnController)
        {
            try
            {
                if (!Main.IsEnabled || Main.Settings == null || !Main.Settings.EnableEnemySwarmConcurrency || ControlModeState.IsPaused)
                {
                    if (IsSwarmActive) Reset("Enemy swarm disabled or paused");
                    return false;
                }

                if (WaveInterruptListener.IsGlobalInterruptActive())
                {
                    return IsSwarmActive;
                }

                if (turnController == null
                    || !turnController.TurnBasedModeActive
                    || turnController.IsSpaceCombat
                    || turnController.IsRoamingTurn
                    || turnController.IsPreparationTurn
                    || !turnController.IsAiTurn)
                {
                    if (IsSwarmActive) Reset("Not an active ground AI turn");
                    return false;
                }

                if (!(turnController.CurrentUnit is BaseUnitEntity leadEnemy) || leadEnemy is StarshipEntity)
                {
                    return false;
                }

                if (!IsSwarmEligibleEnemy(leadEnemy))
                {
                    return false;
                }

                if (!IsSwarmActive || _leadEnemy != leadEnemy || _swarmRound != turnController.CombatRound)
                {
                    List<BaseUnitEntity> swarm = GatherConsecutiveEnemies(turnController, leadEnemy);
                    if (swarm.Count < 2)
                    {
                        return false;
                    }

                    BeginSwarm(turnController, leadEnemy, swarm);
                }

                // Hard Swarm Watchdog
                if (Time.realtimeSinceStartup - _swarmStartRealtime >= Main.Settings.WaveWatchdogSeconds)
                {
                    Main.Log($"[EnemySwarm Watchdog] Swarm exceeded {Main.Settings.WaveWatchdogSeconds:F1}s. Completing swarm.");
                    CompleteSwarm(turnController);
                    return true;
                }

                for (int i = 0; i < ActiveSwarm.Count; i++)
                {
                    BaseUnitEntity enemy = ActiveSwarm[i];
                    if (enemy == null || DoneUnitIds.Contains(enemy.UniqueId))
                    {
                        continue;
                    }

                    if (WaveInterruptListener.IsUnitIncapacitated(enemy) || enemy.Brain == null)
                    {
                        DoneUnitIds.Add(enemy.UniqueId);
                        continue;
                    }

                    if (enemy.Brain.IsFinishedTurn)
                    {
                        DoneUnitIds.Add(enemy.UniqueId);
                        continue;
                    }

                    // Tick each non-lead enemy's native brain inside CurrentUnitScope (lead enemy is ticked natively by AiBrainController)
                    if (i > 0)
                    {
                        using (CurrentUnitScope.Focus(turnController, enemy))
                        {
                            enemy.Brain.Tick();
                        }
                    }
                }

                if (ActiveSwarm.All(u => u == null || DoneUnitIds.Contains(u.UniqueId)))
                {
                    CompleteSwarm(turnController);
                }

                return true;
            }
            catch (Exception ex)
            {
                Main.Error("EnemySwarmRunner.TryTickSwarm()", ex);
                Reset("Exception recovery");
                return false;
            }
        }

        private static bool IsSwarmEligibleEnemy(BaseUnitEntity unit)
        {
            if (unit == null || !unit.IsInGame || unit.IsInPlayerParty || WaveInterruptListener.IsUnitIncapacitated(unit))
            {
                return false;
            }

            // Strictly exclude Bosses, Mini-Bosses, and Scripted Named Units
            if (unit.Blueprint != null && unit.Blueprint.DifficultyType >= UnitDifficultyType.MiniBoss)
            {
                return false;
            }

            return true;
        }

        private static List<BaseUnitEntity> GatherConsecutiveEnemies(TurnController turnController, BaseUnitEntity leadEnemy)
        {
            var list = new List<BaseUnitEntity> { leadEnemy };
            int maxSwarm = Math.Max(2, Main.Settings.MaxEnemySwarmSize);
            bool foundLead = false;

            foreach (MechanicEntity entity in turnController.TurnOrder.CurrentRoundUnitsOrder)
            {
                if (entity == leadEnemy)
                {
                    foundLead = true;
                    continue;
                }

                if (!foundLead)
                {
                    continue;
                }

                if (list.Count >= maxSwarm)
                {
                    break;
                }

                if (!(entity is BaseUnitEntity next) || !IsSwarmEligibleEnemy(next))
                {
                    break;
                }

                list.Add(next);
            }

            return list;
        }

        private static void BeginSwarm(TurnController turnController, BaseUnitEntity leadEnemy, List<BaseUnitEntity> swarm)
        {
            Reset();
            IsSwarmActive = true;
            _leadEnemy = leadEnemy;
            _swarmRound = turnController.CombatRound;
            _swarmStartRealtime = Time.realtimeSinceStartup;
            _swarmEndDispatched = false;

            for (int i = 0; i < swarm.Count; i++)
            {
                ActiveSwarm.Add(swarm[i]);
                if (i > 0 && swarm[i].Brain != null)
                {
                    using (CurrentUnitScope.Focus(turnController, swarm[i]))
                    {
                        swarm[i].Brain.Init();
                    }
                }
            }

            Main.Log($"[EnemySwarm] Started concurrent enemy wave ({swarm.Count} fodder units, Round {_swarmRound}).");
        }

        private static void CompleteSwarm(TurnController turnController)
        {
            if (_swarmEndDispatched)
            {
                return;
            }

            _swarmEndDispatched = true;

            for (int i = 1; i < ActiveSwarm.Count; i++)
            {
                BaseUnitEntity u = ActiveSwarm[i];
                if (u?.Initiative != null)
                {
                    u.Initiative.LastTurn = turnController.GameRound;
                }
            }

            Reset("Swarm complete");
        }
    }
}
