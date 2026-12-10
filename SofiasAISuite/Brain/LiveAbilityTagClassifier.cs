using System.Collections.Generic;
using Code.Mechanics.Actions;
using Kingmaker.Code.Mechanics.Actions;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.ElementsSystem;
using Kingmaker.Mechanics.Actions;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Mechanics.Actions;
using SofiasAISuite.Core.Brain;
using AbilityTag = SofiasAISuite.Core.Brain.AbilityTag;

namespace SofiasAISuite.Brain
{
    internal static class LiveAbilityTagClassifier
    {
        public static HashSet<AbilityTag> Classify(BlueprintAbility blueprint, bool inspectNestedActions = false)
        {
            var evidence = new HashSet<AbilityTag>();
            var visited = new HashSet<GameAction>();
            if (blueprint.ComponentsArray != null)
            {
                foreach (var component in blueprint.ComponentsArray)
                {
                    if (component == null || component.Disabled) continue;
                    if (component is AbilityResourceLogic resource)
                    {
                        evidence.Add(AbilityTag.ResourceMechanic);
                        if (resource.IsSpendResource()) evidence.Add(AbilityTag.ResourceSpendConfigured);
                    }
                    if (!(component is AbilityEffectRunAction run) || run.Actions?.Actions == null) continue;
                    AddActions(run.Actions, evidence, visited, inspectNestedActions, 0);
                }
            }
            return AbilityTagClassifier.Classify(evidence, effectsFullyKnown: false);
        }

        private static void AddActions(ActionList? list, HashSet<AbilityTag> evidence,
            HashSet<GameAction> visited, bool inspectNested, int depth)
        {
            if (list?.Actions == null || depth >= 128) return;
            foreach (GameAction action in list.Actions)
            {
                if (action == null || !visited.Add(action)) continue;
                if (action is ContextActionDealDamage) evidence.Add(AbilityTag.DirectDamage);
                if (action is ContextActionHealTarget || action is ContextActionMedicae) evidence.Add(AbilityTag.Heal);
                if (action is ContextActionHealTraumas)
                {
                    evidence.Add(AbilityTag.InjuryRemoval);
                    evidence.Add(AbilityTag.TraumaRemoval);
                }
                if (action is ContextActionHealWounds)
                {
                    evidence.Add(AbilityTag.InjuryRemoval);
                    evidence.Add(AbilityTag.WoundRemoval);
                }
                if (action is ContextActionApplyBuff) evidence.Add(AbilityTag.ApplyFact);
                if (action is ContextActionApplyDOT) evidence.Add(AbilityTag.DotApplication);
                if (action is ContextActionDealDoTDamage) evidence.Add(AbilityTag.DotDamageTrigger);
                if (action is ContextActionMoveFromCasterByLine || action is ContextActionPush) evidence.Add(AbilityTag.ForcedMovement);
                if (action is ContextActionStartAdditionalTurn) evidence.Add(AbilityTag.ExtraTurn);
                if (action is ContextActionChangeVeilValue) evidence.Add(AbilityTag.VeilChange);
                if (!inspectNested) continue;

                if (action is Conditional conditional)
                {
                    AddActions(conditional.IfTrue, evidence, visited, true, depth + 1);
                    AddActions(conditional.IfFalse, evidence, visited, true, depth + 1);
                }
                if (action is ContextActionConditionalSaved saved)
                {
                    AddActions(saved.Succeed, evidence, visited, true, depth + 1);
                    AddActions(saved.Failed, evidence, visited, true, depth + 1);
                }
                if (action is ContextActionSavingThrow savingThrow) AddActions(savingThrow.Actions, evidence, visited, true, depth + 1);
                if (action is ContextActionOnContextCaster caster)
                {
                    if (ContainsDirectDamage(caster.Actions, new HashSet<GameAction>(), 0))
                        evidence.Add(AbilityTag.PotentialSelfDamage);
                    AddActions(caster.Actions, evidence, visited, true, depth + 1);
                }
                if (action is ContextActionOnContextCasterMaster master) AddActions(master.Actions, evidence, visited, true, depth + 1);
                if (action is ContextActionOnContextCasterPet pet) AddActions(pet.Actions, evidence, visited, true, depth + 1);
                if (action is ContextActionApplyBuff buff)
                {
                    AddActions(buff.ActionsOnApply, evidence, visited, true, depth + 1);
                    AddActions(buff.ActionsOnImmune, evidence, visited, true, depth + 1);
                }
            }
        }

        private static bool ContainsDirectDamage(ActionList? list, HashSet<GameAction> visited, int depth)
        {
            if (list?.Actions == null || depth >= 128) return false;
            foreach (GameAction action in list.Actions)
            {
                if (action == null || !visited.Add(action)) continue;
                if (action is ContextActionDealDamage) return true;
                if (action is Conditional conditional
                    && (ContainsDirectDamage(conditional.IfTrue, visited, depth + 1)
                        || ContainsDirectDamage(conditional.IfFalse, visited, depth + 1))) return true;
                if (action is ContextActionConditionalSaved saved
                    && (ContainsDirectDamage(saved.Succeed, visited, depth + 1)
                        || ContainsDirectDamage(saved.Failed, visited, depth + 1))) return true;
                if (action is ContextActionSavingThrow savingThrow
                    && ContainsDirectDamage(savingThrow.Actions, visited, depth + 1)) return true;
            }
            return false;
        }
    }
}
