using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using SofiasAISuite.Brain;
using SofiasAISuite.Concurrency;
using SofiasAISuite.Core;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Diagnostics;
using SofiasAISuite.Items;
using UnityEngine;
using UnityModManagerNet;

namespace SofiasAISuite.UI
{
    public static class SettingsUI
    {
        private static int _selectedTab;
        private static string _newProfileName = "My Custom Profile";
        private static bool _showAdvancedWeights;

        private static readonly string[] TabNames =
        {
            "1. General",
            "2. Exploration",
            "3. Tactics",
            "4. DLC Rules",
            "5. HUD & Pacing",
            "6. Space",
            "7. Waves",
            "8. Profiles & Diag"
        };

        public static void Draw(UnityModManager.ModEntry modEntry)
        {
            try
            {
                SuiteSettings s = Main.SuiteSettings;
                GUILayout.BeginVertical();

                _selectedTab = GUILayout.Toolbar(_selectedTab, TabNames);
                GUILayout.Space(8f);

                switch (_selectedTab)
                {
                    case 0: DrawGeneralTab(s); break;
                    case 1: DrawExplorationTab(s); break;
                    case 2: DrawTacticsTab(s); break;
                    case 3: DrawDlcTab(s); break;
                    case 4: DrawHudAndPacingTab(s); break;
                    case 5: DrawSpaceTab(s); break;
                    case 6: DrawWavesTab(s); break;
                    case 7: DrawProfilesAndDiagTab(modEntry, s); break;
                }

                GUILayout.Space(8f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Reset Current Tab to Defaults", GUILayout.Width(210f)))
                {
                    ResetTabToDefaults(_selectedTab, s);
                    Main.SyncSuiteToRuntimeSettings();
                    SettingsStore.Save(modEntry, s);
                }
                if (GUILayout.Button("Reset All Settings to Defaults", GUILayout.Width(220f)))
                {
                    Main.SuiteSettings = SuiteSettings.CreateDefault();
                    Main.SyncSuiteToRuntimeSettings();
                    SettingsStore.Save(modEntry, Main.SuiteSettings);
                    Main.Log("All settings reset to Default QoL.");
                }
                GUILayout.EndHorizontal();

                Main.SyncSuiteToRuntimeSettings();
                GUILayout.EndVertical();
            }
            catch (Exception ex)
            {
                Main.Error("SettingsUI.Draw()", ex);
            }
        }

        private static void DrawGeneralTab(SuiteSettings s)
        {
            s.General.GlobalAiEnabled = GUILayout.Toggle(s.General.GlobalAiEnabled, " Master Kill Switch: Enable Sofia's AI Suite");
            s.General.StartCombatPaused = GUILayout.Toggle(s.General.StartCombatPaused, " Start Combat Paused (inspect battlefield before AI acts)");

            GUILayout.Space(6f);
            string[] modes = { "Solo Protagonist", "Full Auto-Battler", "Custom Per-Unit" };
            s.General.ControlMode = (Core.Snapshots.ControlMode)GUILayout.SelectionGrid((int)s.General.ControlMode, modes, 3);

            GUILayout.Space(6f);
            GUILayout.Label($"Max Actions Per Turn: {s.General.MaxActionsPerTurn}");
            s.General.MaxActionsPerTurn = Mathf.RoundToInt(GUILayout.HorizontalSlider(s.General.MaxActionsPerTurn, 5f, 30f, GUILayout.Width(280f)));

            GUILayout.Label($"Turn Watchdog Timeout: {s.General.TurnWatchdogSeconds:F1}s");
            s.General.TurnWatchdogSeconds = Mathf.Round(GUILayout.HorizontalSlider(s.General.TurnWatchdogSeconds, 3f, 20f, GUILayout.Width(280f)) * 2f) / 2f;

            GUILayout.Space(6f);
            GUILayout.Label("<b>Hotkeys</b>");
            GUILayout.Label($"  • Pause/Resume: <b>{s.General.TogglePauseHotkey}</b> | Cycle Mode: <b>{s.General.CycleControlModeHotkey}</b> | HUD: <b>{s.General.ToggleCombatHudHotkey}</b>");
            GUILayout.Label($"  • Force End AI Turn: <b>{s.General.ForceEndCurrentAiTurnHotkey}</b> | Manual Triage: <b>{s.General.TriggerOutOfCombatTriageHotkey}</b>");
        }

        private static void DrawExplorationTab(SuiteSettings s)
        {
            s.Exploration.SkyrimSoloExploration = GUILayout.Toggle(s.Exploration.SkyrimSoloExploration, " Skyrim-Style Solo Exploration (Auto-focus Lord Captain)");
            s.Exploration.RespectManualPortraitClick = GUILayout.Toggle(s.Exploration.RespectManualPortraitClick, " Respect Manual Companion Portrait Click");
            s.Exploration.AutoReselectLordCaptainAfterCombat = GUILayout.Toggle(s.Exploration.AutoReselectLordCaptainAfterCombat, " Auto-Reselect Lord Captain After Combat");
            s.Exploration.EnableOutOfCombatTriage = GUILayout.Toggle(s.Exploration.EnableOutOfCombatTriage, " Enable Out-of-Combat Triage");
            s.Exploration.OutOfCombatAutoRemoveInjuries = GUILayout.Toggle(s.Exploration.OutOfCombatAutoRemoveInjuries, " Auto-Remove Fresh Injuries Out of Combat");
            s.Exploration.PreferFreeHealingBeforeMedkits = GUILayout.Toggle(s.Exploration.PreferFreeHealingBeforeMedkits, " Prefer Free/Renewable Healing Before Belt Medkits");

            GUILayout.Label($"Out-of-Combat Heal Threshold: {s.Exploration.OutOfCombatHealThresholdPercent}%");
            s.Exploration.OutOfCombatHealThresholdPercent = Mathf.RoundToInt(GUILayout.HorizontalSlider(s.Exploration.OutOfCombatHealThresholdPercent, 30f, 95f, GUILayout.Width(280f)));

            GUILayout.Label($"Reserve Medkits Per Unit: {s.Exploration.ReserveMedkitsPerUnit} (Bypass below {s.Exploration.EmergencyMedkitBypassPercent}% HP)");
            s.Exploration.ReserveMedkitsPerUnit = Mathf.RoundToInt(GUILayout.HorizontalSlider(s.Exploration.ReserveMedkitsPerUnit, 0f, 5f, GUILayout.Width(280f)));

            GUILayout.Space(6f);
            GUILayout.Label("<b>Equipped Belt Permissions (Strictly Belt Only — Never Cargo)</b>");
            s.Exploration.AllowBeltMedkits = GUILayout.Toggle(s.Exploration.AllowBeltMedkits, " Allow Equipped Belt Medkits");
            s.Exploration.AllowBeltStimms = GUILayout.Toggle(s.Exploration.AllowBeltStimms, " Allow Equipped Belt Stimms");
            s.Exploration.AllowBeltGrenades = GUILayout.Toggle(s.Exploration.AllowBeltGrenades, " Allow Equipped Belt Grenades");
            s.Exploration.AllowBeltDeployables = GUILayout.Toggle(s.Exploration.AllowBeltDeployables, " Allow Equipped Belt Deployables");
            s.Exploration.AllowLordCaptainAutoConsumables = GUILayout.Toggle(s.Exploration.AllowLordCaptainAutoConsumables, " Allow Lord Captain Auto-Consumables (Full Auto-Battler)");
        }

        private static void DrawTacticsTab(SuiteSettings s)
        {
            GUILayout.Label("<b>Global Combat & Momentum Policy</b>");
            s.CombatGlobal.AllowHeroicActs = GUILayout.Toggle(s.CombatGlobal.AllowHeroicActs, " Allow Momentum Heroic Acts");
            s.CombatGlobal.HeroicActAlwaysOnBoss = GUILayout.Toggle(s.CombatGlobal.HeroicActAlwaysOnBoss, " Always Allow Heroic Acts vs. Bosses");
            GUILayout.Label($"Heroic Act Min Enemies Alive: {s.CombatGlobal.HeroicActMinEnemiesAlive}");
            s.CombatGlobal.HeroicActMinEnemiesAlive = Mathf.RoundToInt(GUILayout.HorizontalSlider(s.CombatGlobal.HeroicActMinEnemiesAlive, 1f, 8f, GUILayout.Width(280f)));
            s.CombatGlobal.AllowDesperateMeasures = GUILayout.Toggle(s.CombatGlobal.AllowDesperateMeasures, " Allow Desperate Measures");
            GUILayout.Label($"Party Synergy Strength (focus fire): {s.CombatGlobal.PartySynergyStrength:F2}x");
            s.CombatGlobal.PartySynergyStrength = Mathf.Round(GUILayout.HorizontalSlider(s.CombatGlobal.PartySynergyStrength, 0f, 2f, GUILayout.Width(280f)) * 20f) / 20f;
            s.CombatGlobal.SynergyMicroOrderingInWaves = GUILayout.Toggle(s.CombatGlobal.SynergyMicroOrderingInWaves, " Stagger initial wave setup before attacks");
            GUILayout.Label($"Solo Lord Captain Spotlight Bonus: {s.CombatGlobal.LordCaptainSpotlightBonus:F0}");
            s.CombatGlobal.LordCaptainSpotlightBonus = Mathf.Round(GUILayout.HorizontalSlider(s.CombatGlobal.LordCaptainSpotlightBonus, 0f, 200f, GUILayout.Width(280f)));

            if (GUILayout.Button(_showAdvancedWeights ? "▼ Hide Advanced Utility Weights" : "▶ Show Advanced Utility Weights", GUILayout.Width(260f)))
            {
                _showAdvancedWeights = !_showAdvancedWeights;
            }
            if (_showAdvancedWeights)
            {
                GUILayout.Label($"Kill Bonus: {s.CombatGlobal.KillBonusWeight:F1}x | Cover: {s.CombatGlobal.CoverWeight:F1}x | Hazard: {s.CombatGlobal.HazardAvoidanceWeight:F1}x");
                s.CombatGlobal.KillBonusWeight = GUILayout.HorizontalSlider(s.CombatGlobal.KillBonusWeight, 0f, 3f, GUILayout.Width(240f));
                s.CombatGlobal.CoverWeight = GUILayout.HorizontalSlider(s.CombatGlobal.CoverWeight, 0f, 3f, GUILayout.Width(240f));
            }
        }

        private static void DrawDlcTab(SuiteSettings s)
        {
            GUILayout.Label("<b>Psykers, Veil & Processional of the Damned</b>");
            GUILayout.Label($"Max Veil Degradation Threshold: {s.Dlc.MaxVeilDegradationThreshold}");
            s.Dlc.MaxVeilDegradationThreshold = Mathf.RoundToInt(GUILayout.HorizontalSlider(s.Dlc.MaxVeilDegradationThreshold, 5f, 20f, GUILayout.Width(280f)));
            s.Dlc.AllowUnsanctionedPerilsRisk = GUILayout.Toggle(s.Dlc.AllowUnsanctionedPerilsRisk, " Allow Unsanctioned Perils Risk");
            s.Dlc.EnforcePsychicTrailBeforeFlare = GUILayout.Toggle(s.Dlc.EnforcePsychicTrailBeforeFlare, " Enforce Psychic Trail Before Psychic Flare");

            GUILayout.Space(6f);
            GUILayout.Label("<b>Bladedancer & Executioner (Void Shadows)</b>");
            GUILayout.Label($"Self-Damage Min HP Floor: {s.Dlc.SelfDamageMinHpFloorPercent}%");
            s.Dlc.SelfDamageMinHpFloorPercent = Mathf.RoundToInt(GUILayout.HorizontalSlider(s.Dlc.SelfDamageMinHpFloorPercent, 10f, 80f, GUILayout.Width(280f)));
            s.Dlc.AllowMultiHopKillChaining = GUILayout.Toggle(s.Dlc.AllowMultiHopKillChaining, " Allow Multi-Hop Kill Chaining");

            GUILayout.Space(6f);
            GUILayout.Label("<b>Overseer (Lex Imperialis) & Motive Force (Infinite Museion)</b>");
            s.Dlc.FamiliarsInheritOwnerAiToggle = GUILayout.Toggle(s.Dlc.FamiliarsInheritOwnerAiToggle, " Familiars Inherit Owner AI Toggle");
            s.Dlc.PrioritizeFamiliarProtocols = GUILayout.Toggle(s.Dlc.PrioritizeFamiliarProtocols, " Prioritize Familiar Protocols");
            s.Dlc.AutoUseCyberneticAugmentAbilities = GUILayout.Toggle(s.Dlc.AutoUseCyberneticAugmentAbilities, " Auto-Use Cybernetic Augmentation Abilities");
            s.Dlc.StrictLargeUnitFootprintSafety = GUILayout.Toggle(s.Dlc.StrictLargeUnitFootprintSafety, " Strict 2x2 Large Unit Footprint Safety (Ulfar)");
        }

        private static void DrawHudAndPacingTab(SuiteSettings s)
        {
            s.HudAndPacing.ShowCombatOverlayHud = GUILayout.Toggle(s.HudAndPacing.ShowCombatOverlayHud, " Show Floating Combat Overlay HUD (F10)");
            s.HudAndPacing.LockHudPosition = GUILayout.Toggle(s.HudAndPacing.LockHudPosition, " Lock HUD Position");
            s.HudAndPacing.ShowLiveThoughtTicker = GUILayout.Toggle(s.HudAndPacing.ShowLiveThoughtTicker, " Show Live Thought Ticker");
            s.HudAndPacing.EnableAiTurnSpeedup = GUILayout.Toggle(s.HudAndPacing.EnableAiTurnSpeedup, " Enable AI Turn Animation Speedup");
            GUILayout.Label($"AI Animation Speed Multiplier: {s.HudAndPacing.AiTurnAnimationSpeedMultiplier:F1}x");
            s.HudAndPacing.AiTurnAnimationSpeedMultiplier = Mathf.Round(GUILayout.HorizontalSlider(s.HudAndPacing.AiTurnAnimationSpeedMultiplier, 1f, 5f, GUILayout.Width(280f)) * 2f) / 2f;
            s.HudAndPacing.SuppressCameraSnapDuringAiTurns = GUILayout.Toggle(s.HudAndPacing.SuppressCameraSnapDuringAiTurns, " Suppress Camera Auto-Snap During AI Turns");
        }

        private static void DrawSpaceTab(SuiteSettings s)
        {
            s.SpaceCombat.EnableSpaceCombatAI = GUILayout.Toggle(s.SpaceCombat.EnableSpaceCombatAI, " Enable Voidship Space Combat AI (Auto-Captain)");
            string[] stances = { "Balanced", "Broadside Brawler", "Long-Range Sniper", "Carrier / Kiter" };
            s.SpaceCombat.SpaceTacticalStance = (Core.Snapshots.SpaceStance)GUILayout.SelectionGrid((int)s.SpaceCombat.SpaceTacticalStance, stances, 2);
            s.SpaceCombat.AutoUseBridgePostAbilities = GUILayout.Toggle(s.SpaceCombat.AutoUseBridgePostAbilities, " Auto-Use Bridge Post Abilities");
            s.SpaceCombat.AutoUseVoidshipUltimates = GUILayout.Toggle(s.SpaceCombat.AutoUseVoidshipUltimates, " Auto-Use Voidship Ultimates");
            s.SpaceCombat.AllowAggressiveRamming = GUILayout.Toggle(s.SpaceCombat.AllowAggressiveRamming, " Allow Aggressive Prow Ramming");
            s.SpaceCombat.StrictTorpedoEscortSafety = GUILayout.Toggle(s.SpaceCombat.StrictTorpedoEscortSafety, " Strict Torpedo Escort Safety");
            GUILayout.Label($"Space Hull Repair Trigger: {s.SpaceCombat.SpaceHullRepairThresholdPercent}%");
            s.SpaceCombat.SpaceHullRepairThresholdPercent = Mathf.RoundToInt(GUILayout.HorizontalSlider(s.SpaceCombat.SpaceHullRepairThresholdPercent, 20f, 90f, GUILayout.Width(280f)));
            GUILayout.Label($"Space Turn Watchdog: {s.SpaceCombat.SpaceTurnWatchdogSeconds:F1}s");
            s.SpaceCombat.SpaceTurnWatchdogSeconds = Mathf.Round(GUILayout.HorizontalSlider(s.SpaceCombat.SpaceTurnWatchdogSeconds, 5f, 25f, GUILayout.Width(280f)) * 2f) / 2f;
        }

        private static void DrawWavesTab(SuiteSettings s)
        {
            string[] waves = { "Sequential (Vanilla)", "Mode A: Opportunistic", "Mode B: Full Squad Wave", "Mode B: LC -> Squad Wave" };
            s.WaveConcurrency.WaveMode = (Core.Snapshots.WaveMode)GUILayout.SelectionGrid((int)s.WaveConcurrency.WaveMode, waves, 2);
            s.WaveConcurrency.EnableEnemySwarmConcurrency = GUILayout.Toggle(s.WaveConcurrency.EnableEnemySwarmConcurrency, " Enable Enemy Swarm Concurrency (Non-Boss Fodder)");
            s.WaveConcurrency.ExcludeBossesFromEnemySwarms = GUILayout.Toggle(s.WaveConcurrency.ExcludeBossesFromEnemySwarms, " Strictly Exclude Bosses & Mini-Bosses From Swarms");
            GUILayout.Label($"Max Enemy Swarm Size: {s.WaveConcurrency.MaxEnemySwarmSize}");
            s.WaveConcurrency.MaxEnemySwarmSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(s.WaveConcurrency.MaxEnemySwarmSize, 2f, 10f, GUILayout.Width(280f)));
            s.WaveConcurrency.SuppressCameraSnapMidWave = GUILayout.Toggle(s.WaveConcurrency.SuppressCameraSnapMidWave, " Suppress Mid-Wave Camera Auto-Snap");
            GUILayout.Label($"Wave Watchdog Timeout: {s.WaveConcurrency.WaveWatchdogSeconds:F1}s");
            s.WaveConcurrency.WaveWatchdogSeconds = Mathf.Round(GUILayout.HorizontalSlider(s.WaveConcurrency.WaveWatchdogSeconds, 6f, 30f, GUILayout.Width(280f)) * 2f) / 2f;
        }

        private static void DrawProfilesAndDiagTab(UnityModManager.ModEntry modEntry, SuiteSettings s)
        {
            GUILayout.Label($"<b>Active Profile:</b> {s.ActiveProfileName}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Preset: Skyrim Solo")) { s.ApplyPreset(SuitePreset.SkyrimSolo); Main.SyncSuiteToRuntimeSettings(); }
            if (GUILayout.Button("Preset: Full Auto-Battler")) { s.ApplyPreset(SuitePreset.FullAutoBattler); Main.SyncSuiteToRuntimeSettings(); }
            if (GUILayout.Button("Preset: Turbo RTwP")) { s.ApplyPreset(SuitePreset.TurboPseudoRTwP); Main.SyncSuiteToRuntimeSettings(); }
            if (GUILayout.Button("Preset: Hardcore")) { s.ApplyPreset(SuitePreset.ConservativeHardcore); Main.SyncSuiteToRuntimeSettings(); }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            _newProfileName = GUILayout.TextField(_newProfileName, GUILayout.Width(200f));
            if (GUILayout.Button("Save Profile JSON", GUILayout.Width(130f)))
            {
                SettingsStore.SaveProfile(modEntry, s, _newProfileName);
            }
            if (GUILayout.Button("Reset All Defaults", GUILayout.Width(130f)))
            {
                Main.SuiteSettings = new SuiteSettings();
                Main.SyncSuiteToRuntimeSettings();
                SettingsStore.Save(modEntry, Main.SuiteSettings);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            s.Diagnostics.VerboseLogging = GUILayout.Toggle(s.Diagnostics.VerboseLogging, " Verbose Logging (GameLogFull.txt)");
            s.Diagnostics.LogMissedOpportunities = GUILayout.Toggle(s.Diagnostics.LogMissedOpportunities, " Log observed missed ability opportunities after combat");
            GUILayout.BeginHorizontal();
            s.Diagnostics.LogTurns = GUILayout.Toggle(s.Diagnostics.LogTurns, " Turns");
            s.Diagnostics.LogSpatial = GUILayout.Toggle(s.Diagnostics.LogSpatial, " Spatial");
            s.Diagnostics.LogScoring = GUILayout.Toggle(s.Diagnostics.LogScoring, " Scoring");
            s.Diagnostics.LogConsumables = GUILayout.Toggle(s.Diagnostics.LogConsumables, " Belt");
            s.Diagnostics.LogDlcHandlers = GUILayout.Toggle(s.Diagnostics.LogDlcHandlers, " DLC");
            s.Diagnostics.LogSpaceCombat = GUILayout.Toggle(s.Diagnostics.LogSpaceCombat, " Space");
            s.Diagnostics.LogWaves = GUILayout.Toggle(s.Diagnostics.LogWaves, " Waves");
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Audit Current Party Abilities", GUILayout.Width(210f), GUILayout.Height(26f)))
            {
                AbilityAuditReporter.AuditCurrentParty();
            }
            if (GUILayout.Button("Run Live Smoke Test", GUILayout.Width(170f), GUILayout.Height(26f)))
            {
                LiveSmokeTestRunner.RunAll();
            }
            if (GUILayout.Button("Copy Report", GUILayout.Width(110f), GUILayout.Height(26f)))
            {
                LiveSmokeTestRunner.CopyReportToClipboard();
            }
            if (GUILayout.Button("Dump Party Blueprints to Log", GUILayout.Width(210f), GUILayout.Height(26f)))
            {
                DumpPartyDiagnostics();
            }
            if (GUILayout.Button("Open Settings Folder", GUILayout.Width(160f), GUILayout.Height(26f)))
            {
                try { Process.Start(new ProcessStartInfo { FileName = modEntry.Path, UseShellExecute = true }); }
                catch (Exception ex) { Main.Error("Open Settings Folder", ex); }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginVertical("box");
            GUILayout.Label(LiveSmokeTestRunner.LastReport);
            GUILayout.EndVertical();
        }

        private static void ResetTabToDefaults(int tab, SuiteSettings s)
        {
            switch (tab)
            {
                case 0: s.General = new GeneralSettings(); break;
                case 1: s.Exploration = new ExplorationSettings(); break;
                case 2: s.CombatGlobal = new CombatGlobalSettings(); break;
                case 3: s.Dlc = new DlcSettings(); break;
                case 4: s.HudAndPacing = new HudAndPacingSettings(); break;
                case 5: s.SpaceCombat = new SpaceCombatSettings(); break;
                case 6: s.WaveConcurrency = new WaveConcurrencySettings(); break;
                case 7: s.Diagnostics = new DiagnosticsSettings(); break;
            }
            Main.Log($"Reset tab {TabNames[tab]} to defaults.");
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
            sb.AppendLine("=== Sofia's AI Suite Party Diagnostics Dump ===");
            foreach (BaseUnitEntity unit in party)
            {
                if (unit == null || unit is StarshipEntity) continue;
                CombatRole role = RoleDetector.DetectRole(unit);
                int beltCount = BeltConsumableScanner.ScanEquippedBelt(unit, respectPermissions: false).Count;
                sb.AppendLine($"  • {unit.CharacterName} | MC={unit.IsMainCharacter} | Pet={unit.IsPet} | Role={role} | Belt={beltCount}");
            }
            Main.Log(sb.ToString());
        }
    }
}
