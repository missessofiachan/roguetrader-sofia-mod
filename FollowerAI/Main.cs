using System;
using System.Reflection;
using FollowerAI.Core;
using FollowerAI.Exploration;
using FollowerAI.UI;
using HarmonyLib;
using UnityModManagerNet;

namespace FollowerAI
{
    public static class Main
    {
        public static UnityModManager.ModEntry ModEntry { get; private set; } = null!;
        public static Settings Settings { get; private set; } = null!;
        public static bool IsEnabled { get; private set; }

        private static Harmony? _harmony;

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
                    CombatOverlayHUD.Attach();
                    Log("Harmony patches applied and Tactical HUD attached.");
                }
                else
                {
                    TurnOrchestrator.Reset("Mod disabled");
                    SoloSelectionController.Reset();
                    OutOfCombatTriage.Reset();
                    CombatOverlayHUD.Detach();
                    _harmony?.UnpatchAll(modEntry.Info.Id);
                    Log("Harmony patches removed and Tactical HUD detached.");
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
            SettingsUI.Draw(modEntry);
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
