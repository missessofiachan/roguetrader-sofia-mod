using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class DefaultQoLSettingsTests
    {
        [Fact]
        public void CriticalPauseFiresOnceUntilHealthRecoversOrCombatEnds()
        {
            var guard = new CriticalHealthPauseGuard();
            Assert.False(guard.ShouldPause(true, true, false, true, 26, 25));
            Assert.True(guard.ShouldPause(true, true, false, true, 25, 25));
            Assert.False(guard.ShouldPause(true, true, true, true, 22, 25));
            Assert.False(guard.ShouldPause(true, true, false, true, 22, 25));
            Assert.False(guard.ShouldPause(true, true, false, true, 26, 25));
            Assert.True(guard.ShouldPause(true, true, false, true, 22, 25));
            Assert.False(guard.ShouldPause(true, false, false, true, 22, 25));
            Assert.True(guard.ShouldPause(true, true, false, true, 22, 25));
        }

        [Fact]
        public void CriticalPauseHonorsDisabledAndAlreadyPausedStates()
        {
            var guard = new CriticalHealthPauseGuard();
            Assert.False(guard.ShouldPause(false, true, false, true, 22, 25));
            Assert.False(guard.ShouldPause(true, true, true, true, 22, 25));
            Assert.True(guard.ShouldPause(true, true, false, true, 22, 25));
        }

        [Fact]
        public void CreateDefault_EnablesAllSafeQoLFeaturesOutOfTheBox()
        {
            SuiteSettings s = SuiteSettings.CreateDefault();

            Assert.Equal("Default QoL", s.ActiveProfileName);

            // Control & Safety
            Assert.True(s.General.GlobalAiEnabled);
            Assert.Equal(ControlMode.SoloProtagonist, s.General.ControlMode);
            Assert.Equal(15, s.General.MaxActionsPerTurn);
            Assert.Equal(8.0f, s.General.TurnWatchdogSeconds);
            Assert.True(s.General.AutoPauseOnLordCaptainCritical);
            Assert.Equal(25, s.General.LordCaptainCriticalPausePercent);

            // Skyrim Exploration & Triage
            Assert.True(s.Exploration.SkyrimSoloExploration);
            Assert.True(s.Exploration.RespectManualPortraitClick);
            Assert.True(s.Exploration.AutoReselectLordCaptainAfterCombat);
            Assert.True(s.Exploration.PostCombatAutoReload);
            Assert.True(s.Exploration.OutOfCombatSpottedTrapAvoidance);
            Assert.True(s.Exploration.EnableOutOfCombatTriage);
            Assert.Equal(1.5f, s.Exploration.OutOfCombatTriageDelaySeconds);
            Assert.Equal(75, s.Exploration.OutOfCombatHealThresholdPercent);
            Assert.True(s.Exploration.OutOfCombatAutoRemoveInjuries);
            Assert.True(s.Exploration.PreferFreeHealingBeforeMedkits);
            Assert.Equal(1, s.Exploration.ReserveMedkitsPerUnit);
            Assert.Equal(35, s.Exploration.EmergencyMedkitBypassPercent);

            // Belt Medkits & Deployables ON
            Assert.True(s.Exploration.AllowBeltMedkits);
            Assert.True(s.Exploration.AllowBeltDeployables);

            // Combat Brain & DLC Safeguards
            Assert.Equal(OfficerExtraTurnPriority.LordCaptainFirst, s.CombatGlobal.OfficerExtraTurnPriority);
            Assert.True(s.CombatGlobal.AllowHeroicActs);
            Assert.Equal(3, s.CombatGlobal.HeroicActMinEnemiesAlive);
            Assert.True(s.CombatGlobal.HeroicActAlwaysOnBoss);
            Assert.Equal(15, s.Dlc.MaxVeilDegradationThreshold);
            Assert.True(s.Dlc.EnforcePsychicTrailBeforeFlare);
            Assert.Equal(35, s.Dlc.SelfDamageMinHpFloorPercent);
            Assert.True(s.Dlc.FamiliarsInheritOwnerAiToggle);
            Assert.True(s.Dlc.PrioritizeFamiliarProtocols);
            Assert.True(s.Dlc.AutoUseCyberneticAugmentAbilities);
            Assert.True(s.Dlc.StrictLargeUnitFootprintSafety);
            Assert.True(s.SpaceCombat.StrictTorpedoEscortSafety);

            // HUD, Pacing & Vanilla-Safe Waves
            Assert.True(s.HudAndPacing.ShowCombatOverlayHud);
            Assert.True(s.HudAndPacing.RememberHudCollapseState);
            Assert.True(s.HudAndPacing.ShowLiveThoughtTicker);
            Assert.True(s.HudAndPacing.EnableAiTurnSpeedup);
            Assert.Equal(1.75f, s.HudAndPacing.AiTurnAnimationSpeedMultiplier);
            Assert.Equal(100, s.HudAndPacing.InterTurnDelayMs);
            Assert.True(s.HudAndPacing.SuppressCameraSnapDuringAiTurns);
            Assert.Equal(WaveMode.ModeA_Opportunistic, s.WaveConcurrency.WaveMode);
            Assert.True(s.WaveConcurrency.ExcludeBossesFromEnemySwarms);
        }

        [Fact]
        public void CreateDefault_KeepsRiskyOrBalanceAlteringOptInsStrictlyOff()
        {
            SuiteSettings s = SuiteSettings.CreateDefault();
            var defaultProfile = new UnitTacticalProfile();

            Assert.False(s.Diagnostics.VerboseLogging);
            Assert.False(s.Exploration.AllowBeltStimms);
            Assert.False(s.Exploration.AllowBeltGrenades);
            Assert.False(s.Exploration.AllowLordCaptainAutoConsumables);
            Assert.False(s.CombatGlobal.AllowDesperateMeasures);
            Assert.False(s.Dlc.AllowUnsanctionedPerilsRisk);
            Assert.False(s.HudAndPacing.ApplySpeedupToEnemyTurns);
            Assert.False(s.WaveConcurrency.EnableEnemySwarmConcurrency);
            Assert.False(s.SpaceCombat.EnableSpaceCombatAI);
            Assert.Equal(0, defaultProfile.MaxAlliesInAoE);
        }
    }
}
