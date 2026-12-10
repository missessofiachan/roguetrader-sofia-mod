using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using FollowerAI.Brain;
using FollowerAI.Core;
using UnityModManagerNet;

namespace FollowerAI
{
    [Serializable]
    public class UnitOverrideEntry
    {
        public string UnitKey = string.Empty;
        public string DisplayName = string.Empty;
        public bool AiEnabled = true;
        public CombatRole RoleOverride = CombatRole.Auto;
    }

    public class Settings : UnityModManager.ModSettings
    {
        public bool GlobalAiEnabled = true;
        public ControlMode ActiveControlMode = ControlMode.SoloProtagonist;
        public bool SkyrimSoloExploration = true;

        // Belt Consumable Economy permissions
        public bool AllowBeltMedkits = true;
        public bool AllowBeltStimms = false;
        public bool AllowBeltGrenades = false;
        public bool AllowLordCaptainBeltConsumables = false;
        public int KeepReserveMedkits = 1;

        public bool AllowFriendlyFire = false;
        public bool AllowGrazingShots = false;

        // Thresholds & Safeguards
        public int HealThresholdPercent = 65;
        public int OutOfCombatHealThresholdPercent = 75;
        public int BladedancerMinHpPercent = 35;
        public int MaxVeilDegradation = 15;
        public bool AllowUnsanctionedRisk = false;
        public int HeroicActMinEnemies = 3;
        public int MaxActionsPerTurn = 15;
        public float TurnWatchdogSeconds = 8.0f;
        public bool VerboseLogging = true;

        [XmlArray("PerUnitOverrides")]
        [XmlArrayItem("Unit")]
        public List<UnitOverrideEntry> PerUnitOverrides = new List<UnitOverrideEntry>();

        public bool GetUnitOverride(string unitKey, bool defaultValue)
        {
            if (string.IsNullOrEmpty(unitKey))
            {
                return defaultValue;
            }

            for (int i = 0; i < PerUnitOverrides.Count; i++)
            {
                if (string.Equals(PerUnitOverrides[i].UnitKey, unitKey, StringComparison.Ordinal))
                {
                    return PerUnitOverrides[i].AiEnabled;
                }
            }

            return defaultValue;
        }

        public void SetUnitOverride(string unitKey, string displayName, bool enabled)
        {
            if (string.IsNullOrEmpty(unitKey))
            {
                return;
            }

            for (int i = 0; i < PerUnitOverrides.Count; i++)
            {
                if (string.Equals(PerUnitOverrides[i].UnitKey, unitKey, StringComparison.Ordinal))
                {
                    PerUnitOverrides[i].DisplayName = displayName;
                    PerUnitOverrides[i].AiEnabled = enabled;
                    return;
                }
            }

            PerUnitOverrides.Add(new UnitOverrideEntry
            {
                UnitKey = unitKey,
                DisplayName = displayName,
                AiEnabled = enabled
            });
        }

        public CombatRole GetUnitRoleOverride(string unitKey)
        {
            if (string.IsNullOrEmpty(unitKey))
            {
                return CombatRole.Auto;
            }

            for (int i = 0; i < PerUnitOverrides.Count; i++)
            {
                if (string.Equals(PerUnitOverrides[i].UnitKey, unitKey, StringComparison.Ordinal))
                {
                    return PerUnitOverrides[i].RoleOverride;
                }
            }

            return CombatRole.Auto;
        }

        public void SetUnitRoleOverride(string unitKey, string displayName, CombatRole role)
        {
            if (string.IsNullOrEmpty(unitKey))
            {
                return;
            }

            for (int i = 0; i < PerUnitOverrides.Count; i++)
            {
                if (string.Equals(PerUnitOverrides[i].UnitKey, unitKey, StringComparison.Ordinal))
                {
                    PerUnitOverrides[i].DisplayName = displayName;
                    PerUnitOverrides[i].RoleOverride = role;
                    return;
                }
            }

            PerUnitOverrides.Add(new UnitOverrideEntry
            {
                UnitKey = unitKey,
                DisplayName = displayName,
                AiEnabled = true,
                RoleOverride = role
            });
        }

        public override void Save(UnityModManager.ModEntry modEntry)
        {
            Save(this, modEntry);
        }
    }
}
