using System.Collections.Generic;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Tests.Builders;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase2_ExplorationAndBeltTests
    {
        [Theory]
        [InlineData(22, false, 35, true)]
        [InlineData(35, false, 35, false)]
        [InlineData(60, true, 35, true)]
        [InlineData(39, false, 40, true)]
        public void MedkitReserveEmergencyUsesConfiguredThresholdAndInjury(
            float hpPercent, bool injured, int threshold, bool expected)
        {
            bool emergency = MedkitReservePolicy.IsEmergency(hpPercent, injured, threshold);
            Assert.Equal(expected, emergency);
            Assert.Equal(expected, MedkitReservePolicy.CanSpend(1, 1, emergency));
            Assert.False(MedkitReservePolicy.CanSpend(0, 1, emergency));
            Assert.True(MedkitReservePolicy.CanSpend(2, 1, emergency));
        }

        [Fact]
        public void TriageBypassesReserveOnlyBelowConfiguredEmergencyThreshold()
        {
            var settings = new CoreSettings { KeepReserveMedkits = 1, EmergencyMedkitBypassPercent = 50 };
            var patient = UnitBuilder.CreateLordCaptain();
            var medic = UnitBuilder.CreateCompanion("medic", "Medic");
            medic.Items.Add(new BeltItemSnapshot { Name = "Medkit", Category = BeltCategory.HealAlly, HealsHp = true });
            var party = new List<UnitSnapshot> { patient, medic };

            patient.Hp = 50;
            Assert.Null(OutOfCombatTriageEngine.PlanTriage(party, settings));
            patient.Hp = 49;
            Assert.True(OutOfCombatTriageEngine.PlanTriage(party, settings)!.UsedBeltMedkit);
        }

        [Fact]
        public void TriageSkipsHpOnlyTreatmentForFullHealthInjuryAndUsesWoundTreatment()
        {
            var patient = UnitBuilder.CreateCompanion("patient", "Patient");
            patient.FreshInjuries = 1;
            var medic = UnitBuilder.CreateCompanion("medic", "Medic");
            medic.Abilities.Add(new AbilitySnapshot { Name = "HP heal", IsHeal = true, TargetsAllies = true });
            medic.Items.Add(new BeltItemSnapshot { Name = "HP kit", Category = BeltCategory.HealAlly, HealsHp = true });
            medic.Items.Add(new BeltItemSnapshot { Name = "Injury kit", Category = BeltCategory.InjuryRemoval, RemovesInjuries = true });

            TriageDecision? decision = OutOfCombatTriageEngine.PlanTriage(new List<UnitSnapshot> { patient, medic }, new CoreSettings());

            Assert.NotNull(decision);
            Assert.Equal("Injury kit", decision!.ActionName);
            Assert.True(decision.UsedBeltMedkit);
        }

        [Fact]
        public void TriageDoesNotUseSelfOnlyTreatmentOnAnotherUnitAndCanTreatAnotherPatient()
        {
            var injured = UnitBuilder.CreateCompanion("injured", "Injured");
            injured.FreshInjuries = 1;
            var medic = UnitBuilder.CreateCompanion("medic", "Medic");
            medic.Hp = 40;
            medic.Abilities.Add(new AbilitySnapshot { Name = "Self heal", IsHeal = true, TargetsSelf = true });
            medic.Items.Add(new BeltItemSnapshot { Name = "Self injury kit", Category = BeltCategory.HealSelf, RemovesInjuries = true });

            TriageDecision? decision = OutOfCombatTriageEngine.PlanTriage(new List<UnitSnapshot> { injured, medic }, new CoreSettings());

            Assert.NotNull(decision);
            Assert.Equal("medic", decision!.PatientId);
            Assert.Equal("Self heal", decision.ActionName);
        }

        [Fact]
        public void SoloSelection_AutoFocusesLordCaptain_YieldsOnManualCompanion_PausesInDialogueOrCombat()
        {
            var settings = new CoreSettings { SkyrimSoloExploration = true };
            var solo = new SoloSelectionLogic();
            var mc = UnitBuilder.CreateLordCaptain();
            var argenta = UnitBuilder.CreateCompanion("argenta", "Argenta");

            Assert.True(solo.ShouldAutoFocusLordCaptain(settings, inCombat: false, inDialogue: false, inFullScreenUi: false));
            Assert.False(solo.ShouldAutoFocusLordCaptain(settings, inCombat: true, inDialogue: false, inFullScreenUi: false));
            Assert.False(solo.ShouldAutoFocusLordCaptain(settings, inCombat: false, inDialogue: true, inFullScreenUi: false));

            solo.OnManualUnitSelected(argenta);
            Assert.False(solo.ShouldAutoFocusLordCaptain(settings, inCombat: false, inDialogue: false, inFullScreenUi: false));

            solo.OnManualUnitSelected(mc);
            Assert.True(solo.ShouldAutoFocusLordCaptain(settings, inCombat: false, inDialogue: false, inFullScreenUi: false));
        }

        [Fact]
        public void OutOfCombatTriage_PrioritizesFreeHeal_ThenHighestMedicae_RespectsReserveMedkits()
        {
            var settings = new CoreSettings { OutOfCombatHealThresholdPercent = 75, KeepReserveMedkits = 1, AllowBeltMedkits = true };
            var wounded = UnitBuilder.CreateLordCaptain();
            wounded.Hp = 65; // 65% HP (minor scratch, not emergency)

            var medicLow = UnitBuilder.CreateCompanion("m1", "LowMedic");
            medicLow.MedicaeSkill = 20;
            medicLow.Items.Add(new BeltItemSnapshot { Name = "Medkit", Category = BeltCategory.HealAlly, HealsHp = true, RemainingUses = 2 });

            var medicHigh = UnitBuilder.CreateCompanion("m2", "HighMedic");
            medicHigh.MedicaeSkill = 85;
            medicHigh.Items.Add(new BeltItemSnapshot { Name = "Medkit", Category = BeltCategory.HealAlly, HealsHp = true, RemainingUses = 1 }); // only reserve left!

            // HighMedic has only 1 reserve kit -> skipped for 65% HP scratch; LowMedic has 2 -> uses 1
            var decision1 = OutOfCombatTriageEngine.PlanTriage(new List<UnitSnapshot> { wounded, medicLow, medicHigh }, settings);
            Assert.NotNull(decision1);
            Assert.Equal("m1", decision1!.HealerId);
            Assert.True(decision1.UsedBeltMedkit);

            // Emergency (<35% HP or fresh injury): HighMedic DOES spend last reserve Medkit!
            wounded.FreshInjuries = 1;
            var decision2 = OutOfCombatTriageEngine.PlanTriage(new List<UnitSnapshot> { wounded, medicHigh }, settings);
            Assert.NotNull(decision2);
            Assert.Equal("m2", decision2!.HealerId);

            // Renewable free heal takes priority over belt Medkits
            medicLow.Abilities.Add(new AbilitySnapshot { Name = "Word of Mending", IsHeal = true, IsAvailable = true, TargetsAllies = true });
            var decision3 = OutOfCombatTriageEngine.PlanTriage(new List<UnitSnapshot> { wounded, medicLow, medicHigh }, settings);
            Assert.NotNull(decision3);
            Assert.False(decision3!.UsedBeltMedkit);
            Assert.Equal("Word of Mending", decision3.ActionName);
        }

        [Fact]
        public void BeltConsumableScanner_IgnoresBackpack_HonorsSeparatePermissionsAndLordCaptainToggle()
        {
            var settings = new CoreSettings
            {
                AllowBeltMedkits = true,
                AllowBeltStimms = false,
                AllowBeltGrenades = true,
                AllowLordCaptainBeltConsumables = false
            };

            var companion = UnitBuilder.CreateCompanion("c1", "Argenta");
            companion.Items.Add(new BeltItemSnapshot { Name = "BackpackMedkit", Category = BeltCategory.HealAlly, IsEquippedInBelt = false });
            companion.Items.Add(new BeltItemSnapshot { Name = "BeltMedkit", Category = BeltCategory.HealAlly, IsEquippedInBelt = true });
            companion.Items.Add(new BeltItemSnapshot { Name = "BeltStimm", Category = BeltCategory.CombatStimm, IsEquippedInBelt = true });
            companion.Items.Add(new BeltItemSnapshot { Name = "FragGrenade", Category = BeltCategory.OffensiveGrenade, IsEquippedInBelt = true });

            var permitted = BeltConsumableClassifier.GetPermittedBeltItems(companion, settings);
            Assert.Equal(2, permitted.Count);
            Assert.Contains(permitted, i => i.Name == "BeltMedkit");
            Assert.Contains(permitted, i => i.Name == "FragGrenade");

            var mc = UnitBuilder.CreateLordCaptain();
            mc.Items.Add(new BeltItemSnapshot { Name = "BeltMedkit", Category = BeltCategory.HealSelf, IsEquippedInBelt = true });
            Assert.Empty(BeltConsumableClassifier.GetPermittedBeltItems(mc, settings));
        }
    }
}
