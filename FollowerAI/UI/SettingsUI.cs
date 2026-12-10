using System;
using System.Collections.Generic;
using System.Text;
using FollowerAI.Brain;
using FollowerAI.Concurrency;
using FollowerAI.Core;
using FollowerAI.Diagnostics;
using FollowerAI.Items;
using FollowerAI.SpaceCombat;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;
using UnityModManagerNet;

namespace FollowerAI.UI
{
    public static class SettingsUI
    {
        private static int _selectedTab;

        private static readonly string[] TabNames =
        {
            "General & Hotkeys",
            "Combat & Auto-Battler",
            "Exploration & Belt Items",
            "DLC & Safety Limits",
            "Space Combat",
            "Diagnostics"
        };

        private static readonly string[] ControlModeLabels =
        {
            "Solo Protagonist (Companions AI, Lord Captain Manual)",
            "Full Auto-Battler (All Units Including Lord Captain)",
            "Custom Per-Unit (Checkboxes Below)"
        };

        public static void Draw(UnityModManager.ModEntry modEntry)
        {
            try
            {
                GUILayout.BeginVertical();

                _selectedTab = GUILayout.Toolbar(_selectedTab, TabNames);
                GUILayout.Space(8f);

                switch (_selectedTab)
                {
                    case 0:
                        DrawGeneralTab();
                        break;
                    case 1:
                        DrawCombatTab();
                        break;
                    case 2:
                        DrawExplorationAndBeltTab();
                        break;
                    case 3:
                        DrawDlcAndSafetyTab();
                        break;
                    case 4:
                        DrawSpaceCombatTab();
                        break;
                    case 5:
                        DrawDiagnosticsTab(modEntry);
                        break;
                }

                GUILayout.EndVertical();
            }
            catch (Exception ex)
            {
                Main.Error("SettingsUI.Draw()", ex);
            }
        }

        private static void DrawGeneralTab()
        {
            Main.Settings.GlobalAiEnabled = GUILayout.Toggle(
                Main.Settings.GlobalAiEnabled,
                " Enable Follower Combat AI");

            Main.Settings.ShowCombatOverlayHUD = GUILayout.Toggle(
                Main.Settings.ShowCombatOverlayHUD,
                " Show Floating In-Combat Tactical HUD (Toggle live with F10)");

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            string pauseLabel = ControlModeState.IsPaused
                ? "<b><color=yellow>STATUS: PAUSED (Press F8 to Resume)</color></b>"
                : "<b><color=lime>STATUS: ACTIVE (Press F8 to Pause mid-turn)</color></b>";
            GUILayout.Label(pauseLabel, GUILayout.Width(360f));
            if (GUILayout.Button(ControlModeState.IsPaused ? "Resume AI (F8)" : "Pause AI (F8)", GUILayout.Width(130f)))
            {
                Hotkeys.TogglePause();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("<b>Hotkeys Reference</b>");
            GUILayout.Label("  • <b>F8</b>: Instant Pause / Resume AI mid-turn (immediate manual takeover)");
            GUILayout.Label("  • <b>F9</b>: Cycle Solo Protagonist / Full Auto-Battler live during combat");
            GUILayout.Label("  • <b>F10</b>: Show / Hide Floating In-Combat Tactical HUD");
        }

        private static void DrawCombatTab()
        {
            GUILayout.Label("<b>Control Mode</b>");
            int selectedMode = (int)Main.Settings.ActiveControlMode;
            int newMode = GUILayout.SelectionGrid(selectedMode, ControlModeLabels, 1);
            if (newMode != selectedMode)
            {
                Main.Settings.ActiveControlMode = (ControlMode)newMode;
                TurnOrchestrator.Reset($"Mode changed to {Main.Settings.ActiveControlMode} via UMM");
            }

            if (Main.Settings.ActiveControlMode == ControlMode.CustomPerUnit)
            {
                DrawPerUnitOverrides();
            }

            GUILayout.Space(8f);
            Main.Settings.AllowFriendlyFire = GUILayout.Toggle(
                Main.Settings.AllowFriendlyFire,
                " Allow AoE / Burst friendly fire");

            Main.Settings.AllowGrazingShots = GUILayout.Toggle(
                Main.Settings.AllowGrazingShots,
                " Allow Grazing Shots (negligible <10% HP friendly splash)");

            GUILayout.Space(6f);
            GUILayout.Label($"In-Combat Heal Trigger HP Threshold: {Main.Settings.HealThresholdPercent}%");
            Main.Settings.HealThresholdPercent = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.HealThresholdPercent, 15f, 95f, GUILayout.Width(280f)));

            GUILayout.Label($"Heroic Act Minimum Enemies (or Boss): {Main.Settings.HeroicActMinEnemies}");
            Main.Settings.HeroicActMinEnemies = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.HeroicActMinEnemies, 1f, 8f, GUILayout.Width(280f)));

            GUILayout.Space(8f);
            GUILayout.Label("<b>Simultaneous Waves (Concurrent Execution)</b>");
            string[] waveLabels =
            {
                "Sequential (Vanilla)",
                "Mode A: Opportunistic Clusters",
                "Mode B: Full Squad Wave",
                "Mode B: Lord Captain -> Squad Wave"
            };
            int curWave = (int)Main.Settings.ActiveWaveMode;
            int newWave = GUILayout.SelectionGrid(curWave, waveLabels, 1);
            if (newWave != curWave)
            {
                Main.Settings.ActiveWaveMode = (WaveMode)newWave;
                WaveOrchestrator.Reset($"WaveMode changed to {Main.Settings.ActiveWaveMode}");
            }

            Main.Settings.EnableEnemySwarmConcurrency = GUILayout.Toggle(
                Main.Settings.EnableEnemySwarmConcurrency,
                " Enable Enemy Swarm Concurrency (Non-Boss Fodder Only)");

            if (Main.Settings.EnableEnemySwarmConcurrency)
            {
                GUILayout.Label($"Max Concurrent Enemies: {Main.Settings.MaxEnemySwarmSize}");
                Main.Settings.MaxEnemySwarmSize = Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(Main.Settings.MaxEnemySwarmSize, 2f, 10f, GUILayout.Width(280f)));
            }

            Main.Settings.SuppressWaveCameraSnap = GUILayout.Toggle(
                Main.Settings.SuppressWaveCameraSnap,
                " Suppress Mid-Wave Camera Auto-Snap");

            GUILayout.Label($"Action Stagger Min/Max: {Main.Settings.WaveStaggerMinMs}ms - {Main.Settings.WaveStaggerMaxMs}ms");
            Main.Settings.WaveStaggerMinMs = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.WaveStaggerMinMs, 50f, 300f, GUILayout.Width(280f)));
            Main.Settings.WaveStaggerMaxMs = Mathf.Max(
                Main.Settings.WaveStaggerMinMs + 50,
                Mathf.RoundToInt(GUILayout.HorizontalSlider(Main.Settings.WaveStaggerMaxMs, 150f, 600f, GUILayout.Width(280f))));

            GUILayout.Label($"Wave Watchdog Timeout: {Main.Settings.WaveWatchdogSeconds:F1}s");
            Main.Settings.WaveWatchdogSeconds = Mathf.Round(
                GUILayout.HorizontalSlider(Main.Settings.WaveWatchdogSeconds, 8f, 30f, GUILayout.Width(280f)) * 2f) / 2f;
        }

        private static void DrawExplorationAndBeltTab()
        {
            Main.Settings.SkyrimSoloExploration = GUILayout.Toggle(
                Main.Settings.SkyrimSoloExploration,
                " Skyrim-Style Solo Exploration (Auto-select Lord Captain & out-of-combat triage)");

            GUILayout.Label($"Out-of-Combat Triage HP Threshold: {Main.Settings.OutOfCombatHealThresholdPercent}%");
            Main.Settings.OutOfCombatHealThresholdPercent = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.OutOfCombatHealThresholdPercent, 25f, 95f, GUILayout.Width(280f)));

            GUILayout.Space(8f);
            GUILayout.Label("<b>Equipped Belt Consumable Economy</b>");

            Main.Settings.AllowBeltMedkits = GUILayout.Toggle(
                Main.Settings.AllowBeltMedkits,
                " Allow companions to use equipped Medkits");

            Main.Settings.AllowBeltStimms = GUILayout.Toggle(
                Main.Settings.AllowBeltStimms,
                " Allow companions to use equipped Combat Stimms");

            Main.Settings.AllowBeltGrenades = GUILayout.Toggle(
                Main.Settings.AllowBeltGrenades,
                " Allow companions to use equipped Grenades & Deployables");

            Main.Settings.AllowLordCaptainBeltConsumables = GUILayout.Toggle(
                Main.Settings.AllowLordCaptainBeltConsumables,
                " Allow Lord Captain to use belt consumables (in Full Auto-Battler)");

            GUILayout.Label($"Keep Reserve Medkits (Out-of-Combat Triage): {Main.Settings.KeepReserveMedkits}");
            Main.Settings.KeepReserveMedkits = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.KeepReserveMedkits, 0f, 5f, GUILayout.Width(280f)));
        }

        private static void DrawDlcAndSafetyTab()
        {
            GUILayout.Label("<b>DLC Specialist Limits</b>");

            GUILayout.Label($"Bladedancer Self-Damage HP Floor (Void Shadows / Kibellah): {Main.Settings.BladedancerMinHpPercent}%");
            Main.Settings.BladedancerMinHpPercent = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.BladedancerMinHpPercent, 10f, 80f, GUILayout.Width(280f)));

            GUILayout.Label($"Max Veil Degradation Threshold (Psyker / Miraculist): {Main.Settings.MaxVeilDegradation}");
            Main.Settings.MaxVeilDegradation = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.MaxVeilDegradation, 5f, 20f, GUILayout.Width(280f)));

            Main.Settings.AllowUnsanctionedRisk = GUILayout.Toggle(
                Main.Settings.AllowUnsanctionedRisk,
                " Allow Unsanctioned Psyker Perils Risk above Veil threshold");

            GUILayout.Space(8f);
            GUILayout.Label("<b>Anti-Softlock Watchdog & Action Caps</b>");

            GUILayout.Label($"Turn Watchdog Timeout: {Main.Settings.TurnWatchdogSeconds:F1}s");
            Main.Settings.TurnWatchdogSeconds = Mathf.Round(
                GUILayout.HorizontalSlider(Main.Settings.TurnWatchdogSeconds, 3f, 20f, GUILayout.Width(280f)) * 2f) / 2f;

            GUILayout.Label($"Max Actions Per Turn Cap: {Main.Settings.MaxActionsPerTurn}");
            Main.Settings.MaxActionsPerTurn = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.MaxActionsPerTurn, 5f, 30f, GUILayout.Width(280f)));
        }

        private static void DrawSpaceCombatTab()
        {
            Main.Settings.EnableSpaceCombatAI = GUILayout.Toggle(
                Main.Settings.EnableSpaceCombatAI,
                " Enable Voidship Space Combat AI (Auto-Captain)");

            GUILayout.Space(6f);
            GUILayout.Label("<b>Space Tactical Stance</b>");
            string[] stanceNames = { "Balanced", "Broadside Brawler", "Long-Range Sniper", "Carrier / Kiter" };
            int curStance = (int)Main.Settings.SpaceStance;
            int newStance = GUILayout.SelectionGrid(curStance, stanceNames, 2);
            if (newStance != curStance)
            {
                Main.Settings.SpaceStance = (SpaceTacticalStance)newStance;
            }

            GUILayout.Space(6f);
            Main.Settings.AutoUseSpaceUltimates = GUILayout.Toggle(
                Main.Settings.AutoUseSpaceUltimates,
                " Auto-Use Voidship Ultimates (Momentum abilities)");

            Main.Settings.AllowAggressiveRamming = GUILayout.Toggle(
                Main.Settings.AllowAggressiveRamming,
                " Allow Aggressive Prow Ramming (when Fore Shield & Hull >= 60%)");

            GUILayout.Space(6f);
            GUILayout.Label($"Hull Repair Trigger Threshold: {Main.Settings.SpaceRepairThresholdPercent}%");
            Main.Settings.SpaceRepairThresholdPercent = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Main.Settings.SpaceRepairThresholdPercent, 20f, 90f, GUILayout.Width(280f)));

            GUILayout.Label($"Space Turn Watchdog Timeout: {Main.Settings.SpaceTurnWatchdogSeconds:F1}s");
            Main.Settings.SpaceTurnWatchdogSeconds = Mathf.Round(
                GUILayout.HorizontalSlider(Main.Settings.SpaceTurnWatchdogSeconds, 5f, 25f, GUILayout.Width(280f)) * 2f) / 2f;
        }

        private static void DrawDiagnosticsTab(UnityModManager.ModEntry modEntry)
        {
            Main.Settings.VerboseLogging = GUILayout.Toggle(
                Main.Settings.VerboseLogging,
                " Verbose AI Decision & Spatial Logging (writes to GameLogFull.txt)");

            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();

            if (GUILayout.Button("Run Live Smoke Tests", GUILayout.Width(180f), GUILayout.Height(26f)))
            {
                LiveSmokeTestRunner.RunAll();
            }

            if (GUILayout.Button("Dump Current Party Diagnostics to Log", GUILayout.Width(260f), GUILayout.Height(26f)))
            {
                DumpPartyDiagnostics();
            }

            if (GUILayout.Button("Reset Defaults", GUILayout.Width(140f), GUILayout.Height(26f)))
            {
                Main.Settings.ResetToDefaults();
                Main.Settings.Save(modEntry);
                Main.Log("Settings reset to defaults.");
            }

            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.BeginVertical("box");
            GUILayout.Label(LiveSmokeTestRunner.LastReport);
            GUILayout.EndVertical();
        }

        private static void DrawPerUnitOverrides()
        {
            GUILayout.Space(4f);
            GUILayout.BeginVertical("box");
            GUILayout.Label("<b>Per-Unit AI & Role Overrides</b>");

            bool mcEnabled = Main.Settings.GetUnitOverride(ControlModeState.MainCharacterKey, false);
            bool newMcEnabled = GUILayout.Toggle(mcEnabled, " Lord Captain (Main Character)");
            if (newMcEnabled != mcEnabled)
            {
                Main.Settings.SetUnitOverride(ControlModeState.MainCharacterKey, "Lord Captain", newMcEnabled);
            }

            List<BaseUnitEntity>? party = Game.Instance?.Player?.PartyAndPets;
            if (party != null && party.Count > 0)
            {
                foreach (BaseUnitEntity unit in party)
                {
                    if (unit == null || unit.IsMainCharacter || unit is StarshipEntity)
                    {
                        continue;
                    }

                    string key = ControlModeState.GetUnitKey(unit);
                    string label = unit.IsPet && unit.Master != null
                        ? $" {unit.CharacterName} (Pet of {unit.Master.CharacterName})"
                        : $" {unit.CharacterName}";

                    GUILayout.BeginHorizontal();
                    bool enabled = Main.Settings.GetUnitOverride(key, true);
                    bool newEnabled = GUILayout.Toggle(enabled, label, GUILayout.Width(220f));
                    if (newEnabled != enabled)
                    {
                        Main.Settings.SetUnitOverride(key, unit.CharacterName, newEnabled);
                    }

                    CombatRole role = Main.Settings.GetUnitRoleOverride(key);
                    if (GUILayout.Button($"Role: {role}", GUILayout.Width(150f)))
                    {
                        int next = ((int)role + 1) % Enum.GetValues(typeof(CombatRole)).Length;
                        Main.Settings.SetUnitRoleOverride(key, unit.CharacterName, (CombatRole)next);
                    }
                    GUILayout.EndHorizontal();
                }
            }
            else
            {
                GUILayout.Label("  <i>Load a save to configure individual companions, mercenaries, and familiars.</i>");
            }

            GUILayout.EndVertical();
        }

        private static void DumpPartyDiagnostics()
        {
            List<BaseUnitEntity>? party = Game.Instance?.Player?.PartyAndPets;
            if (party == null || party.Count == 0)
            {
                Main.Log("[Diagnostics] No active party loaded.");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== Follower AI Party Diagnostics Dump ===");
            sb.AppendLine($"Mode: {Main.Settings.ActiveControlMode} | Paused: {ControlModeState.IsPaused}");

            foreach (BaseUnitEntity unit in party)
            {
                if (unit == null || unit is StarshipEntity)
                {
                    continue;
                }

                CombatRole role = RoleDetector.DetectRole(unit);
                int beltCount = BeltConsumableScanner.ScanEquippedBelt(unit, respectPermissions: false).Count;
                sb.AppendLine($"  • {unit.CharacterName} | MC={unit.IsMainCharacter} | Pet={unit.IsPet} | Role={role} | " +
                              $"HP={unit.Health?.HitPointsLeft ?? 0}/{unit.Health?.MaxHitPoints ?? 0} | BeltItems={beltCount} | " +
                              $"AIEnabled={ControlModeState.ShouldAiControlUnit(unit)}");
            }

            Main.Log(sb.ToString());
        }
    }
}
