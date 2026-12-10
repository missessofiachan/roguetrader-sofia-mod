using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.TurnBased;
using Kingmaker.EntitySystem.Entities;

namespace SofiasAISuite.Concurrency
{
    /// <summary>
    /// Mode B (Side-Based Squad Waves) initiative grouping patch.
    /// Zero overhead when WaveMode is Off or ModeA_Opportunistic, or during Space Combat.
    /// </summary>
    [HarmonyPatch(typeof(TurnOrderQueue), nameof(TurnOrderQueue.UnitsOrder), MethodType.Getter)]
    internal static class InitiativeWavePatch
    {
        [HarmonyPostfix]
        private static void Postfix(ref IEnumerable<MechanicEntity> __result)
        {
            try
            {
                if (!Main.IsEnabled || Main.Settings == null)
                {
                    return;
                }

                WaveMode mode = Main.Settings.ActiveWaveMode;
                if (mode != WaveMode.ModeB_SideBasedAllParty && mode != WaveMode.ModeB_LordCaptainThenSquad)
                {
                    return;
                }

                if (Game.Instance?.TurnController == null || Game.Instance.TurnController.IsSpaceCombat)
                {
                    return;
                }

                List<MechanicEntity> original = __result.ToList();
                if (original.Count <= 1)
                {
                    return;
                }

                var playerBlock = new List<MechanicEntity>();
                var enemyBlock = new List<MechanicEntity>();

                for (int i = 0; i < original.Count; i++)
                {
                    MechanicEntity entity = original[i];
                    if (entity == null)
                    {
                        continue;
                    }

                    if (entity.IsInPlayerParty)
                    {
                        playerBlock.Add(entity);
                    }
                    else
                    {
                        enemyBlock.Add(entity);
                    }
                }

                if (playerBlock.Count == 0 || enemyBlock.Count == 0)
                {
                    return;
                }

                // Determine which side acts first using rolled initiative (highest or average)
                bool playerFirst = ShouldPlayerSideGoFirst(playerBlock, enemyBlock);

                // In ModeB_LordCaptainThenSquad, place the Lord Captain first in the player block
                if (mode == WaveMode.ModeB_LordCaptainThenSquad)
                {
                    int mcIdx = playerBlock.FindIndex(u => u is BaseUnitEntity b && b.IsMainCharacter);
                    if (mcIdx > 0)
                    {
                        MechanicEntity mc = playerBlock[mcIdx];
                        playerBlock.RemoveAt(mcIdx);
                        playerBlock.Insert(0, mc);
                    }
                }

                var reordered = new List<MechanicEntity>(original.Count);
                if (playerFirst)
                {
                    reordered.AddRange(playerBlock);
                    reordered.AddRange(enemyBlock);
                }
                else
                {
                    reordered.AddRange(enemyBlock);
                    reordered.AddRange(playerBlock);
                }

                __result = reordered;
            }
            catch (Exception ex)
            {
                Main.Error("InitiativeWavePatch.Postfix()", ex);
            }
        }

        private static bool ShouldPlayerSideGoFirst(List<MechanicEntity> playerBlock, List<MechanicEntity> enemyBlock)
        {
            if (Main.Settings.UseAverageInitiativeForSideOrder)
            {
                double playerAvg = playerBlock.Average(u => (double)(u.Initiative?.TurnOrderPriority ?? 0f));
                double enemyAvg = enemyBlock.Average(u => (double)(u.Initiative?.TurnOrderPriority ?? 0f));
                return playerAvg >= enemyAvg;
            }

            double playerMax = playerBlock.Max(u => u.Initiative?.TurnOrderPriority ?? 0.0);
            double enemyMax = enemyBlock.Max(u => u.Initiative?.TurnOrderPriority ?? 0.0);
            return playerMax >= enemyMax;
        }
    }
}
