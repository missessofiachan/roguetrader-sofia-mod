using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using SofiasAISuite.Spatial;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;

namespace SofiasAISuite.Handlers
{
    public sealed class ScoredAction
    {
        public PlannedAction Action { get; }
        public bool IsBlocked { get; set; }
        public string BlockReason { get; set; } = string.Empty;

        public ScoredAction(PlannedAction action)
        {
            Action = action;
        }

        public void Block(string reason)
        {
            IsBlocked = true;
            BlockReason = reason;
            Action.Score = float.MinValue;
        }
    }

    public sealed class HandlerTurnContext
    {
        public BaseUnitEntity Unit { get; }
        public CombatRole Role { get; }
        public List<BaseUnitEntity> Enemies { get; }
        public List<BaseUnitEntity> Allies { get; }
        public ThreatMap ThreatMap { get; }
        public TurnPlanContext PlanContext { get; }
        public int VeilDegradation { get; }

        public HandlerTurnContext(
            BaseUnitEntity unit,
            CombatRole role,
            List<BaseUnitEntity> enemies,
            List<BaseUnitEntity> allies,
            ThreatMap threatMap,
            TurnPlanContext planContext)
        {
            Unit = unit;
            Role = role;
            Enemies = enemies;
            Allies = allies;
            ThreatMap = threatMap;
            PlanContext = planContext;
            VeilDegradation = Game.Instance?.TurnController?.VeilThicknessCounter?.Value ?? 0;
        }
    }

    public interface IMechanicHandler
    {
        string Name { get; }
        bool AppliesTo(BaseUnitEntity unit);
        void ModifyActionScores(HandlerTurnContext ctx, List<ScoredAction> candidates);
    }

    public static class MechanicHandlerRegistry
    {
        private static readonly List<IMechanicHandler> Handlers = new List<IMechanicHandler>
        {
            new PsykerAndVeilHandler(),
            new BladedancerExecutionerHandler(),
            new OverseerAndFamiliarHandler(),
            new MotiveForceAndAugmentHandler(),
            new NavigatorAndLargeUnitHandler(),
            new ArchMilitantVersatilityHandler()
        };

        public static List<string> GetEligibleHandlerNames(BaseUnitEntity unit)
        {
            var names = new List<string>();
            foreach (IMechanicHandler handler in Handlers)
            {
                try
                {
                    if (handler.AppliesTo(unit)) names.Add(handler.Name);
                }
                catch (Exception ex)
                {
                    Main.Error($"MechanicHandler '{handler.Name}' eligibility failed for {unit.CharacterName}", ex);
                    names.Add(handler.Name + " (error)");
                }
            }
            return names;
        }

        public static void ApplyAll(HandlerTurnContext ctx, List<ScoredAction> candidates)
        {
            if (ctx?.Unit == null || candidates == null || candidates.Count == 0)
            {
                return;
            }

            for (int i = 0; i < Handlers.Count; i++)
            {
                IMechanicHandler handler = Handlers[i];
                try
                {
                    if (handler.AppliesTo(ctx.Unit))
                    {
                        handler.ModifyActionScores(ctx, candidates);
                    }
                }
                catch (Exception ex)
                {
                    Main.Error($"MechanicHandler '{handler.Name}' failed for {ctx.Unit.CharacterName}", ex);
                }
            }
        }
    }
}
