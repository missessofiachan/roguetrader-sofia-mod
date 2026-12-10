using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components;
using SofiasAISuite.Brain;
using SofiasAISuite.Core.Brain;
using SofiasAISuite.Handlers;

namespace SofiasAISuite.Diagnostics
{
    public static class AbilityAuditReporter
    {
        public static void AuditCurrentParty()
        {
            try
            {
                List<BaseUnitEntity>? party = Game.Instance?.Player?.PartyAndPets;
                if (party == null || party.Count == 0)
                {
                    Main.Log("[Ability Audit] No active party loaded.");
                    return;
                }

                Main.Log("[Ability Audit] Partial evidence only: selected nested action lists are inspected; custom effects remain unknown. " +
                    "UNCLASSIFIED does not mean an ability is unusable.");
                Main.Log("[Ability Audit] Unit | Ability | Detected tags | Targeting | Eligible handlers (unit only) | Status");
                foreach (BaseUnitEntity unit in party)
                {
                    if (unit == null || unit is StarshipEntity || !unit.IsInGame) continue;
                    var handlers = MechanicHandlerRegistry.GetEligibleHandlerNames(unit);
                    string handlerText = handlers.Count == 0 ? "-" : string.Join(", ", handlers);
                    if (unit.Abilities?.Enumerable != null)
                    {
                        foreach (Ability ability in unit.Abilities.Enumerable)
                        {
                            if (ability?.Data != null) LogAbility(unit, ability.Data, handlerText, "");
                        }
                    }

                    var weaponSets = unit.Body?.HandsEquipmentSets;
                    if (weaponSets != null)
                    {
                        for (int i = 0; i < weaponSets.Count; i++)
                        {
                            var set = weaponSets[i];
                            LogItem(unit, set?.PrimaryHand?.MaybeWeapon, handlerText, $"Weapon set {i + 1}");
                            LogItem(unit, set?.SecondaryHand?.MaybeWeapon, handlerText, $"Weapon set {i + 1}");
                        }
                    }

                    var slots = unit.Body?.QuickSlots;
                    if (slots == null) continue;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        ItemEntity? item = slots[i]?.MaybeItem;
                        LogItem(unit, item, handlerText, "Belt");
                    }
                }
                Main.Log("[Ability Audit] End of partial evidence scan.");
            }
            catch (Exception ex)
            {
                Main.Error("AbilityAuditReporter.AuditCurrentParty()", ex);
            }
        }

        private static void LogItem(BaseUnitEntity unit, ItemEntity? item, string handlers, string source)
        {
            if (item == null) return;
            if (item.Abilities == null || item.Abilities.Count == 0)
            {
                Main.Log($"[Ability Audit] {unit.CharacterName} | {source}: {item.Name} (no ability) | Unclassified | - | {handlers} | UNCLASSIFIED");
                return;
            }
            foreach (Ability ability in item.Abilities)
            {
                if (ability?.Data != null) LogAbility(unit, ability.Data, handlers, $"{source}: {item.Name} / ");
            }
        }

        private static void LogAbility(BaseUnitEntity unit, AbilityData data, string handlers, string prefix)
        {
            try
            {
                HashSet<AbilityTag> tags = data.Blueprint != null
                    ? LiveAbilityTagClassifier.Classify(data.Blueprint, inspectNestedActions: true)
                    : AbilityTagClassifier.Classify(Array.Empty<AbilityTag>(), effectsFullyKnown: false);
                var targeting = new List<string>();
                if (data.CanTargetSelf) targeting.Add("Self");
                if (data.CanTargetFriends) targeting.Add("Ally");
                if (data.CanTargetEnemies) targeting.Add("Enemy");
                if (data.CanTargetPoint) targeting.Add("Point");
                if (data.IsBurstAttack) targeting.Add("Burst");
                var pattern = data.GetPatternSettings()?.Pattern;
                if (pattern != null)
                {
                    switch (pattern.Type)
                    {
                        case PatternType.Cone:
                        case PatternType.Sector:
                            targeting.Add("Cone/Sector");
                            break;
                        case PatternType.Ray:
                        case PatternType.WideRay:
                            targeting.Add("Line");
                            break;
                        case PatternType.Circle:
                            targeting.Add("Circle");
                            break;
                        default:
                            targeting.Add("Custom pattern");
                            break;
                    }
                }
                if (data.Blueprint?.ComponentsArray != null
                    && data.Blueprint.ComponentsArray.Any(c => c is AbilityDeliverChain && !c.Disabled))
                    targeting.Add("Chain");

                Main.Log($"[Ability Audit] {unit.CharacterName} | {prefix}{data.Name} | " +
                    $"{string.Join(", ", tags.OrderBy(t => t))} | " +
                    $"{(targeting.Count == 0 ? "Unknown" : string.Join(", ", targeting))} | {handlers} | UNCLASSIFIED");
            }
            catch (Exception ex)
            {
                Main.Error($"AbilityAuditReporter.LogAbility({unit.CharacterName})", ex);
            }
        }
    }
}
