using System;
using System.Collections.Generic;
using System.IO;
using SofiasAISuite.Core.Settings;
using UnityModManagerNet;

namespace SofiasAISuite
{
    public static class SettingsStore
    {
        public static string GetSettingsPath(UnityModManager.ModEntry modEntry)
        {
            return Path.Combine(modEntry.Path, "Settings.json");
        }

        public static string GetProfilesDir(UnityModManager.ModEntry modEntry)
        {
            return Path.Combine(modEntry.Path, "Profiles");
        }

        public static SuiteSettings Load(UnityModManager.ModEntry modEntry)
        {
            try
            {
                string path = GetSettingsPath(modEntry);
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    return SuiteSettings.FromJson(json);
                }
            }
            catch (Exception ex)
            {
                Main.Error("SettingsStore.Load()", ex);
            }

            SuiteSettings fresh = SuiteSettings.CreateDefault();
            Save(modEntry, fresh);
            Main.Log($"First-run initialized with preset '{fresh.ActiveProfileName}'. Hotkeys: {fresh.General.TogglePauseHotkey} (Pause/Resume), {fresh.General.CycleControlModeHotkey} (Solo / Auto-Battler), {fresh.General.ToggleCombatHudHotkey} (Toggle HUD).");
            return fresh;
        }

        public static void Save(UnityModManager.ModEntry modEntry, SuiteSettings settings)
        {
            try
            {
                string path = GetSettingsPath(modEntry);
                File.WriteAllText(path, settings.ToJson());
            }
            catch (Exception ex)
            {
                Main.Error("SettingsStore.Save()", ex);
            }
        }

        public static void SaveProfile(UnityModManager.ModEntry modEntry, SuiteSettings settings, string profileName)
        {
            try
            {
                string dir = GetProfilesDir(modEntry);
                Directory.CreateDirectory(dir);
                string safeName = SanitizeFileName(profileName);
                string filePath = Path.Combine(dir, $"{safeName}.json");
                SuiteSettings clone = settings.Clone(profileName);
                File.WriteAllText(filePath, clone.ToJson());
                Main.Log($"Saved profile '{profileName}' to {filePath}");
            }
            catch (Exception ex)
            {
                Main.Error($"SettingsStore.SaveProfile({profileName})", ex);
            }
        }

        public static List<string> ListProfiles(UnityModManager.ModEntry modEntry)
        {
            var list = new List<string>();
            try
            {
                string dir = GetProfilesDir(modEntry);
                if (Directory.Exists(dir))
                {
                    foreach (string file in Directory.GetFiles(dir, "*.json"))
                    {
                        list.Add(Path.GetFileNameWithoutExtension(file));
                    }
                }
            }
            catch (Exception ex)
            {
                Main.Error("SettingsStore.ListProfiles()", ex);
            }
            return list;
        }

        public static SuiteSettings? LoadProfile(UnityModManager.ModEntry modEntry, string profileName)
        {
            try
            {
                string filePath = Path.Combine(GetProfilesDir(modEntry), $"{SanitizeFileName(profileName)}.json");
                if (File.Exists(filePath))
                {
                    return SuiteSettings.FromJson(File.ReadAllText(filePath));
                }
            }
            catch (Exception ex)
            {
                Main.Error($"SettingsStore.LoadProfile({profileName})", ex);
            }
            return null;
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return string.IsNullOrWhiteSpace(name) ? "Profile" : name.Trim();
        }
    }
}
