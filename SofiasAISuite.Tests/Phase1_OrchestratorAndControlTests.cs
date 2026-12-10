using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Tests.Builders;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase1_OrchestratorAndControlTests
    {
        [Fact]
        public void SoloProtagonist_EnablesCompanionsAndFamiliars_ExcludesMainCharacter()
        {
            var settings = new CoreSettings { ActiveControlMode = ControlMode.SoloProtagonist };
            var mc = UnitBuilder.CreateLordCaptain();
            var argenta = UnitBuilder.CreateCompanion("argenta", "Argenta");
            var familiar = UnitBuilder.CreateCompanion("glaito", "Glaito");
            familiar.IsPet = true;

            Assert.False(ControlEvaluator.ShouldAiControl(mc, settings, isPaused: false, isSpaceCombat: false));
            Assert.True(ControlEvaluator.ShouldAiControl(argenta, settings, isPaused: false, isSpaceCombat: false));
            Assert.True(ControlEvaluator.ShouldAiControl(familiar, settings, isPaused: false, isSpaceCombat: false));
        }

        [Fact]
        public void FullAutoBattler_EnablesMainCharacterAndAllCompanions()
        {
            var settings = new CoreSettings { ActiveControlMode = ControlMode.FullAutoBattler };
            var mc = UnitBuilder.CreateLordCaptain();
            var abelard = UnitBuilder.CreateCompanion("abelard", "Abelard");

            Assert.True(ControlEvaluator.ShouldAiControl(mc, settings, isPaused: false, isSpaceCombat: false));
            Assert.True(ControlEvaluator.ShouldAiControl(abelard, settings, isPaused: false, isSpaceCombat: false));
        }

        [Fact]
        public void CustomPerUnit_HonorsPerUnitOverridesIncludingLordCaptain()
        {
            var settings = new CoreSettings { ActiveControlMode = ControlMode.CustomPerUnit };
            settings.PerUnitOverrides.Add(new UnitOverrideRecord { UnitKey = "MAIN_CHARACTER", AiEnabled = true });
            settings.PerUnitOverrides.Add(new UnitOverrideRecord { UnitKey = "merc-1", AiEnabled = false });

            var mc = UnitBuilder.CreateLordCaptain();
            var merc = UnitBuilder.CreateCompanion("merc-1", "Custom Merc");

            Assert.True(ControlEvaluator.ShouldAiControl(mc, settings, isPaused: false, isSpaceCombat: false));
            Assert.False(ControlEvaluator.ShouldAiControl(merc, settings, isPaused: false, isSpaceCombat: false));
        }

        [Fact]
        public void GlobalPause_HaltsAllModes_AndSpaceCombatGuardBlocksGroundAI()
        {
            var settings = new CoreSettings { ActiveControlMode = ControlMode.FullAutoBattler };
            var mc = UnitBuilder.CreateLordCaptain();

            Assert.False(ControlEvaluator.ShouldAiControl(mc, settings, isPaused: true, isSpaceCombat: false));
            Assert.False(ControlEvaluator.ShouldAiControl(mc, settings, isPaused: false, isSpaceCombat: true));
        }

        [Fact]
        public void Watchdog_ActionCap_AndAntiLoopDeduplication_EnforceCleanTermination()
        {
            var clock = new FakeTimeProvider { NowSeconds = 100f };
            var guard = new TurnWatchdogAndGuard(clock, timeoutSeconds: 8.0f, maxActions: 3);

            Assert.True(guard.TryRecordAction("u1", "ab1", "t1"));
            Assert.False(guard.TryRecordAction("u1", "ab1", "t1")); // duplicate rejected
            Assert.True(guard.TryRecordAction("u1", "ab2", "t1"));
            Assert.True(guard.TryRecordAction("u1", "ab3", "t1"));
            Assert.True(guard.IsActionCapReached);
            Assert.False(guard.TryRecordAction("u1", "ab4", "t1")); // cap enforced

            clock.Advance(8.5f);
            Assert.True(guard.IsTimedOut);
        }
    }
}
