using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase6_SettingsAndHudStateTests
    {
        [Fact]
        public void Settings_XmlRoundTrip_PreservesOverridesRolesAndHudCoordinates()
        {
            var original = new CoreSettings
            {
                ActiveControlMode = ControlMode.CustomPerUnit,
                HudPosX = 142.5f,
                HudPosY = 230.0f,
                ActiveWaveMode = WaveMode.ModeB_LordCaptainThenSquad,
                EnableSpaceCombatAI = true,
                SpaceStance = SpaceStance.BroadsideBrawler
            };
            original.PerUnitOverrides.Add(new UnitOverrideRecord
            {
                UnitKey = "MAIN_CHARACTER",
                DisplayName = "Lord Captain",
                AiEnabled = true,
                RoleOverride = CombatRole.MeleeTank,
                AllowBeltConsumables = false
            });

            string xml = original.SerializeToXml();
            CoreSettings restored = CoreSettings.DeserializeFromXml(xml);

            Assert.Equal(ControlMode.CustomPerUnit, restored.ActiveControlMode);
            Assert.Equal(142.5f, restored.HudPosX);
            Assert.Equal(230.0f, restored.HudPosY);
            Assert.Equal(WaveMode.ModeB_LordCaptainThenSquad, restored.ActiveWaveMode);
            Assert.True(restored.EnableSpaceCombatAI);
            Assert.Equal(SpaceStance.BroadsideBrawler, restored.SpaceStance);
            Assert.Single(restored.PerUnitOverrides);
            Assert.Equal(CombatRole.MeleeTank, restored.GetUnitRole("MAIN_CHARACTER"));
            Assert.False(restored.PerUnitOverrides[0].AllowBeltConsumables);
        }

        [Fact]
        public void HudStateController_HidesOnCutsceneLoadingDialogue_SwitchesGroundVsVoidship()
        {
            var settings = new CoreSettings { ShowCombatOverlayHUD = true };

            Assert.Equal(HudDisplayMode.GroundBar, HudStateController.GetDisplayMode(settings, true, true, false, false, false, false));
            Assert.Equal(HudDisplayMode.VoidshipBar, HudStateController.GetDisplayMode(settings, true, true, true, false, false, false));
            Assert.Equal(HudDisplayMode.Hidden, HudStateController.GetDisplayMode(settings, true, true, false, inCutscene: true, false, false));
            Assert.Equal(HudDisplayMode.Hidden, HudStateController.GetDisplayMode(settings, true, true, false, false, inLoadingScreen: true, false));
            Assert.Equal(HudDisplayMode.Hidden, HudStateController.GetDisplayMode(settings, true, true, false, false, false, inDialogue: true));
        }
    }
}
