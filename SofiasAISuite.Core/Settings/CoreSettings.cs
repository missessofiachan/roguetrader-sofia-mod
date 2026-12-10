using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Settings
{
    [Serializable]
    public class UnitOverrideRecord
    {
        public string UnitKey = string.Empty;
        public string DisplayName = string.Empty;
        public bool AiEnabled = true;
        public CombatRole RoleOverride = CombatRole.Auto;
        public bool AllowBeltConsumables = true;
    }

    [Serializable]
    public class CoreSettings
    {
        public bool GlobalAiEnabled = true;
        public ControlMode ActiveControlMode = ControlMode.SoloProtagonist;
        public bool AutoPauseOnLordCaptainCritical = true;
        public int LordCaptainCriticalPausePercent = 25;
        public bool FamiliarsInheritOwnerAiToggle = true;
        public bool SkyrimSoloExploration = true;
        public bool PostCombatAutoReload = true;
        public bool ShowCombatOverlayHUD = true;
        public float HudPosX = 20f;
        public float HudPosY = 80f;

        public bool AllowBeltMedkits = true;
        public bool AllowBeltStimms = false;
        public bool AllowBeltGrenades = false;
        public bool AllowLordCaptainBeltConsumables = false;
        public int KeepReserveMedkits = 1;
        public int EmergencyMedkitBypassPercent = 35;

        public bool AllowFriendlyFire = false;
        public int HealThresholdPercent = 65;
        public int OutOfCombatHealThresholdPercent = 75;
        public int BladedancerMinHpPercent = 35;
        public int MinDotStacksBeforeDetonate = 2;
        public int MotiveEmpowerThreshold = 4;
        public int MaxVeilDegradation = 15;
        public int AutoStabilizeVeilAt = 12;
        public bool AllowUnsanctionedRisk = false;
        public int HeroicActMinEnemies = 3;
        public float LordCaptainSpotlightBonus = 100f;
        public int MaxActionsPerTurn = 15;
        public float TurnWatchdogSeconds = 8.0f;

        public bool EnableSpaceCombatAI = false;
        public SpaceStance SpaceStance = SpaceStance.Balanced;
        public int SpaceRepairThresholdPercent = 65;

        public WaveMode ActiveWaveMode = WaveMode.Off;
        public bool EnableEnemySwarmConcurrency = false;
        public int MaxEnemySwarmSize = 6;
        public float WaveWatchdogSeconds = 14.0f;

        [XmlArray("PerUnitOverrides")]
        [XmlArrayItem("Unit")]
        public List<UnitOverrideRecord> PerUnitOverrides = new List<UnitOverrideRecord>();

        public bool GetUnitAiEnabled(string key, bool defaultValue)
        {
            for (int i = 0; i < PerUnitOverrides.Count; i++)
            {
                if (PerUnitOverrides[i].UnitKey == key) return PerUnitOverrides[i].AiEnabled;
            }
            return defaultValue;
        }

        public CombatRole GetUnitRole(string key)
        {
            for (int i = 0; i < PerUnitOverrides.Count; i++)
            {
                if (PerUnitOverrides[i].UnitKey == key) return PerUnitOverrides[i].RoleOverride;
            }
            return CombatRole.Auto;
        }

        public string SerializeToXml()
        {
            var serializer = new XmlSerializer(typeof(CoreSettings));
            using var writer = new StringWriter();
            serializer.Serialize(writer, this);
            return writer.ToString();
        }

        public static CoreSettings DeserializeFromXml(string xml)
        {
            var serializer = new XmlSerializer(typeof(CoreSettings));
            using var reader = new StringReader(xml);
            return (CoreSettings)serializer.Deserialize(reader);
        }
    }
}
