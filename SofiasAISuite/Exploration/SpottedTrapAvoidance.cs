using System;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;

namespace SofiasAISuite.Exploration
{
    /// <summary>
    /// Prevents out-of-combat triage or follower movement from walking through active environmental hazards
    /// or spotted trap areas.
    /// </summary>
    public static class SpottedTrapAvoidance
    {
        public static bool IsPathSafeFromHazards(BaseUnitEntity mover, BaseUnitEntity target)
        {
            if (Main.SuiteSettings == null || !Main.SuiteSettings.Exploration.OutOfCombatSpottedTrapAvoidance)
            {
                return true;
            }

            if (mover == null || target == null || Game.Instance?.State?.AreaEffects == null)
            {
                return true;
            }

            try
            {
                Vector3 a = mover.Position;
                Vector3 b = target.Position;
                const int samples = 5;

                foreach (AreaEffectEntity effect in Game.Instance.State.AreaEffects)
                {
                    if (effect == null || !effect.IsInGame) continue;

                    for (int s = 1; s <= samples; s++)
                    {
                        Vector3 pt = Vector3.Lerp(a, b, s / (float)samples);
                        if (effect.Contains(pt))
                        {
                            return false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Main.Error("SpottedTrapAvoidance.IsPathSafeFromHazards()", ex);
            }

            return true;
        }
    }
}
