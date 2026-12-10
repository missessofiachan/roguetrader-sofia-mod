using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics.Actions;
using SofiasAISuite.Core.Brain;

namespace SofiasAISuite.Brain
{
    internal static class LiveAbilityCorrectnessGuard
    {
        public static bool IsRedundantBuff(AbilityData ability, BaseUnitEntity caster, BaseUnitEntity target)
        {
            var blueprint = ability.Blueprint;
            if (blueprint == null || blueprint.ComponentsArray == null || blueprint.IsWeaponAbility || ability.Weapon != null) return false;

            ContextActionApplyBuff? apply = null;
            foreach (var component in blueprint.ComponentsArray)
            {
                if (component == null || component.Disabled) continue;
                if (component is AbilityDeliverEffect || component is AbilitySelectTarget
                    || component is IAbilityOnCastLogic || component is AbilityCustomLogic) return false;
                if (!(component is AbilityApplyEffect)) continue;
                if (!(component is AbilityEffectRunAction run) || apply != null
                    || run.Actions?.Actions == null || run.Actions.Actions.Length != 1
                    || !(run.Actions.Actions[0] is ContextActionApplyBuff buffAction))
                    return false;
                apply = buffAction;
            }

            if (apply?.Buff == null || apply.Buff.Stacking != StackingType.Ignore
                || HasActions(apply.ActionsOnApply) || HasActions(apply.ActionsOnImmune))
                return false;

            BaseUnitEntity recipient = apply.ToCaster ? caster : target;
            if (recipient.Buffs?.Enumerable == null) return false;
            foreach (Buff buff in recipient.Buffs.Enumerable)
            {
                if (buff?.Blueprint == apply.Buff && !buff.IsSuppressed && !buff.IsExpired
                    && AbilityCorrectnessGuard.IsRedundantBuff(true, buff.ExpirationInRounds, false))
                    return true;
            }
            return false;
        }

        private static bool HasActions(ActionList? actions) => actions?.Actions != null && actions.Actions.Length > 0;
    }
}
