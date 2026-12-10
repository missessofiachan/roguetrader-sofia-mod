using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using SofiasAISuite.Brain;
using SofiasAISuite.Concurrency;
using SofiasAISuite.Core;
using SofiasAISuite.SpaceCombat;
using UnityModManagerNet;

namespace SofiasAISuite
{
    [Serializable]
    public class UnitOverrideEntry
    {
        public string UnitKey = string.Empty;
        public string DisplayName = string.Empty;
        public bool AiEnabled = true;
        public CombatRole RoleOverride = CombatRole.Auto;
        public bool AllowBeltConsumables = true;
    }

    public class Settings : UnityModManager.ModSettings
    {
        public bool GlobalAiEnabled = true;
        public ControlMode ActiveControlMode = ControlMode.SoloProtagonist;
        public bool SkyrimSoloExploration = true;

        // Tactical Combat Overlay HUD
        public bool ShowCombatOverlayHUD = true;
        public float HudPosX = 20f;
        public float HudPosY = 80f;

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

        // Space Combat Auto-Battler (Phase 7)
        public bool EnableSpaceCombatAI = false;
        public SpaceTacticalStance SpaceStance = SpaceTacticalStance.Balanced;
        public bool AutoUseSpaceUltimates = true;
        public bool AllowAggressiveRamming = false;
        public int SpaceRepairThresholdPercent = 65;
        public float SpaceTurnWatchdogSeconds = 10.0f;
        public int MaxSpaceActionsPerTurn = 15;

        // Concurrent Wave Execution (Phase 8)
        public WaveMode ActiveWaveMode = WaveMode.Off;
        public float WaveWatchdogSeconds = 14.0f;
        public int WaveStaggerMinMs = 150;
        public int WaveStaggerMaxMs = 350;
        public bool SuppressWaveCameraSnap = true;
        public bool UseAverageInitiativeForSideOrder = false;
        public bool EnableEnemySwarmConcurrency = false;
        public int MaxEnemySwarmSize = 6;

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

        public bool GetUnitBeltAllowed(string unitKey)
        {
            if (string.IsNullOrEmpty(unitKey))
            {
                return true;
            }

            for (int i = 0; i < PerUnitOverrides.Count; i++)
            {
                if (string.Equals(PerUnitOverrides[i].UnitKey, unitKey, StringComparison.Ordinal))
                {
                    return PerUnitOverrides[i].AllowBeltConsumables;
                }
            }

            return true;
        }

        public void SetUnitBeltAllowed(string unitKey, string displayName, bool allowed)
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
                    PerUnitOverrides[i].AllowBeltConsumables = allowed;
                    return;
                }
            }

            PerUnitOverrides.Add(new UnitOverrideEntry
            {
                UnitKey = unitKey,
                DisplayName = displayName,
                AiEnabled = true,
                AllowBeltConsumables = allowed
            });
        }

        public void ResetToDefaults()
        {
            GlobalAiEnabled = true;
            ActiveControlMode = ControlMode.SoloProtagonist;
            SkyrimSoloExploration = true;
            ShowCombatOverlayHUD = true;
            HudPosX = 20f;
            HudPosY = 80f;
            AllowBeltMedkits = true;
            AllowBeltStimms = false;
            AllowBeltGrenades = false;
            AllowLordCaptainBeltConsumables = false;
            KeepReserveMedkits = 1;
            AllowFriendlyFire = false;
            AllowGrazingShots = false;
            HealThresholdPercent = 65;
            OutOfCombatHealThresholdPercent = 75;
            BladedancerMinHpPercent = 35;
            MaxVeilDegradation = 15;
            AllowUnsanctionedRisk = false;
            HeroicActMinEnemies = 3;
            MaxActionsPerTurn = 15;
            TurnWatchdogSeconds = 8.0f;
            VerboseLogging = true;
            EnableSpaceCombatAI = false;
            SpaceStance = SpaceTacticalStance.Balanced;
            AutoUseSpaceUltimates = true;
            AllowAggressiveRamming = false;
            SpaceRepairThresholdPercent = 65;
            SpaceTurnWatchdogSeconds = 10.0f;
            MaxSpaceActionsPerTurn = 15;
            ActiveWaveMode = WaveMode.Off;
            WaveWatchdogSeconds = 14.0f;
            WaveStaggerMinMs = 150;
            WaveStaggerMaxMs = 350;
            SuppressWaveCameraSnap = true;
            UseAverageInitiativeForSideOrder = false;
            EnableEnemySwarmConcurrency = false;
            MaxEnemySwarmSize = 6;
            PerUnitOverrides.Clear();
        }

        public override void Save(UnityModManager.ModEntry modEntry)
        {
            Save(this, modEntry);
        }
    }
}
