using System;
using System.Collections.Generic;
using System.Reflection;
using FollowerAI.Core;
using FollowerAI.Exploration;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;
using UnityModManagerNet;

namespace FollowerAI
{
    public static class Main
    {
        public static UnityModManager.ModEntry ModEntry { get; private set; } = null!;
        public static Settings Settings { get; private set; } = null!;
        public static bool IsEnabled { get; private set; }

        private static Harmony? _harmony;

        private static readonly string[] ControlModeLabels =
        {
            "Solo Protagonist (Companions AI, Lord Captain Manual)",
            "Full Auto-Battler (All Units Including Lord Captain)",
            "Custom Per-Unit (Checkboxes Below)"
        };

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;

            try
            {
                Settings = UnityModManager.ModSettings.Load<Settings>(modEntry);

                modEntry.OnToggle = OnToggle;
                modEntry.OnGUI = OnGUI;
                modEntry.OnSaveGUI = OnSaveGUI;
                modEntry.OnUpdate = OnUpdate;

                Log("Loaded successfully.");
                return true;
            }
            catch (Exception ex)
            {
                modEntry.Logger.LogException("Failed during Load()", ex);
                return false;
            }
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
                    Log("Harmony patches applied.");
                }
                else
                {
                    TurnOrchestrator.Reset("Mod disabled");
                    SoloSelectionController.Reset();
                    OutOfCombatTriage.Reset();
                    _harmony?.UnpatchAll(modEntry.Info.Id);
                    Log("Harmony patches removed.");
                }

                return true;
            }
            catch (Exception ex)
            {
                modEntry.Logger.LogException("Failed during OnToggle()", ex);
                return false;
            }
        }

        private static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            Hotkeys.Update();
            SoloSelectionController.Update();
            OutOfCombatTriage.Update();
        }

        private static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            try
            {
                GUILayout.BeginVertical();

                Settings.GlobalAiEnabled = GUILayout.Toggle(
                    Settings.GlobalAiEnabled,
                    " Enable Companion Combat AI");

                GUILayout.BeginHorizontal();
                string pauseLabel = ControlModeState.IsPaused
                    ? "<b><color=yellow>STATUS: PAUSED (Press F8 to Resume)</color></b>"
                    : "<b><color=lime>STATUS: ACTIVE (Press F8 to Pause mid-turn)</color></b>";
                GUILayout.Label(pauseLabel, GUILayout.Width(340));
                if (GUILayout.Button(ControlModeState.IsPaused ? "Resume AI (F8)" : "Pause AI (F8)", GUILayout.Width(130)))
                {
                    Hotkeys.TogglePause();
                }
                GUILayout.EndHorizontal();

                GUILayout.Space(6);
                GUILayout.Label("<b>Control Mode (Press F9 in-game to cycle Solo / Full Auto-Battler)</b>");
                int selectedMode = (int)Settings.ActiveControlMode;
                int newMode = GUILayout.SelectionGrid(selectedMode, ControlModeLabels, 1);
                if (newMode != selectedMode)
                {
                    Settings.ActiveControlMode = (ControlMode)newMode;
                    TurnOrchestrator.Reset($"Mode changed to {Settings.ActiveControlMode} via UI");
                }

                if (Settings.ActiveControlMode == ControlMode.CustomPerUnit)
                {
                    DrawPerUnitOverridesGUI();
                }

                GUILayout.Space(8);
                Settings.SkyrimSoloExploration = GUILayout.Toggle(
                    Settings.SkyrimSoloExploration,
                    " Skyrim-Style Solo Exploration (Auto-select Lord Captain & out-of-combat auto-heal)");

                GUILayout.Space(8);
                GUILayout.Label("<b>Equipped Belt Consumables</b>");

                Settings.AllowBeltMedkits = GUILayout.Toggle(
                    Settings.AllowBeltMedkits,
                    " Allow companions to use equipped Medkits");

                Settings.AllowBeltStimms = GUILayout.Toggle(
                    Settings.AllowBeltStimms,
                    " Allow companions to use equipped Combat Stimms");

                Settings.AllowBeltGrenades = GUILayout.Toggle(
                    Settings.AllowBeltGrenades,
                    " Allow companions to use equipped Grenades & Deployables");

                Settings.AllowLordCaptainBeltConsumables = GUILayout.Toggle(
                    Settings.AllowLordCaptainBeltConsumables,
                    " Allow Lord Captain to use belt consumables (in Full Auto-Battler)");

                GUILayout.Label($"Keep Reserve Medkits (Out-of-Combat Triage): {Settings.KeepReserveMedkits}");
                Settings.KeepReserveMedkits = Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(Settings.KeepReserveMedkits, 0f, 5f, GUILayout.Width(280)));

                Settings.AllowFriendlyFire = GUILayout.Toggle(
                    Settings.AllowFriendlyFire,
                    " Allow AoE / Burst friendly fire");

                Settings.AllowGrazingShots = GUILayout.Toggle(
                    Settings.AllowGrazingShots,
                    " Allow Grazing Shots (negligible <10% HP friendly splash)");

                GUILayout.Space(8);
                GUILayout.Label("<b>Thresholds & Anti-Softlock Safeguards</b>");

                GUILayout.Label($"In-Combat Heal Trigger HP Threshold: {Settings.HealThresholdPercent}%");
                Settings.HealThresholdPercent = Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(Settings.HealThresholdPercent, 15f, 95f, GUILayout.Width(280)));

                GUILayout.Label($"Out-of-Combat Triage HP Threshold: {Settings.OutOfCombatHealThresholdPercent}%");
                Settings.OutOfCombatHealThresholdPercent = Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(Settings.OutOfCombatHealThresholdPercent, 25f, 95f, GUILayout.Width(280)));

                GUILayout.Label($"Self-Damage Ability HP Floor (e.g., Kibellah): {Settings.BladedancerMinHpPercent}%");
                Settings.BladedancerMinHpPercent = Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(Settings.BladedancerMinHpPercent, 10f, 80f, GUILayout.Width(280)));

                GUILayout.Label($"Max Veil Degradation Threshold: {Settings.MaxVeilDegradation}");
                Settings.MaxVeilDegradation = Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(Settings.MaxVeilDegradation, 5f, 20f, GUILayout.Width(280)));

                Settings.AllowUnsanctionedRisk = GUILayout.Toggle(
                    Settings.AllowUnsanctionedRisk,
                    " Allow Unsanctioned Psyker Perils Risk above Veil threshold");

                GUILayout.Label($"Heroic Act Minimum Enemies (or Boss): {Settings.HeroicActMinEnemies}");
                Settings.HeroicActMinEnemies = Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(Settings.HeroicActMinEnemies, 1f, 8f, GUILayout.Width(280)));

                GUILayout.Label($"Turn Watchdog Timeout: {Settings.TurnWatchdogSeconds:F1}s");
                Settings.TurnWatchdogSeconds = Mathf.Round(
                    GUILayout.HorizontalSlider(Settings.TurnWatchdogSeconds, 3f, 20f, GUILayout.Width(280)) * 2f) / 2f;

                GUILayout.Label($"Max Actions Per Turn Cap: {Settings.MaxActionsPerTurn}");
                Settings.MaxActionsPerTurn = Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(Settings.MaxActionsPerTurn, 5f, 30f, GUILayout.Width(280)));

                GUILayout.Space(8);
                Settings.VerboseLogging = GUILayout.Toggle(
                    Settings.VerboseLogging,
                    " Verbose AI Decision Logging (writes to GameLogFull.txt)");

                GUILayout.EndVertical();
            }
            catch (Exception ex)
            {
                Error("OnGUI()", ex);
            }
        }

        private static void DrawPerUnitOverridesGUI()
        {
            GUILayout.Space(4);
            GUILayout.BeginVertical("box");
            GUILayout.Label("<b>Per-Unit AI Overrides</b>");

            bool mcEnabled = Settings.GetUnitOverride(ControlModeState.MainCharacterKey, false);
            bool newMcEnabled = GUILayout.Toggle(mcEnabled, " Lord Captain (Main Character)");
            if (newMcEnabled != mcEnabled)
            {
                Settings.SetUnitOverride(ControlModeState.MainCharacterKey, "Lord Captain", newMcEnabled);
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

                    bool enabled = Settings.GetUnitOverride(key, true);
                    bool newEnabled = GUILayout.Toggle(enabled, label);
                    if (newEnabled != enabled)
                    {
                        Settings.SetUnitOverride(key, unit.CharacterName, newEnabled);
                    }
                }
            }
            else
            {
                GUILayout.Label("  <i>Load a save to configure individual companions, mercenaries, and familiars.</i>");
            }

            GUILayout.EndVertical();
        }

        private static void OnSaveGUI(UnityModManager.ModEntry modEntry)
        {
            Settings.Save(modEntry);
        }

        public static void Log(string message)
        {
            ModEntry?.Logger.Log($"[FollowerAI] {message}");
        }

        public static void LogVerbose(string message)
        {
            if (Settings?.VerboseLogging == true)
            {
                ModEntry?.Logger.Log($"[FollowerAI][Debug] {message}");
            }
        }

        public static void Error(string context, Exception ex)
        {
            ModEntry?.Logger.LogException($"[FollowerAI] {context}", ex);
        }
    }
}
