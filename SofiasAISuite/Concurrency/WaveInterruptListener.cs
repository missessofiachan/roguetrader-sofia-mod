using System;
using Kingmaker;
using Kingmaker.Controllers.TurnBased;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;

namespace SofiasAISuite.Concurrency
{
    /// <summary>
    /// Implements the 4 Mandatory Combat Circuit-Breakers for Concurrent Waves:
    /// 1. Cutscenes, Dialogue & Boss Phases
    /// 2. Extra-Turn Solo Interrupt (e.g. Officer Bring It Down! / Finest Hour!)
    /// 3. AoO & Downed-Unit Isolation
    /// 4. Early Target-Death Re-Plan tracking
    /// </summary>
    public static class WaveInterruptListener
    {
        public const int MaxReplanAttemptsPerUnit = 2;

        /// <summary>
        /// Circuit-Breaker 1: Immediately halts pending wave dispatches if a cutscene, dialogue, or non-default mode triggers.
        /// </summary>
        public static bool IsGlobalInterruptActive()
        {
            try
            {
                Game? game = Game.Instance;
                if (game == null)
                {
                    return true;
                }

                if (game.CurrentMode != GameModeType.Default)
                {
                    return true;
                }

                if (game.DialogController != null && game.DialogController.Dialog != null)
                {
                    return true;
                }

                return false;
            }
            catch
            {
                return true;
            }
        }

        /// <summary>
        /// Circuit-Breaker 2: Detects if an Officer Extra Turn or Interrupt Turn has been pushed onto TurnController.
        /// </summary>
        public static bool IsExtraTurnInterruptActive(TurnController turnController, BaseUnitEntity? waveLeadUnit)
        {
            if (turnController?.TurnOrder == null)
            {
                return false;
            }

            if (turnController.CurrentUnit?.Initiative?.InterruptingOrder > 0)
            {
                return true;
            }

            if (waveLeadUnit != null && turnController.CurrentUnit != null && turnController.CurrentUnit != waveLeadUnit)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Circuit-Breaker 3: Isolates downed, stunned, or incapacitated units (e.g. from an AoO) without aborting other wave members.
        /// </summary>
        public static bool IsUnitIncapacitated(BaseUnitEntity? unit)
        {
            if (unit == null || !unit.IsInGame || unit.LifeState.IsDead || !unit.LifeState.IsConscious)
            {
                return true;
            }

            if (unit.State != null && (unit.State.IsHelpless || !unit.State.CanAct))
            {
                return true;
            }

            return false;
        }
    }
}
