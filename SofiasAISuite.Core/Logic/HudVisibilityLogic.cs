using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Logic
{
    public static class HudStateController
    {
        public static HudDisplayMode GetDisplayMode(
            CoreSettings settings,
            bool modEnabled,
            bool inTurnBasedCombat,
            bool isSpaceCombat,
            bool inCutscene,
            bool inLoadingScreen,
            bool inDialogue)
        {
            if (!modEnabled || !settings.ShowCombatOverlayHUD || !inTurnBasedCombat || inCutscene || inLoadingScreen || inDialogue)
            {
                return HudDisplayMode.Hidden;
            }

            return isSpaceCombat ? HudDisplayMode.VoidshipBar : HudDisplayMode.GroundBar;
        }
    }
}
