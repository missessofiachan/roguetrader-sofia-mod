using System;
using System.Collections.Generic;
using SofiasAISuite.Handlers;
using SofiasAISuite.Spatial;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.Utility;

namespace SofiasAISuite.Brain
{
    public sealed class TurnPlanContext
    {
        public HashSet<string> UsedAbilityGuids { get; } = new HashSet<string>();
        public HashSet<string> FailedActionKeys { get; } = new HashSet<string>();
        public bool HasMovedForPositioning { get; set; }
        public bool HasRetreatedPostAttack { get; set; }
        public bool HasSwappedWeapon { get; set; }
        public bool HasAttackedThisTurn { get; set; }
    }

    public static class PhasedTurnPlanner
    {
        public static PlannedAction PlanNextAction(BaseUnitEntity unit, TurnPlanContext ctx)
        {
            try
            {
                CombatRole role = RoleDetector.DetectRole(unit);
                List<BaseUnitEntity> enemies = ThreatMap.GetLivingEnemies(unit);
                if (enemies.Count == 0)
                {
                    return PlannedAction.End("No living enemies remaining");
                }

                List<BaseUnitEntity> allies = Game.Instance?.Player?.PartyAndPets ?? new List<BaseUnitEntity> { unit };
                ThreatMap threatMap = ThreatMap.Build(unit);
                threatMap.LogTopCandidates(3);
                var handlerCtx = new HandlerTurnContext(unit, role, enemies, allies, threatMap, ctx);

                // STAGE 1: Survival & Emergency Triage
                PlannedAction? survival = ApplyHandlers(handlerCtx, UtilityScorer.ScoreBestSurvivalAction(unit, allies, ctx.UsedAbilityGuids));
                if (survival != null)
                {
                    return survival;
                }

                // If standing inside a damaging hazard AoE, move out immediately
                TileScore? currentTile = FindCurrentTile(threatMap);
                if (!ctx.HasMovedForPositioning && currentTile != null && currentTile.HazardPenalty < -10f && threatMap.BestTile != null && threatMap.BestTile != currentTile)
                {
                    PlannedAction? escape = ApplyHandlers(handlerCtx, new PlannedAction
                    {
                        Kind = ActionKind.Move,
                        MoveTile = threatMap.BestTile,
                        Score = 150f,
                        Stage = 1,
                        Reason = "Stage1 Escaping damaging hazard AoE"
                    });
                    if (escape != null)
                    {
                        ctx.HasMovedForPositioning = true;
                        return escape;
                    }
                }

                // STAGE 2: Pre-Offense Setup & Buffs (before attacking)
                if (!ctx.HasAttackedThisTurn)
                {
                    PlannedAction? setup = ApplyHandlers(handlerCtx, UtilityScorer.ScoreBestPreOffenseSetup(unit, role, enemies, allies, ctx.UsedAbilityGuids));
                    if (setup != null)
                    {
                        return setup;
                    }

                    if (!SofiasAISuite.Concurrency.WaveOrchestrator.IsWaveActive
                        && Main.SuiteSettings.CombatGlobal.PartySynergyStrength > 0f)
                    {
                        PlannedAction? delegation = UtilityScorer.ScoreExtraTurnDelegation(unit, allies, ctx.UsedAbilityGuids);
                        if (delegation != null && delegation.Score > 80f)
                        {
                            delegation = ApplyHandlers(handlerCtx, delegation);
                            if (delegation != null) return delegation;
                        }
                    }
                }

                // STAGE 3: Weapon Swap, Reload & Tactical Positioning
                if (!ctx.HasSwappedWeapon)
                {
                    WeaponSwapDecision swap = WeaponSetEvaluator.Evaluate(unit, role, enemies);
                    if (swap.ShouldSwap)
                    {
                        ctx.HasSwappedWeapon = true;
                        return new PlannedAction
                        {
                            Kind = ActionKind.SwapWeaponSet,
                            SwapSetIndex = swap.TargetSetIndex,
                            Score = 95f,
                            Stage = 3,
                            Reason = $"Stage3 {swap.Reason}"
                        };
                    }
                }

                // Reload if primary ranged weapon is empty
                ItemEntityWeapon? primary = unit.GetFirstWeapon();
                if (primary?.Blueprint != null && !primary.Blueprint.IsMelee && primary.Blueprint.WarhammerMaxAmmo > 0 && primary.CurrentAmmo <= 0)
                {
                    AbilityData? reload = UtilityScorer.FindReloadAbility(unit);
                    if (reload != null)
                    {
                        return new PlannedAction
                        {
                            Kind = ActionKind.UseAbility,
                            Ability = reload,
                            Target = new TargetWrapper(unit),
                            Score = 90f,
                            Stage = 3,
                            Reason = $"Stage3 Reload {primary.Name}"
                        };
                    }
                }

                // Check if we have an immediate offensive action available from current position
                PlannedAction? offense = ApplyHandlers(handlerCtx, UtilityScorer.ScoreBestOffensiveAction(unit, enemies, threatMap, ctx.UsedAbilityGuids));

                // If no offense is available yet (e.g. out of range / no LoS) and we haven't moved, move to best ThreatMap tile
                if (offense == null && !ctx.HasMovedForPositioning && threatMap.BestTile != null && threatMap.BestTile.MpCost > 0.1f)
                {
                    PlannedAction? posMove = ApplyHandlers(handlerCtx, new PlannedAction
                    {
                        Kind = ActionKind.Move,
                        MoveTile = threatMap.BestTile,
                        Score = 80f,
                        Stage = 3,
                        Reason = $"Stage3 Positioning to ThreatMap best tile (MP={threatMap.BestTile.MpCost:F1}, Score={threatMap.BestTile.TotalScore:F1})"
                    });
                    if (posMove != null)
                    {
                        ctx.HasMovedForPositioning = true;
                        return posMove;
                    }
                }

                // STAGE 4: Primary Offense, Heroic Acts & AoE
                if (offense != null && offense.Score > 0f)
                {
                    if (offense.Kind == ActionKind.UseAbility)
                    {
                        ctx.HasAttackedThisTurn = true;
                    }
                    else if (offense.Kind == ActionKind.Move)
                    {
                        ctx.HasMovedForPositioning = true;
                    }
                    return offense;
                }

                // STAGE 5: Extra-Turn Delegation (Officer Bring It Down / Finest Hour)
                PlannedAction? extraTurn = UtilityScorer.ScoreExtraTurnDelegation(unit, allies, ctx.UsedAbilityGuids);
                if (extraTurn != null)
                {
                    return extraTurn;
                }

                // STAGE 6: Post-Attack Cover Retreat (spend leftover MP to enter better cover or leave danger)
                float remainingMp = unit.CombatState?.ActionPointsBlue ?? 0f;
                if (!ctx.HasRetreatedPostAttack && remainingMp >= 1.5f && currentTile != null && threatMap.BestTile != null && threatMap.BestTile != currentTile)
                {
                    float improvement = threatMap.BestTile.TotalScore - currentTile.TotalScore;
                    if (improvement >= 12f)
                    {
                        PlannedAction? retreat = ApplyHandlers(handlerCtx, new PlannedAction
                        {
                            Kind = ActionKind.Move,
                            MoveTile = threatMap.BestTile,
                            Score = improvement,
                            Stage = 6,
                            Reason = $"Stage6 Post-Attack Cover Retreat (+{improvement:F1} tile score, MP={threatMap.BestTile.MpCost:F1})"
                        });
                        if (retreat != null)
                        {
                            ctx.HasRetreatedPostAttack = true;
                            return retreat;
                        }
                    }
                }

                return PlannedAction.End("No further profitable actions");
            }
            catch (Exception ex)
            {
                Main.Error($"PhasedTurnPlanner.PlanNextAction({unit.CharacterName})", ex);
                return PlannedAction.End("Exception fallback");
            }
        }

        private static PlannedAction? ApplyHandlers(HandlerTurnContext ctx, PlannedAction? candidate)
        {
            if (candidate == null)
            {
                return null;
            }

            if (candidate.Kind == ActionKind.UseAbility && candidate.Ability != null && candidate.Target != null)
            {
                string guid = candidate.Ability.Blueprint?.AssetGuid ?? candidate.Ability.Name;
                string key = $"{guid}::{candidate.Target.Entity?.UniqueId ?? "pt"}";
                if (ctx.PlanContext.FailedActionKeys.Contains(key))
                {
                    return null;
                }
            }

            var list = new List<ScoredAction> { new ScoredAction(candidate) };
            MechanicHandlerRegistry.ApplyAll(ctx, list);
            if (list[0].IsBlocked || list[0].Action.Score <= 0f)
            {
                Main.LogVerbose($"[Handlers] Blocked/dropped '{candidate.Reason}': {list[0].BlockReason}");
                return null;
            }

            return list[0].Action;
        }

        private static TileScore? FindCurrentTile(ThreatMap map)
        {
            for (int i = 0; i < map.Tiles.Count; i++)
            {
                if (map.Tiles[i].MpCost <= 0.01f)
                {
                    return map.Tiles[i];
                }
            }
            return null;
        }
    }
}
