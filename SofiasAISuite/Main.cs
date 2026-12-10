using System;
using System.Reflection;
using HarmonyLib;
using SofiasAISuite.Core;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Diagnostics;
using SofiasAISuite.Exploration;
using SofiasAISuite.UI;
using UnityModManagerNet;

namespace SofiasAISuite
{
    public static class Main
    {
        public static UnityModManager.ModEntry ModEntry { get; private set; } = null!;
        public static Settings Settings { get; private set; } = null!;
        public static SuiteSettings SuiteSettings { get; set; } = new SuiteSettings();
        public static bool IsEnabled { get; private set; }

        private static Harmony? _harmony;

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;

            try
            {
                Settings = UnityModManager.ModSettings.Load<Settings>(modEntry);
                SuiteSettings = SettingsStore.Load(modEntry);
                SyncSuiteToRuntimeSettings();

                modEntry.OnToggle = OnToggle;
                modEntry.OnGUI = OnGUI;
                modEntry.OnSaveGUI = OnSaveGUI;
                modEntry.OnUpdate = OnUpdate;

                Log("Loaded successfully.");
                return true;
            }
            catch (Exception ex)
            {
                modEntry.Logger.LogException("[SofiasAISuite] Failed during Load()", ex);
                return false;
            }
        }

        public static void SyncSuiteToRuntimeSettings()
        {
            if (Settings == null || SuiteSettings == null) return;
            Settings.GlobalAiEnabled = SuiteSettings.General.GlobalAiEnabled;
            Settings.ActiveControlMode = (Core.ControlMode)(int)SuiteSettings.General.ControlMode;
            Settings.MaxActionsPerTurn = SuiteSettings.General.MaxActionsPerTurn;
            Settings.TurnWatchdogSeconds = SuiteSettings.General.TurnWatchdogSeconds;
            Settings.SkyrimSoloExploration = SuiteSettings.Exploration.SkyrimSoloExploration;
            Settings.OutOfCombatHealThresholdPercent = SuiteSettings.Exploration.OutOfCombatHealThresholdPercent;
            Settings.AllowBeltMedkits = SuiteSettings.Exploration.AllowBeltMedkits;
            Settings.AllowBeltStimms = SuiteSettings.Exploration.AllowBeltStimms;
            Settings.AllowBeltGrenades = SuiteSettings.Exploration.AllowBeltGrenades;
            Settings.AllowLordCaptainBeltConsumables = SuiteSettings.Exploration.AllowLordCaptainAutoConsumables;
            Settings.KeepReserveMedkits = SuiteSettings.Exploration.ReserveMedkitsPerUnit;
            Settings.BladedancerMinHpPercent = SuiteSettings.Dlc.SelfDamageMinHpFloorPercent;
            Settings.MaxVeilDegradation = SuiteSettings.Dlc.MaxVeilDegradationThreshold;
            Settings.AllowUnsanctionedRisk = SuiteSettings.Dlc.AllowUnsanctionedPerilsRisk;
            Settings.HeroicActMinEnemies = SuiteSettings.CombatGlobal.HeroicActMinEnemiesAlive;
            Settings.ShowCombatOverlayHUD = SuiteSettings.HudAndPacing.ShowCombatOverlayHud;
            Settings.EnableSpaceCombatAI = SuiteSettings.SpaceCombat.EnableSpaceCombatAI;
            Settings.SpaceStance = (SpaceCombat.SpaceTacticalStance)(int)SuiteSettings.SpaceCombat.SpaceTacticalStance;
            Settings.AutoUseSpaceUltimates = SuiteSettings.SpaceCombat.AutoUseVoidshipUltimates;
            Settings.AllowAggressiveRamming = SuiteSettings.SpaceCombat.AllowAggressiveRamming;
            Settings.SpaceRepairThresholdPercent = SuiteSettings.SpaceCombat.SpaceHullRepairThresholdPercent;
            Settings.SpaceTurnWatchdogSeconds = SuiteSettings.SpaceCombat.SpaceTurnWatchdogSeconds;
            Settings.ActiveWaveMode = (Concurrency.WaveMode)(int)SuiteSettings.WaveConcurrency.WaveMode;
            Settings.EnableEnemySwarmConcurrency = SuiteSettings.WaveConcurrency.EnableEnemySwarmConcurrency;
            Settings.MaxEnemySwarmSize = SuiteSettings.WaveConcurrency.MaxEnemySwarmSize;
            Settings.WaveStaggerMinMs = SuiteSettings.WaveConcurrency.WaveStaggerMinMs;
            Settings.WaveStaggerMaxMs = SuiteSettings.WaveConcurrency.WaveStaggerMaxMs;
            Settings.SuppressWaveCameraSnap = SuiteSettings.WaveConcurrency.SuppressCameraSnapMidWave;
            Settings.WaveWatchdogSeconds = SuiteSettings.WaveConcurrency.WaveWatchdogSeconds;
            Settings.VerboseLogging = SuiteSettings.Diagnostics.VerboseLogging;
        }

        private static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
        {
            IsEnabled = value;

            try
            {
                if (value)
                {
                    _harmony ??= new Harmony(modEntry.Info.Id);
                    _harmony.PatchAll(Assembly.GetExecutingAssembly());
                    CombatOverlayHUD.Attach();
                    Log("Harmony patches applied and Tactical HUD attached.");
                }
                else
                {
                    TurnOrchestrator.Reset("Mod disabled");
                    CriticalHealthAutoPause.Reset();
                    SoloSelectionController.Reset();
                    OutOfCombatTriage.Reset();
                    MissedOpportunityTracker.Reset();
                    CombatOverlayHUD.Detach();
                    _harmony?.UnpatchAll(modEntry.Info.Id);
                    Log("Harmony patches removed and Tactical HUD detached.");
                }

                return true;
            }
            catch (Exception ex)
            {
                modEntry.Logger.LogException("[SofiasAISuite] Failed during OnToggle()", ex);
                return false;
            }
        }

        private static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            Hotkeys.Update();
            SoloSelectionController.Update();
            OutOfCombatTriage.Update();
            PostCombatAutoReload.Update();
            MissedOpportunityTracker.Update();
        }

        private static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            SettingsUI.Draw(modEntry);
        }

        private static void OnSaveGUI(UnityModManager.ModEntry modEntry)
        {
            SyncSuiteToRuntimeSettings();
            SettingsStore.Save(modEntry, SuiteSettings);
            Settings.Save(modEntry);
        }

        public static void Log(string message)
        {
            ModEntry?.Logger.Log($"[SofiasAISuite] {message}");
        }

        public static void LogVerbose(string message)
        {
            if (Settings?.VerboseLogging == true)
            {
                ModEntry?.Logger.Log($"[SofiasAISuite][Debug] {message}");
            }
        }

        public static void Error(string context, Exception ex)
        {
            ModEntry?.Logger.LogException($"[SofiasAISuite] {context}", ex);
        }
    }
}
