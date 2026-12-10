using System.Collections.Generic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase6_SettingsAndProfilesTests
    {
        [Fact]
        public void SuiteSettings_JsonRoundTrip_PreservesAll8SubConfigsAndAbilityRules()
        {
            var original = new SuiteSettings
            {
                ActiveProfileName = "Custom Tactical"
            };
            original.General.ControlMode = ControlMode.CustomPerUnit;
            original.General.TogglePauseHotkey = "F6";
            original.Exploration.ReserveMedkitsPerUnit = 2;
            original.CombatGlobal.KillBonusWeight = 2.25f;
            original.CombatGlobal.PartySynergyStrength = 1.7f;
            original.CombatGlobal.SynergyMicroOrderingInWaves = false;
            original.Dlc.MaxVeilDegradationThreshold = 12;
            original.HudAndPacing.AiTurnAnimationSpeedMultiplier = 3.0f;
            original.SpaceCombat.EnableSpaceCombatAI = true;
            original.SpaceCombat.SpaceTacticalStance = SpaceStance.BroadsideBrawler;
            original.WaveConcurrency.WaveMode = WaveMode.ModeB_LordCaptainThenSquad;
            original.Diagnostics.LogWaves = false;
            original.Diagnostics.LogMissedOpportunities = true;

            var profile = new UnitTacticalProfile
            {
                UnitKey = "argenta-1",
                DisplayName = "Argenta",
                RolePreset = CombatRole.RangedBurst,
                MaxAlliesInAoE = 0
            };
            profile.AbilityRules["guid-grenade"] = AbilityRule.Blocked;
            profile.AbilityRules["guid-burst"] = AbilityRule.Prioritize;
            original.TryUpsertUnitProfile(profile, isPersistentPartyOrFamiliar: true);

            string json = original.ToJson();
            SuiteSettings restored = SuiteSettings.FromJson(json);

            Assert.Equal("Custom Tactical", restored.ActiveProfileName);
            Assert.Equal(ControlMode.CustomPerUnit, restored.General.ControlMode);
            Assert.Equal("F6", restored.General.TogglePauseHotkey);
            Assert.Equal(2, restored.Exploration.ReserveMedkitsPerUnit);
            Assert.Equal(2.25f, restored.CombatGlobal.KillBonusWeight);
            Assert.Equal(1.7f, restored.CombatGlobal.PartySynergyStrength);
            Assert.False(restored.CombatGlobal.SynergyMicroOrderingInWaves);
            Assert.Equal(12, restored.Dlc.MaxVeilDegradationThreshold);
            Assert.Equal(3.0f, restored.HudAndPacing.AiTurnAnimationSpeedMultiplier);
            Assert.True(restored.SpaceCombat.EnableSpaceCombatAI);
            Assert.Equal(SpaceStance.BroadsideBrawler, restored.SpaceCombat.SpaceTacticalStance);
            Assert.Equal(WaveMode.ModeB_LordCaptainThenSquad, restored.WaveConcurrency.WaveMode);
            Assert.False(restored.Diagnostics.LogWaves);
            Assert.True(restored.Diagnostics.LogMissedOpportunities);

            Assert.True(restored.UnitProfiles.ContainsKey("argenta-1"));
            Assert.Equal(AbilityRule.Blocked, restored.UnitProfiles["argenta-1"].GetAbilityRule("guid-grenade"));
            Assert.Equal(AbilityRule.Prioritize, restored.UnitProfiles["argenta-1"].GetAbilityRule("guid-burst"));
        }

        [Fact]
        public void SuiteSettings_PartialOrOlderJson_FillsMissingFieldsWithSafeDefaults()
        {
            string olderPartialJson = "{\"SchemaVersion\":0,\"General\":{\"MaxActionsPerTurn\":22}}";
            SuiteSettings migrated = SuiteSettings.FromJson(olderPartialJson);

            Assert.Equal(SuiteSettings.CurrentSchemaVersion, migrated.SchemaVersion);
            Assert.Equal(22, migrated.General.MaxActionsPerTurn);
            Assert.NotNull(migrated.Exploration);
            Assert.NotNull(migrated.SpaceCombat);
            Assert.NotNull(migrated.WaveConcurrency);
            Assert.NotNull(migrated.UnitProfiles);
            Assert.Equal(15, migrated.Dlc.MaxVeilDegradationThreshold);
            Assert.Equal(14.0f, migrated.WaveConcurrency.WaveWatchdogSeconds);
            Assert.Equal(1.25f, migrated.CombatGlobal.PartySynergyStrength);
            Assert.True(migrated.CombatGlobal.SynergyMicroOrderingInWaves);
            Assert.False(migrated.Diagnostics.LogMissedOpportunities);
        }

        [Fact]
        public void BuiltInPresets_ConfigureExactExpectedFlags()
        {
            var s = new SuiteSettings();

            s.ApplyPreset(SuitePreset.SkyrimSolo);
            Assert.Equal(ControlMode.SoloProtagonist, s.General.ControlMode);
            Assert.True(s.Exploration.SkyrimSoloExploration);
            Assert.Equal(WaveMode.ModeA_Opportunistic, s.WaveConcurrency.WaveMode);

            s.ApplyPreset(SuitePreset.FullAutoBattler);
            Assert.Equal(ControlMode.FullAutoBattler, s.General.ControlMode);
            Assert.True(s.Exploration.AllowLordCaptainAutoConsumables);

            s.ApplyPreset(SuitePreset.TurboPseudoRTwP);
            Assert.Equal(WaveMode.ModeB_LordCaptainThenSquad, s.WaveConcurrency.WaveMode);
            Assert.True(s.WaveConcurrency.EnableEnemySwarmConcurrency);
            Assert.Equal(2.5f, s.HudAndPacing.AiTurnAnimationSpeedMultiplier);

            s.ApplyPreset(SuitePreset.ConservativeHardcore);
            Assert.Equal(WaveMode.Off, s.WaveConcurrency.WaveMode);
            Assert.Equal(10, s.Dlc.MaxVeilDegradationThreshold);
            Assert.Equal(50, s.Dlc.SelfDamageMinHpFloorPercent);
        }

        [Fact]
        public void PartyOnlyPersistenceGuard_RejectsTransientEnemiesNpcsAndTempSummons()
        {
            var settings = new SuiteSettings();
            var enemyProfile = new UnitTacticalProfile { UnitKey = "enemy-cultist-99", DisplayName = "Cultist" };
            var companionProfile = new UnitTacticalProfile { UnitKey = "abelard-1", DisplayName = "Abelard" };

            Assert.False(settings.TryUpsertUnitProfile(enemyProfile, isPersistentPartyOrFamiliar: false));
            Assert.True(settings.TryUpsertUnitProfile(companionProfile, isPersistentPartyOrFamiliar: true));
            Assert.Single(settings.UnitProfiles);
            Assert.True(settings.UnitProfiles.ContainsKey("abelard-1"));
        }

        [Fact]
        public void PerUnitAbilityRules_ExcludeBlocked_GateBossesOnly_AndBoostPrioritize()
        {
            var profile = new UnitTacticalProfile { UnitKey = "u1" };
            profile.AbilityRules["ab-blocked"] = AbilityRule.Blocked;
            profile.AbilityRules["ab-boss"] = AbilityRule.BossesOnly;
            profile.AbilityRules["ab-prio"] = AbilityRule.Prioritize;

            float score1 = 50f;
            Assert.False(SuiteSettings.ApplyAbilityRule(profile, "ab-blocked", targetIsBoss: true, ref score1));

            float score2 = 50f;
            Assert.False(SuiteSettings.ApplyAbilityRule(profile, "ab-boss", targetIsBoss: false, ref score2));
            Assert.True(SuiteSettings.ApplyAbilityRule(profile, "ab-boss", targetIsBoss: true, ref score2));

            float score3 = 50f;
            Assert.True(SuiteSettings.ApplyAbilityRule(profile, "ab-prio", targetIsBoss: false, ref score3));
            Assert.True(score3 > 50f);
        }
    }
}
