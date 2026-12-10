using System;
using Kingmaker.PubSubSystem;
using Kingmaker.PubSubSystem.Core;
using UnityEngine;

namespace SofiasAISuite.Core
{
    public static class Hotkeys
    {
        public static void Update()
        {
            if (!Main.IsEnabled || Main.Settings == null)
            {
                return;
            }

            try
            {
                if (Input.GetKeyDown(KeyCode.F8))
                {
                    TogglePause();
                }

                if (Input.GetKeyDown(KeyCode.F9))
                {
                    CycleControlMode();
                }

                if (Input.GetKeyDown(KeyCode.F10))
                {
                    Main.Settings.ShowCombatOverlayHUD = !Main.Settings.ShowCombatOverlayHUD;
                    Notify($"Sofia's AI Suite Tactical HUD: {(Main.Settings.ShowCombatOverlayHUD ? "SHOWN" : "HIDDEN")}");
                }

                if (Input.GetKeyDown(KeyCode.F7))
                {
                    SofiasAISuite.Exploration.OutOfCombatTriage.TriggerManualTriage();
                }

                if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.End))
                {
                    var tc = Kingmaker.Game.Instance?.TurnController;
                    if (tc != null && tc.TurnBasedModeActive && tc.IsPlayerTurn)
                    {
                        TurnOrchestrator.Reset("Emergency Force End Turn (Ctrl+End)");
                        SofiasAISuite.Concurrency.WaveOrchestrator.Reset("Emergency Force End Turn (Ctrl+End)");
                        SofiasAISuite.SpaceCombat.SpaceCombatOrchestrator.Reset("Emergency Force End Turn (Ctrl+End)");
                        tc.RequestEndTurn();
                        Notify("Sofia's AI Suite: Force-ended current AI turn (Ctrl+End)");
                    }
                }
            }
            catch (Exception ex)
            {
                Main.Error("Hotkeys.Update()", ex);
            }
        }

        public static void TogglePause()
        {
            ControlModeState.IsPaused = !ControlModeState.IsPaused;

            if (ControlModeState.IsPaused)
            {
                TurnOrchestrator.Reset("Paused by player (F8)");
                SofiasAISuite.Concurrency.WaveOrchestrator.Reset("Paused by player (F8)");
                SofiasAISuite.Concurrency.EnemySwarmRunner.Reset("Paused by player (F8)");
                SofiasAISuite.SpaceCombat.SpaceCombatOrchestrator.Reset("Paused by player (F8)");
                Notify("Follower AI: PAUSED (Manual Control)");
            }
            else
            {
                Notify($"Follower AI: RESUMED ({Main.Settings.ActiveControlMode})");
            }
        }

        public static void CycleControlMode()
        {
            if (Main.Settings.ActiveControlMode == ControlMode.FullAutoBattler)
            {
                Main.Settings.ActiveControlMode = ControlMode.SoloProtagonist;
            }
            else
            {
                Main.Settings.ActiveControlMode = ControlMode.FullAutoBattler;
            }

            TurnOrchestrator.Reset($"Control mode switched to {Main.Settings.ActiveControlMode} (F9)");
            Notify($"Follower AI Mode: {Main.Settings.ActiveControlMode}");
        }

        public static void Notify(string message)
        {
            Main.Log(message);

            try
            {
                EventBus.RaiseEvent((IWarningNotificationUIHandler h) =>
                {
                    h.HandleWarning(message, addToLog: false);
                });
            }
            catch
            {
                // UI may not be initialized yet (e.g., main menu); log message is sufficient.
            }
        }
    }
}
