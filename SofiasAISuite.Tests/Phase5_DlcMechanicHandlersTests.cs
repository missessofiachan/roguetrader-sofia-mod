using System.Collections.Generic;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Tests.Builders;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase5_DlcMechanicHandlersTests
    {
        [Fact]
        public void PsykerAndVeil_BlocksMajorWarpAboveThreshold_SequencesTrailBeforeFlare()
        {
            var settings = new CoreSettings { MaxVeilDegradation = 15, AllowUnsanctionedRisk = false };
            var warp = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "PsychicShriek", IsPsyker = true, ApCost = 2 } };
            var trail = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "PsychicTrail", IsPsyker = false, ApCost = 0 } };
            var flare = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "PsychicFlare", IsPsyker = false, ApCost = 1 } };

            var list = new List<ScoredAbilityCandidate> { warp, trail, flare };
            DlcHandlersEngine.ApplyPsykerVeil(list, veilDegradation: 16, settings, isBossEmergency: false, psychicTrailAlreadyUsed: false);

            Assert.True(warp.IsBlocked);
            Assert.True(trail.Score > flare.Score);

            // After Trail is used, Flare scores higher
            trail.Score = 50f;
            flare.Score = 50f;
            DlcHandlersEngine.ApplyPsykerVeil(new List<ScoredAbilityCandidate> { trail, flare }, veilDegradation: 8, settings, isBossEmergency: false, psychicTrailAlreadyUsed: true);
            Assert.True(flare.Score > trail.Score);
        }

        [Fact]
        public void BladedancerExecutioner_EnforcesHpFloor_AndBoostsDotDetonation()
        {
            var settings = new CoreSettings { BladedancerMinHpPercent = 35 };
            var kibellah = UnitBuilder.CreateKibellah();
            kibellah.Hp = 24; // 30% HP < 35% floor

            var selfDmg = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "BloodOath", IsSelfDamage = true } };
            var enemyWithDots = UnitBuilder.CreateEnemy("e1", "Cultist");
            enemyWithDots.ActiveDotStacks = 2;
            var detonate = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "WhereItHurts", IsDotDetonator = true }, Target = enemyWithDots };

            DlcHandlersEngine.ApplyBladedancerExecutioner(kibellah, new List<ScoredAbilityCandidate> { selfDmg, detonate }, settings);

            Assert.True(selfDmg.IsBlocked);
            Assert.True(detonate.Score > 100f);
        }

        [Fact]
        public void OverseerFamiliar_InheritsOwnerAi_AndPrioritizesProtocols()
        {
            var settings = new CoreSettings { ActiveControlMode = ControlMode.SoloProtagonist };
            var solomorne = UnitBuilder.CreateCompanion("solo", "Solomorne");
            solomorne.IsMaster = true;
            var glaito = UnitBuilder.CreateCompanion("glaito", "Glaito");
            glaito.IsPet = true;
            glaito.MasterUnitId = solomorne.UniqueId;

            Assert.True(DlcHandlersEngine.ShouldFamiliarInheritOwnerAi(glaito, solomorne, settings, isPaused: false));

            var protocol = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "ApprehendProtocol", IsFamiliarProtocol = true } };
            var basic = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "Shotgun" } };
            DlcHandlersEngine.ApplyOverseerFamiliarProtocols(solomorne, new List<ScoredAbilityCandidate> { protocol, basic });
            Assert.True(protocol.Score > basic.Score);
        }

        [Fact]
        public void MotiveForceAndAugments_BoostsDrainWhenLow_EmpowerWhenHigh_AndScoresAugments()
        {
            var techPriest = UnitBuilder.CreateCompanion("eogunn", "Eogunn Februs");
            techPriest.MotiveForceStacks = 1;

            var drain = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "Drain", IsMotiveDrain = true } };
            var empower = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "Empower", IsMotiveEmpower = true } };
            var augment = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "FerrumAugment", IsAugmentAbility = true } };

            DlcHandlersEngine.ApplyMotiveForceAndAugments(techPriest, new List<ScoredAbilityCandidate> { drain, empower, augment });
            Assert.True(drain.Score > empower.Score);
            Assert.True(augment.Score > 50f);

            techPriest.MotiveForceStacks = 5;
            drain.Score = 50f;
            empower.Score = 50f;
            DlcHandlersEngine.ApplyMotiveForceAndAugments(techPriest, new List<ScoredAbilityCandidate> { drain, empower });
            Assert.True(empower.Score > drain.Score);
        }

        [Fact]
        public void ArchMilitantVersatility_RewardsSwitchingAttackCategory()
        {
            var burst = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "Burst", IsWeaponAbility = true, IsMelee = false, IsBurstOrAoe = true } };
            var melee = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "Slash", IsWeaponAbility = true, IsMelee = true, IsBurstOrAoe = false } };

            DlcHandlersEngine.ApplyArchMilitantVersatility(AttackCategory.BurstOrAoeRanged, new List<ScoredAbilityCandidate> { burst, melee });
            Assert.True(melee.Score > burst.Score);
        }
    }
}
