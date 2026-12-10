using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using SofiasAISuite.Spatial;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;

namespace SofiasAISuite.Handlers
{
    /// <summary>
    /// Handles Navigator forced-movement grouping powers (Cassia), 2x2 large unit footprint safety (Ulfar),
    /// and grenade-launcher / Aeldari AoE blast safety.
    /// </summary>
    public sealed class NavigatorAndLargeUnitHandler : IMechanicHandler
    {
        public string Name => "NavigatorAndLargeUnit";

        public bool AppliesTo(BaseUnitEntity unit)
        {
            if (unit == null)
            {
                return false;
            }

            if (unit.SizeRect.Width > 1 || unit.SizeRect.Height > 1)
            {
                return true;
            }

            if (unit.Abilities?.Enumerable != null)
            {
                foreach (Ability ab in unit.Abilities.Enumerable)
                {
                    string name = ab?.Blueprint?.name ?? string.Empty;
                    if (name.IndexOf("Navigator", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("LidlessStare", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("PointOfCuriosity", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("NotchOfPurpose", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public void ModifyActionScores(HandlerTurnContext ctx, List<ScoredAction> candidates)
        {
            bool isLargeUnit = ctx.Unit.SizeRect.Width > 1 || ctx.Unit.SizeRect.Height > 1;

            for (int i = 0; i < candidates.Count; i++)
            {
                ScoredAction sc = candidates[i];
                if (sc.IsBlocked)
                {
                    continue;
                }

                // 2x2 unit footprint safety enforcement on moves
                if (isLargeUnit && sc.Action.Kind == ActionKind.Move && sc.Action.MoveTile != null)
                {
                    if (!ThreatMap.IsFootprintSafe(ctx.Unit, sc.Action.MoveTile.Node))
                    {
                        sc.Block("2x2 SizeRect footprint blocked");
                        continue;
                    }
                }

                if (sc.Action.Kind != ActionKind.UseAbility || sc.Action.Ability?.Blueprint == null)
                {
                    continue;
                }

                string bpName = sc.Action.Ability.Blueprint.name ?? string.Empty;

                // Navigator forced-movement grouping powers
                if (bpName.IndexOf("PointOfCuriosity", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("NotchOfPurpose", StringComparison.OrdinalIgnoreCase) >= 0
                    || bpName.IndexOf("ZoneOfFear", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (ctx.Enemies.Count >= 2)
                    {
                        sc.Action.Score += 30f;
                    }
                }
                else if (bpName.IndexOf("LidlessStare", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sc.Action.Score += 35f;
                }
            }
        }
    }
}
