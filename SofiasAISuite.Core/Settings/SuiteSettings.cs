using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Settings
{
    public enum AbilityRule { Normal = 0, Prioritize = 1, BossesOnly = 2, Blocked = 3 }
    public enum BeltOverrideMode { InheritGlobal = 0, ForceAllow = 1, ForceBlock = 2 }
    public enum RangePreference { Auto = 0, PreferMelee = 1, PreferRanged = 2 }
    public enum OfficerExtraTurnPriority { LordCaptainFirst = 0, HighestDpsAlly = 1, SmartAuto = 2, SpecificUnit = 3 }
    public enum FamiliarStance { Balanced = 0, AggressiveHarass = 1, ProtectOwner = 2 }
    public enum StrikeCraftPriority { Balanced = 0, InterceptTorpedoesFirst = 1, FocusCapitalShips = 2 }
    public enum ModeBInitiativeRule { HighestSingleRoll = 0, FactionAverageRoll = 1 }
    public enum SuitePreset { SkyrimSolo = 0, FullAutoBattler = 1, TurboPseudoRTwP = 2, ConservativeHardcore = 3 }

    public sealed class GeneralSettings
    {
        public ControlMode ControlMode { get; set; } = ControlMode.SoloProtagonist;
        public bool GlobalAiEnabled { get; set; } = true;
        public bool StartCombatPaused { get; set; } = false;
        public bool AutoPauseOnLordCaptainCritical { get; set; } = true;
        public int LordCaptainCriticalPausePercent { get; set; } = 25;
        public int MaxActionsPerTurn { get; set; } = 15;
        public float TurnWatchdogSeconds { get; set; } = 8.0f;

        public string TogglePauseHotkey { get; set; } = "F8";
        public string CycleControlModeHotkey { get; set; } = "F9";
        public string ToggleCombatHudHotkey { get; set; } = "F10";
        public string ForceEndCurrentAiTurnHotkey { get; set; } = "Ctrl+End";
        public string TriggerOutOfCombatTriageHotkey { get; set; } = "F7";
    }

    public sealed class ExplorationSettings
    {
        public bool SkyrimSoloExploration { get; set; } = true;
        public bool RespectManualPortraitClick { get; set; } = true;
        public bool AutoReselectLordCaptainAfterCombat { get; set; } = true;
        public bool PostCombatAutoReload { get; set; } = true;
        public bool OutOfCombatSpottedTrapAvoidance { get; set; } = true;
        public bool EnableOutOfCombatTriage { get; set; } = true;
        public float OutOfCombatTriageDelaySeconds { get; set; } = 1.5f;
        public int OutOfCombatHealThresholdPercent { get; set; } = 75;
        public bool OutOfCombatAutoRemoveInjuries { get; set; } = true;
        public bool PreferFreeHealingBeforeMedkits { get; set; } = true;
        public int ReserveMedkitsPerUnit { get; set; } = 1;
        public int EmergencyMedkitBypassPercent { get; set; } = 35;

        public bool AllowBeltMedkits { get; set; } = true;
        public bool AllowBeltStimms { get; set; } = false;
        public bool StimmsBossOrHighThreatOnly { get; set; } = true;
        public bool AllowBeltGrenades { get; set; } = false;
        public int MinEnemiesForGrenade { get; set; } = 2;
        public bool AllowBeltDeployables { get; set; } = true;
        public bool AllowLordCaptainAutoConsumables { get; set; } = false;
    }

    public sealed class UnitTacticalProfile
    {
        public string UnitKey { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public bool AiEnabled { get; set; } = true;
        public CombatRole RolePreset { get; set; } = CombatRole.Auto;
        public RangePreference RangePreference { get; set; } = RangePreference.Auto;
        public int MinSafeDistanceTiles { get; set; } = 5;
        public int HealTriggerHpPercent { get; set; } = 60;
        public int MinEnemiesForAoE { get; set; } = 2;
        public int MaxAlliesInAoE { get; set; } = 0;
        public int AllowGrazingAoEIfAllyHpAbovePercent { get; set; } = 100;

        public bool UseBuffsBeforeAttack { get; set; } = true;
        public bool FinishLowHpEnemies { get; set; } = true;
        public bool SeekCover { get; set; } = true;
        public bool AllowRetreat { get; set; } = true;
        public bool ConserveAmmo { get; set; } = true;
        public bool AllowWeaponSetSwap { get; set; } = true;
        public bool AllowStepAsideForCleanLine { get; set; } = true;
        public BeltOverrideMode AllowBeltConsumablesOverride { get; set; } = BeltOverrideMode.InheritGlobal;

        public Dictionary<string, AbilityRule> AbilityRules { get; set; } = new Dictionary<string, AbilityRule>();

        public AbilityRule GetAbilityRule(string abilityGuid)
        {
            if (string.IsNullOrEmpty(abilityGuid)) return AbilityRule.Normal;
            return AbilityRules.TryGetValue(abilityGuid, out AbilityRule rule) ? rule : AbilityRule.Normal;
        }
    }

    public sealed class CombatGlobalSettings
    {
        public OfficerExtraTurnPriority OfficerExtraTurnPriority { get; set; } = OfficerExtraTurnPriority.LordCaptainFirst;
        public string SpecificExtraTurnUnitKey { get; set; } = string.Empty;
        public bool AllowHeroicActs { get; set; } = true;
        public int HeroicActMinEnemiesAlive { get; set; } = 3;
        public bool HeroicActAlwaysOnBoss { get; set; } = true;
        public bool AllowDesperateMeasures { get; set; } = false;
        public int DesperateMeasureMaxPartyHpPercent { get; set; } = 40;

        public float KillBonusWeight { get; set; } = 1.0f;
        public float CoverWeight { get; set; } = 1.0f;
        public float HazardAvoidanceWeight { get; set; } = 1.0f;
        public float SupportHealWeight { get; set; } = 1.0f;
        public float AggressionWeight { get; set; } = 1.0f;
        public float PartySynergyStrength { get; set; } = 1.25f;
        public bool SynergyMicroOrderingInWaves { get; set; } = true;
        public float LordCaptainSpotlightBonus { get; set; } = 100f;
    }

    public sealed class DlcSettings
    {
        public int MaxVeilDegradationThreshold { get; set; } = 15;
        public bool AllowUnsanctionedPerilsRisk { get; set; } = false;
        public bool IgnoreVeilCapOnBossEmergency { get; set; } = true;
        public int AutoStabilizeVeilAtThreshold { get; set; } = 12;
        public bool EnforcePsychicTrailBeforeFlare { get; set; } = true;

        public int SelfDamageMinHpFloorPercent { get; set; } = 35;
        public int MinDotStacksBeforeDetonate { get; set; } = 2;
        public bool AllowMultiHopKillChaining { get; set; } = true;

        public bool FamiliarsInheritOwnerAiToggle { get; set; } = true;
        public bool PrioritizeFamiliarProtocols { get; set; } = true;
        public FamiliarStance FamiliarStance { get; set; } = FamiliarStance.Balanced;
        public bool PrioritizeArbitesShieldPositioning { get; set; } = true;

        public int MotiveForceDrainBelowThreshold { get; set; } = 2;
        public int MotiveForceEmpowerAboveThreshold { get; set; } = 4;
        public bool AutoUseCyberneticAugmentAbilities { get; set; } = true;

        public bool AllowNavigatorForcedMovementGrouping { get; set; } = true;
        public bool StrictLargeUnitFootprintSafety { get; set; } = true;
        public float ArchMilitantVersatilityRotationBonus { get; set; } = 1.5f;
    }

    public sealed class HudAndPacingSettings
    {
        public bool ShowCombatOverlayHud { get; set; } = true;
        public bool RememberHudCollapseState { get; set; } = true;
        public bool HudPartyDrawerExpanded { get; set; } = false;
        public bool LockHudPosition { get; set; } = false;
        public float HudOpacity { get; set; } = 0.92f;
        public float HudScale { get; set; } = 1.0f;
        public float HudPosX { get; set; } = 20f;
        public float HudPosY { get; set; } = 80f;
        public bool ShowLiveThoughtTicker { get; set; } = true;
        public int TickerMaxHistoryLines { get; set; } = 3;

        public bool EnableAiTurnSpeedup { get; set; } = true;
        public float AiTurnAnimationSpeedMultiplier { get; set; } = 1.75f;
        public bool ApplySpeedupToEnemyTurns { get; set; } = false;
        public int InterTurnDelayMs { get; set; } = 100;
        public bool SuppressCameraSnapDuringAiTurns { get; set; } = true;
    }

    public sealed class SpaceCombatSettings
    {
        public bool EnableSpaceCombatAI { get; set; } = false;
        public SpaceStance SpaceTacticalStance { get; set; } = SpaceStance.Balanced;
        public float ShieldFacingPreservationWeight { get; set; } = 1.5f;
        public int SpaceHullRepairThresholdPercent { get; set; } = 65;
        public bool AutoUseBridgePostAbilities { get; set; } = true;
        public bool AutoUseVoidshipUltimates { get; set; } = true;
        public int SpaceUltimateMinEnemies { get; set; } = 2;
        public bool AllowAggressiveRamming { get; set; } = false;
        public int RammingMinForeShieldPercent { get; set; } = 60;
        public int RammingMinHullPercent { get; set; } = 70;
        public bool StrictTorpedoEscortSafety { get; set; } = true;
        public StrikeCraftPriority StrikeCraftPriority { get; set; } = StrikeCraftPriority.Balanced;
        public float SpaceTurnWatchdogSeconds { get; set; } = 10.0f;
    }

    public sealed class WaveConcurrencySettings
    {
        public WaveMode WaveMode { get; set; } = WaveMode.ModeA_Opportunistic;
        public ModeBInitiativeRule ModeBInitiativeRule { get; set; } = ModeBInitiativeRule.HighestSingleRoll;
        public bool EnableEnemySwarmConcurrency { get; set; } = false;
        public int MaxEnemySwarmSize { get; set; } = 6;
        public bool ExcludeBossesFromEnemySwarms { get; set; } = true;
        public int WaveStaggerMinMs { get; set; } = 150;
        public int WaveStaggerMaxMs { get; set; } = 350;
        public float HotFiringLaneTtlSeconds { get; set; } = 1.5f;
        public int MaxTargetDeathRePlansPerWave { get; set; } = 2;
        public bool SuppressCameraSnapMidWave { get; set; } = true;
        public float WaveWatchdogSeconds { get; set; } = 14.0f;
    }

    public sealed class DiagnosticsSettings
    {
        public bool VerboseLogging { get; set; } = false;
        public bool LogMissedOpportunities { get; set; } = false;
        public bool LogTurns { get; set; } = true;
        public bool LogSpatial { get; set; } = true;
        public bool LogScoring { get; set; } = true;
        public bool LogConsumables { get; set; } = true;
        public bool LogDlcHandlers { get; set; } = true;
        public bool LogSpaceCombat { get; set; } = true;
        public bool LogWaves { get; set; } = true;
    }

    public sealed class SuiteSettings
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string ActiveProfileName { get; set; } = "Default QoL";

        public static SuiteSettings CreateDefault() => new SuiteSettings();

        public GeneralSettings General { get; set; } = new GeneralSettings();
        public ExplorationSettings Exploration { get; set; } = new ExplorationSettings();
        public CombatGlobalSettings CombatGlobal { get; set; } = new CombatGlobalSettings();
        public DlcSettings Dlc { get; set; } = new DlcSettings();
        public HudAndPacingSettings HudAndPacing { get; set; } = new HudAndPacingSettings();
        public SpaceCombatSettings SpaceCombat { get; set; } = new SpaceCombatSettings();
        public WaveConcurrencySettings WaveConcurrency { get; set; } = new WaveConcurrencySettings();
        public DiagnosticsSettings Diagnostics { get; set; } = new DiagnosticsSettings();

        public Dictionary<string, UnitTacticalProfile> UnitProfiles { get; set; } = new Dictionary<string, UnitTacticalProfile>();

        private static readonly JsonSerializerSettings SerializerSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore,
            ObjectCreationHandling = ObjectCreationHandling.Reuse,
            Converters = { new StringEnumConverter() }
        };

        /// <summary>
        /// Party-Only Persistence Guard (Anti-Bloat): ONLY persists Lord Captain, recruited companions,
        /// custom mercenaries, and persistent companion familiars. Rejects transient enemies, NPCs, and temporary summons.
        /// </summary>
        public bool TryUpsertUnitProfile(UnitTacticalProfile profile, bool isPersistentPartyOrFamiliar)
        {
            if (!isPersistentPartyOrFamiliar || profile == null || string.IsNullOrEmpty(profile.UnitKey))
            {
                return false;
            }

            UnitProfiles[profile.UnitKey] = profile;
            return true;
        }

        public void PruneNonPartyProfiles(HashSet<string> validPersistentPartyKeys)
        {
            var toRemove = new List<string>();
            foreach (string key in UnitProfiles.Keys)
            {
                if (key != "MAIN_CHARACTER" && !validPersistentPartyKeys.Contains(key))
                {
                    toRemove.Add(key);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                UnitProfiles.Remove(toRemove[i]);
            }
        }

        public static bool ApplyAbilityRule(UnitTacticalProfile? profile, string abilityGuid, bool targetIsBoss, ref float score)
        {
            if (profile == null || string.IsNullOrEmpty(abilityGuid))
            {
                return true;
            }

            AbilityRule rule = profile.GetAbilityRule(abilityGuid);
            switch (rule)
            {
                case AbilityRule.Blocked:
                    return false;
                case AbilityRule.BossesOnly:
                    return targetIsBoss;
                case AbilityRule.Prioritize:
                    score += 45f;
                    return true;
                default:
                    return true;
            }
        }

        public void ApplyPreset(SuitePreset preset)
        {
            switch (preset)
            {
                case SuitePreset.SkyrimSolo:
                    ActiveProfileName = "Skyrim Solo";
                    General.ControlMode = ControlMode.SoloProtagonist;
                    Exploration.SkyrimSoloExploration = true;
                    Exploration.AllowBeltMedkits = true;
                    WaveConcurrency.WaveMode = WaveMode.ModeA_Opportunistic;
                    CombatGlobal.OfficerExtraTurnPriority = OfficerExtraTurnPriority.LordCaptainFirst;
                    break;

                case SuitePreset.FullAutoBattler:
                    ActiveProfileName = "Full Auto-Battler";
                    General.ControlMode = ControlMode.FullAutoBattler;
                    CombatGlobal.OfficerExtraTurnPriority = OfficerExtraTurnPriority.SmartAuto;
                    Exploration.AllowLordCaptainAutoConsumables = true;
                    break;

                case SuitePreset.TurboPseudoRTwP:
                    ActiveProfileName = "Turbo Pseudo-RTwP";
                    WaveConcurrency.WaveMode = WaveMode.ModeB_LordCaptainThenSquad;
                    WaveConcurrency.EnableEnemySwarmConcurrency = true;
                    WaveConcurrency.SuppressCameraSnapMidWave = true;
                    HudAndPacing.EnableAiTurnSpeedup = true;
                    HudAndPacing.AiTurnAnimationSpeedMultiplier = 2.5f;
                    HudAndPacing.SuppressCameraSnapDuringAiTurns = true;
                    break;

                case SuitePreset.ConservativeHardcore:
                    ActiveProfileName = "Conservative Hardcore";
                    WaveConcurrency.WaveMode = WaveMode.Off;
                    WaveConcurrency.EnableEnemySwarmConcurrency = false;
                    Exploration.OutOfCombatHealThresholdPercent = 85;
                    Exploration.ReserveMedkitsPerUnit = 2;
                    Dlc.MaxVeilDegradationThreshold = 10;
                    Dlc.AllowUnsanctionedPerilsRisk = false;
                    Dlc.SelfDamageMinHpFloorPercent = 50;
                    CombatGlobal.HeroicActMinEnemiesAlive = 5;
                    CombatGlobal.HeroicActAlwaysOnBoss = true;
                    CombatGlobal.AllowDesperateMeasures = false;
                    break;
            }
        }

        public SuiteSettings Clone(string newProfileName)
        {
            SuiteSettings copy = FromJson(ToJson());
            copy.ActiveProfileName = newProfileName;
            return copy;
        }

        public string ToJson() => JsonConvert.SerializeObject(this, SerializerSettings);

        public static SuiteSettings FromJson(string? json)
        {
            var settings = new SuiteSettings();
            if (!string.IsNullOrWhiteSpace(json))
            {
                JsonConvert.PopulateObject(json!, settings, SerializerSettings);
            }

            // Ensure no sub-config or dictionary is ever null after partial/older JSON migration
            settings.General ??= new GeneralSettings();
            settings.Exploration ??= new ExplorationSettings();
            settings.CombatGlobal ??= new CombatGlobalSettings();
            settings.Dlc ??= new DlcSettings();
            settings.HudAndPacing ??= new HudAndPacingSettings();
            settings.SpaceCombat ??= new SpaceCombatSettings();
            settings.WaveConcurrency ??= new WaveConcurrencySettings();
            settings.Diagnostics ??= new DiagnosticsSettings();
            settings.UnitProfiles ??= new Dictionary<string, UnitTacticalProfile>();
            settings.SchemaVersion = CurrentSchemaVersion;
            return settings;
        }
    }
}
