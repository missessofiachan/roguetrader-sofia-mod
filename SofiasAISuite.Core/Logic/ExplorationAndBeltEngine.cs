using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core.Brain;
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

    public static class MedkitReservePolicy
    {
        public static bool IsEmergency(float hpPercent, bool hasInjury, int emergencyPercent)
            => hasInjury || hpPercent < emergencyPercent;

        public static bool CanSpend(int remainingUses, int reserve, bool isEmergency)
            => remainingUses > 0 && (isEmergency || remainingUses > Math.Max(0, reserve));
    }

    public static class OutOfCombatTriageEngine
    {
        public static TriageDecision? PlanTriage(List<UnitSnapshot> party, CoreSettings settings)
        {
            IEnumerable<UnitSnapshot> patients = party
                .Where(u => u.IsAlive && (u.FreshInjuries > 0 || u.HpPercent < settings.OutOfCombatHealThresholdPercent))
                .OrderByDescending(u => u.FreshInjuries > 0)
                .ThenBy(u => u.HpPercent);

            foreach (UnitSnapshot patient in patients)
            {
                bool missingHp = patient.Hp < patient.MaxHp;
                bool hasInjury = patient.FreshInjuries > 0;
                bool isEmergency = MedkitReservePolicy.IsEmergency(
                    patient.HpPercent, hasInjury, settings.EmergencyMedkitBypassPercent);

                foreach (UnitSnapshot healer in party.Where(u => u.IsAlive && !u.IsIncapacitated)
                    .OrderByDescending(u => u.MedicaeSkill))
                {
                    AbilitySnapshot? heal = healer.Abilities.FirstOrDefault(a => a.IsAvailable
                        && (healer == patient ? a.TargetsSelf : a.TargetsAllies)
                        && AbilityCorrectnessGuard.HelpsPatient(a.IsHeal, a.RemovesInjuries, missingHp, hasInjury));
                    if (heal != null)
                        return new TriageDecision
                        {
                            HealerId = healer.UniqueId,
                            PatientId = patient.UniqueId,
                            ActionName = heal.Name,
                            UsedBeltMedkit = false
                        };
                }

                if (!settings.AllowBeltMedkits) continue;
                foreach (UnitSnapshot medic in party.Where(u => u.IsAlive && !u.IsIncapacitated)
                    .OrderByDescending(u => u.MedicaeSkill))
                {
                    List<BeltItemSnapshot> beltKits = BeltConsumableClassifier.GetPermittedBeltItems(medic, settings)
                        .Where(i => i.HealsHp || i.RemovesInjuries).ToList();
                    int totalUses = beltKits.Sum(k => k.RemainingUses);
                    if (!MedkitReservePolicy.CanSpend(totalUses, settings.KeepReserveMedkits, isEmergency)) continue;
                    BeltItemSnapshot? kit = beltKits.FirstOrDefault(i =>
                        (medic == patient || i.Category != BeltCategory.HealSelf)
                        && AbilityCorrectnessGuard.HelpsPatient(i.HealsHp, i.RemovesInjuries, missingHp, hasInjury));
                    if (kit != null)
                        return new TriageDecision
                        {
                            HealerId = medic.UniqueId,
                            PatientId = patient.UniqueId,
                            ActionName = kit.Name,
                            UsedBeltMedkit = true
                        };
                }
            }
            return null;
        }
    }
}
