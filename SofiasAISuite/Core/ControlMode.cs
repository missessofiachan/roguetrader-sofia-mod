using System;
using Kingmaker.EntitySystem.Entities;

namespace SofiasAISuite.Core
{
    public enum ControlMode
    {
        SoloProtagonist = 0,
        FullAutoBattler = 1,
        CustomPerUnit = 2
    }

    public static class ControlModeState
    {
        public const string MainCharacterKey = "MAIN_CHARACTER";

        /// <summary>
        /// Live runtime pause override (toggled via F8). When true, AI immediately yields control to the player.
        /// </summary>
        public static bool IsPaused { get; set; }

        public static string GetUnitKey(BaseUnitEntity unit)
        {
            if (unit == null)
            {
                return string.Empty;
            }

            if (unit.IsMainCharacter)
            {
                return MainCharacterKey;
            }

            if (!string.IsNullOrEmpty(unit.UniqueId))
            {
                return unit.UniqueId;
            }

            if (unit.Blueprint != null && !string.IsNullOrEmpty(unit.Blueprint.AssetGuid))
            {
                return unit.Blueprint.AssetGuid;
            }

            return unit.CharacterName ?? string.Empty;
        }

        public static bool ShouldAiControlUnit(BaseUnitEntity? unit)
            => ShouldAiControlUnit(unit, 0);

        private static bool ShouldAiControlUnit(BaseUnitEntity? unit, int ownerDepth)
        {
            if (unit == null || !Main.IsEnabled || Main.Settings == null)
            {
                return false;
            }

            if (IsPaused || !Main.Settings.GlobalAiEnabled)
            {
                return false;
            }

            if (unit is StarshipEntity)
            {
                return false;
            }

            if (!unit.IsInPlayerParty)
            {
                return false;
            }

            if (Main.SuiteSettings?.Dlc?.FamiliarsInheritOwnerAiToggle == true && unit.IsPet && unit.Master != null)
            {
                if (ownerDepth >= 16)
                {
                    Main.Log($"[Control] Familiar ownership chain too deep for {unit.CharacterName}; yielding control.");
                    return false;
                }
                return ShouldAiControlUnit(unit.Master, ownerDepth + 1);
            }

            switch (Main.Settings.ActiveControlMode)
            {
                case ControlMode.SoloProtagonist:
                    if (unit.IsMainCharacter)
                    {
                        return false;
                    }

                    // Pets/familiars owned by the Lord Captain stay manual in SoloProtagonist unless explicitly handled otherwise;
                    // companion-owned familiars (e.g. Solomorne's Glaito / Overseer familiars) are AI-controlled.
                    if (unit.IsPet && unit.Master != null && unit.Master.IsMainCharacter)
                    {
                        return false;
                    }

                    return true;

                case ControlMode.FullAutoBattler:
                    return true;

                case ControlMode.CustomPerUnit:
                    string key = GetUnitKey(unit);
                    bool defaultEnabled = !unit.IsMainCharacter;
                    return Main.Settings.GetUnitOverride(key, defaultEnabled);

                default:
                    return false;
            }
        }
    }
}
