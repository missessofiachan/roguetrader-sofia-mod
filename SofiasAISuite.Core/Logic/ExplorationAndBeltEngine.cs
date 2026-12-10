using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Logic
{
    public sealed class SoloSelectionLogic
    {
        public bool ManualOverrideActive { get; private set; }

        public void OnManualUnitSelected(UnitSnapshot selected)
        {
            ManualOverrideActive = !selected.IsMainCharacter;
        }

        public void OnCombatEnded() => ManualOverrideActive = false;

        public bool ShouldAutoFocusLordCaptain(CoreSettings settings, bool inCombat, bool inDialogue, bool inFullScreenUi)
        {
            if (!settings.SkyrimSoloExploration || inCombat || inDialogue || inFullScreenUi)
            {
                return false;
            }

            return !ManualOverrideActive;
        }
    }

    public static class BeltConsumableClassifier
    {
        public static List<BeltItemSnapshot> GetPermittedBeltItems(UnitSnapshot unit, CoreSettings settings)
        {
            var results = new List<BeltItemSnapshot>();
            for (int i = 0; i < unit.Items.Count; i++)
            {
                BeltItemSnapshot item = unit.Items[i];
                if (!item.IsEquippedInBelt || item.RemainingUses <= 0)
                {
                    continue;
                }

                if (unit.IsMainCharacter && !settings.AllowLordCaptainBeltConsumables)
                {
                    continue;
                }

                bool allowed = item.Category switch
                {
                    BeltCategory.HealSelf or BeltCategory.HealAlly or BeltCategory.InjuryRemoval => settings.AllowBeltMedkits,
                    BeltCategory.CombatStimm => settings.AllowBeltStimms,
                    BeltCategory.OffensiveGrenade or BeltCategory.UtilityDeployable => settings.AllowBeltGrenades,
                    _ => false
                };

                if (allowed)
                {
                    results.Add(item);
                }
            }
            return results;
        }
    }

    public sealed class TriageDecision
    {
        public string HealerId { get; set; } = string.Empty;
        public string PatientId { get; set; } = string.Empty;
        public string ActionName { get; set; } = string.Empty;
        public bool UsedBeltMedkit { get; set; }
    }

    public static class OutOfCombatTriageEngine
    {
        public static TriageDecision? PlanTriage(List<UnitSnapshot> party, CoreSettings settings)
        {
            UnitSnapshot? patient = party
                .Where(u => u.IsAlive && (u.FreshInjuries > 0 || u.HpPercent < settings.OutOfCombatHealThresholdPercent))
                .OrderByDescending(u => u.FreshInjuries > 0)
                .ThenBy(u => u.HpPercent)
                .FirstOrDefault();

            if (patient == null)
            {
                return null;
            }

            bool isEmergency = patient.FreshInjuries > 0 || patient.HpPercent < 35f;

            // 1. Free / renewable healing abilities first
            UnitSnapshot? freeHealer = party
                .Where(u => u.IsAlive && u.Abilities.Any(a => a.IsAvailable && a.IsHeal))
                .OrderByDescending(u => u.MedicaeSkill)
                .FirstOrDefault();

            if (freeHealer != null)
            {
                AbilitySnapshot heal = freeHealer.Abilities.First(a => a.IsAvailable && a.IsHeal);
                return new TriageDecision
                {
                    HealerId = freeHealer.UniqueId,
                    PatientId = patient.UniqueId,
                    ActionName = heal.Name,
                    UsedBeltMedkit = false
                };
            }

            // 2. Highest Medicae companion with equipped belt Medkit respecting KeepReserveMedkits
            if (!settings.AllowBeltMedkits)
            {
                return null;
            }

            UnitSnapshot? bestMedic = null;
            BeltItemSnapshot? bestKit = null;

            foreach (UnitSnapshot candidate in party.Where(u => u.IsAlive).OrderByDescending(u => u.MedicaeSkill))
            {
                var beltKits = BeltConsumableClassifier.GetPermittedBeltItems(candidate, settings)
                    .Where(i => i.HealsHp || i.RemovesInjuries)
                    .ToList();

                int totalUses = beltKits.Sum(k => k.RemainingUses);
                if (totalUses == 0) continue;
                if (!isEmergency && totalUses <= settings.KeepReserveMedkits) continue;

                bestMedic = candidate;
                bestKit = beltKits[0];
                break;
            }

            if (bestMedic != null && bestKit != null)
            {
                return new TriageDecision
                {
                    HealerId = bestMedic.UniqueId,
                    PatientId = patient.UniqueId,
                    ActionName = bestKit.Name,
                    UsedBeltMedkit = true
                };
            }

            return null;
        }
    }
}
