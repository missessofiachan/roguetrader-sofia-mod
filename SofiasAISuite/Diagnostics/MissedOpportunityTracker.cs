using System;
using System.Collections.Generic;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.TurnBased;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Abilities;
using SofiasAISuite.Brain;
using SofiasAISuite.Core.Brain;
using UnityEngine;

namespace SofiasAISuite.Diagnostics
{
    public static class MissedOpportunityTracker
    {
        private static readonly AbilityOpportunityLedger Ledger = new AbilityOpportunityLedger();
        private static readonly Dictionary<string, bool> UnknownEffects = new Dictionary<string, bool>();
        private static readonly HashSet<(string UnitId, string AbilityId)> SafetyNotices =
            new HashSet<(string, string)>();
        private static bool _active;
        private static float _nextSample;

        public static void Update()
        {
            try
            {
                var controller = Game.Instance?.TurnController;
                bool enabled = Main.IsEnabled && Main.SuiteSettings.Diagnostics.LogMissedOpportunities;
                bool inGroundCombat = controller != null && controller.InCombat && !controller.IsSpaceCombat;
                if (!inGroundCombat) SafetyNotices.Clear();
                if (!enabled)
                {
                    if (_active) Main.Log("[Ability Audit] Missed-opportunity recording stopped; partial observations discarded.");
                    Reset();
                    return;
                }
                if (!inGroundCombat)
                {
                    if (_active) Report();
                    Reset();
                    return;
                }

                EnsureActive();
                if (Time.realtimeSinceStartup < _nextSample) return;
                _nextSample = Time.realtimeSinceStartup + 0.5f;
                List<BaseUnitEntity>? party = Game.Instance?.Player?.PartyAndPets;
                if (party == null) return;
                foreach (BaseUnitEntity unit in party)
                {
                    if (unit == null || unit is StarshipEntity || !unit.IsInGame) continue;
                    ObserveUnit(unit);
                }
            }
            catch (Exception ex)
            {
                Main.Error("MissedOpportunityTracker.Update()", ex);
            }
        }

        public static void RecordRejection(BaseUnitEntity unit, AbilityData ability, string reason)
        {
            try
            {
                if (!_active || ability.Blueprint == null || string.IsNullOrEmpty(unit.UniqueId)) return;
                string id = ability.Blueprint.AssetGuid;
                if (string.IsNullOrEmpty(id)) return;
                Ledger.Reject(unit.UniqueId, unit.CharacterName, id, ability.Name, reason);
            }
            catch (Exception ex)
            {
                Main.Error("MissedOpportunityTracker.RecordRejection()", ex);
            }
        }

        public static void RecordSafetyBlock(BaseUnitEntity unit, AbilityData ability, string reason)
        {
            try
            {
                if (ability.Blueprint == null || string.IsNullOrEmpty(unit.UniqueId)
                    || string.IsNullOrEmpty(ability.Blueprint.AssetGuid)) return;
                if (SafetyNotices.Add((unit.UniqueId, ability.Blueprint.AssetGuid)))
                    Main.Log($"[Ability Safety] {unit.CharacterName} | {ability.Name} | Blocked: {reason}");
                RecordRejection(unit, ability, reason);
            }
            catch (Exception ex)
            {
                Main.Error("MissedOpportunityTracker.RecordSafetyBlock()", ex);
            }
        }

        public static void RecordExecution(AbilityExecutionContext context)
        {
            try
            {
                var controller = Game.Instance?.TurnController;
                if (!Main.IsEnabled || !Main.SuiteSettings.Diagnostics.LogMissedOpportunities
                    || controller == null || !controller.InCombat || controller.IsSpaceCombat
                    || !(context.MaybeCaster is BaseUnitEntity unit)
                    || Game.Instance?.Player?.PartyAndPets?.Contains(unit) != true
                    || context.Ability?.Blueprint == null || string.IsNullOrEmpty(unit.UniqueId))
                    return;
                string id = context.Ability.Blueprint.AssetGuid;
                if (string.IsNullOrEmpty(id)) return;
                EnsureActive();
                Ledger.MarkExecutionStarted(unit.UniqueId, unit.CharacterName, id, context.Ability.Name);
                ObserveUnit(unit);
            }
            catch (Exception ex)
            {
                Main.Error("MissedOpportunityTracker.RecordExecution()", ex);
            }
        }

        public static void Reset()
        {
            Ledger.Clear();
            UnknownEffects.Clear();
            _active = false;
            _nextSample = 0f;
        }

        public static void RecordTurnStart(MechanicEntity entity, bool isTurnBased)
        {
            try
            {
                var controller = Game.Instance?.TurnController;
                if (!isTurnBased || !Main.IsEnabled || !Main.SuiteSettings.Diagnostics.LogMissedOpportunities
                    || controller == null || !controller.InCombat || controller.IsSpaceCombat
                    || !(entity is BaseUnitEntity unit) || unit is StarshipEntity || !unit.IsInGame
                    || Game.Instance?.Player?.PartyAndPets?.Contains(unit) != true) return;
                EnsureActive();
                ObserveUnit(unit);
            }
            catch (Exception ex)
            {
                Main.Error("MissedOpportunityTracker.RecordTurnStart()", ex);
            }
        }

        private static void EnsureActive()
        {
            if (_active) return;
            Ledger.Clear();
            _active = true;
            _nextSample = 0f;
        }

        private static void ObserveItem(BaseUnitEntity unit, ItemEntity? item)
        {
            if (item?.Abilities == null) return;
            foreach (Ability ability in item.Abilities)
                if (ability?.Data != null) Observe(unit, ability.Data);
        }

        private static void ObserveUnit(BaseUnitEntity unit)
        {
            if (unit.Abilities?.Enumerable != null)
                foreach (Ability ability in unit.Abilities.Enumerable)
                    if (ability?.Data != null) Observe(unit, ability.Data);

            var sets = unit.Body?.HandsEquipmentSets;
            if (sets != null)
            {
                for (int i = 0; i < sets.Count; i++)
                {
                    ObserveItem(unit, sets[i]?.PrimaryHand?.MaybeWeapon);
                    ObserveItem(unit, sets[i]?.SecondaryHand?.MaybeWeapon);
                }
            }
            var slots = unit.Body?.QuickSlots;
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++) ObserveItem(unit, slots[i]?.MaybeItem);
        }

        private static void Observe(BaseUnitEntity unit, AbilityData ability)
        {
            try
            {
                if (ability.Blueprint == null || string.IsNullOrEmpty(unit.UniqueId)
                    || string.IsNullOrEmpty(ability.Blueprint.AssetGuid) || (ability.IsOnCooldown && !ability.IsBonusUsage))
                    return;
                string abilityId = ability.Blueprint.AssetGuid;
                if (!UnknownEffects.TryGetValue(abilityId, out bool hasUnknownEffects))
                {
                    hasUnknownEffects = LiveAbilityTagClassifier.Classify(ability.Blueprint, inspectNestedActions: true)
                        .Contains(AbilityTag.Unclassified);
                    UnknownEffects.Add(abilityId, hasUnknownEffects);
                }
                Ledger.Observe(unit.UniqueId, unit.CharacterName, abilityId, ability.Name, hasUnknownEffects);
            }
            catch (Exception ex)
            {
                Main.Error($"MissedOpportunityTracker.Observe({unit.CharacterName})", ex);
            }
        }

        private static void Report()
        {
            List<MissedAbility> missed = Ledger.GetMissed();
            Main.Log($"[Ability Audit] Observed missed opportunities: {missed.Count}. " +
                "Sampled every 0.5s and at observed turn/cast starts while enabled; execution start counts as a cast, including cancelled casts. " +
                "Off cooldown or bonus use does not imply usable or a missed tactical opportunity.");
            foreach (MissedAbility ability in missed)
            {
                string rejection = ability.RejectionCount > 0
                    ? $"Rejected {ability.RejectionCount}x: {ability.Reason}"
                    : ability.Reason;
                string status = ability.HasUnknownEffects ? " | UNCLASSIFIED (partial effect evidence)" : string.Empty;
                Main.Log($"[Ability Audit] {ability.UnitName} | {ability.AbilityName} | {rejection}{status}");
            }
        }
    }

    [HarmonyPatch(typeof(TurnController), "StartUnitTurnInternal")]
    internal static class AbilityTurnStartAuditPatch
    {
        [HarmonyPostfix]
        private static void Postfix(MechanicEntity entity, bool isTurnBased)
        {
            MissedOpportunityTracker.RecordTurnStart(entity, isTurnBased);
        }
    }

    [HarmonyPatch(typeof(TurnController), nameof(TurnController.HandleExecutionProcessStart))]
    internal static class AbilityExecutionAuditPatch
    {
        [HarmonyPostfix]
        private static void Postfix(AbilityExecutionContext context)
        {
            MissedOpportunityTracker.RecordExecution(context);
        }
    }
}
