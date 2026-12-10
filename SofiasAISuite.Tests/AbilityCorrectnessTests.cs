using SofiasAISuite.Core.Brain;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Core.Synergy;
using System.Collections.Generic;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class AbilityCorrectnessTests
    {
        [Theory]
        [InlineData(40, 100, 5, true)]
        [InlineData(40, 100, 6, false)]
        [InlineData(100, 100, null, false)]
        public void HpCostMustBeKnownAndLeaveTheActorAtOrAboveTheFloor(
            int hp, int maxHp, int? cost, bool expected)
        {
            Assert.Equal(expected, AbilityCorrectnessGuard.CanPayHpCost(hp, maxHp, cost, 35));
        }

        [Theory]
        [InlineData("heal")]
        [InlineData("buff")]
        [InlineData("extra-turn")]
        public void UnsafeHpCostIsRejectedOutsideOffensiveScoring(string kind)
        {
            var actor = new UnitSnapshot { UniqueId = "actor", Hp = 40, MaxHp = 100, Ap = 1 };
            actor.Abilities.Add(new AbilitySnapshot
            {
                Name = "Unsafe", IsSelfDamage = true, SelfDamageCost = 6,
                IsHeal = kind == "heal", TargetsSelf = kind == "heal",
                IsBuffOrExploit = kind == "buff", IsExtraTurn = kind == "extra-turn"
            });
            var ally = new UnitSnapshot { UniqueId = "ally" };
            var enemy = new UnitSnapshot { UniqueId = "enemy" };
            BrainDecision decision = PhasedTurnEngine.PlanNext(
                actor, new List<UnitSnapshot> { actor, ally }, new List<UnitSnapshot> { enemy },
                new List<TileSnapshot>(), new CoreSettings());
            Assert.Equal("EndTurn", decision.Kind);
        }

        [Fact]
        public void HealingRequiresAValidTargetAndAnEffectThatAddressesThePatient()
        {
            var actor = new UnitSnapshot { UniqueId = "actor", Ap = 1 };
            actor.Abilities.Add(new AbilitySnapshot { Name = "Self heal", IsHeal = true, TargetsSelf = true });
            actor.Abilities.Add(new AbilitySnapshot { Name = "Ally heal", IsHeal = true, TargetsAllies = true });
            var patient = new UnitSnapshot { UniqueId = "patient", Hp = 100, FreshInjuries = 1 };
            var allies = new List<UnitSnapshot> { actor, patient };
            var enemies = new List<UnitSnapshot> { new UnitSnapshot { UniqueId = "enemy" } };
            var settings = new CoreSettings();

            BrainDecision decision = PhasedTurnEngine.PlanNext(actor, allies, enemies, new List<TileSnapshot>(), settings);
            Assert.Equal("EndTurn", decision.Kind);

            patient.Hp = 40;
            decision = PhasedTurnEngine.PlanNext(actor, allies, enemies, new List<TileSnapshot>(), settings);
            Assert.Equal("Ally heal", decision.ActionName);

            patient.Hp = 100;
            actor.Abilities.Add(new AbilitySnapshot { Name = "Remove injury", RemovesInjuries = true, TargetsAllies = true });
            decision = PhasedTurnEngine.PlanNext(actor, allies, enemies, new List<TileSnapshot>(), settings);
            Assert.Equal("Remove injury", decision.ActionName);
        }

        [Fact]
        public void AlreadyActiveAugmentAndUnderpoweredPayoffAreNotCast()
        {
            var actor = new UnitSnapshot { UniqueId = "actor", Ap = 2, MotiveForceStacks = 1 };
            actor.ActiveAugments.Add("Augment");
            actor.Abilities.Add(new AbilitySnapshot { Name = "Augment", IsAugmentAbility = true, TargetsSelf = true });
            actor.Abilities.Add(new AbilitySnapshot { Name = "Empower", IsMotiveEmpower = true, RangeTiles = 10 });
            actor.DistanceToEnemies["enemy"] = 5;
            var enemy = new UnitSnapshot { UniqueId = "enemy" };
            BrainDecision decision = PhasedTurnEngine.PlanNext(
                actor, new List<UnitSnapshot> { actor }, new List<UnitSnapshot> { enemy },
                new List<TileSnapshot>(), new CoreSettings());
            Assert.Equal("EndTurn", decision.Kind);
        }

        [Theory]
        [InlineData(0, 100)]
        [InlineData(20, 15)]
        public void PlannerSkipsArmorShredOnUnarmoredOrNearlyDeadEnemies(int armor, int hp)
        {
            var actor = new UnitSnapshot { UniqueId = "actor", Ap = 1 };
            actor.Abilities.Add(new AbilitySnapshot { Name = "Shred", IsBuffOrExploit = true, IsArmorShred = true, RangeTiles = 10 });
            actor.DistanceToEnemies["enemy"] = 5;
            var ally = new UnitSnapshot { UniqueId = "ally", WeaponRange = 10 };
            ally.Abilities.Add(new AbilitySnapshot { IsWeaponAbility = true, EstimatedDamage = 20 });
            ally.DistanceToEnemies["enemy"] = 5;
            var enemy = new UnitSnapshot { UniqueId = "enemy", Hp = hp, MaxHp = 100, Armor = armor };
            var squad = new SquadBlackboard();
            squad.SetRemainingActors(new[] { "ally" });

            BrainDecision decision = PhasedTurnEngine.PlanNext(
                actor, new List<UnitSnapshot> { actor, ally }, new List<UnitSnapshot> { enemy },
                new List<TileSnapshot>(), new CoreSettings(), squad: squad);

            Assert.Equal("EndTurn", decision.Kind);
        }

        [Fact]
        public void PlannerSkipsSetupWhenNobodyHasAUsableFollowUp()
        {
            var actor = new UnitSnapshot { UniqueId = "actor", Ap = 1 };
            actor.Abilities.Add(new AbilitySnapshot { Name = "Exploit", IsBuffOrExploit = true, IsExploitPrimer = true, RangeTiles = 10 });
            actor.DistanceToEnemies["enemy"] = 5;
            var enemy = new UnitSnapshot { UniqueId = "enemy" };
            var squad = new SquadBlackboard();
            squad.SetRemainingActors(System.Array.Empty<string>());

            BrainDecision decision = PhasedTurnEngine.PlanNext(
                actor, new List<UnitSnapshot> { actor }, new List<UnitSnapshot> { enemy },
                new List<TileSnapshot>(), new CoreSettings(), squad: squad);

            Assert.Equal("EndTurn", decision.Kind);
        }

        [Theory]
        [InlineData("setup-range")]
        [InlineData("setup-los")]
        [InlineData("ally-ammo")]
        [InlineData("ally-ap")]
        [InlineData("ally-los")]
        public void SetupRequiresReachableTargetAndUsableFutureAttack(string blockedBy)
        {
            var actor = new UnitSnapshot { UniqueId = "actor", Ap = 1 };
            actor.Abilities.Add(new AbilitySnapshot { Name = "Exploit", IsBuffOrExploit = true, IsExploitPrimer = true, RangeTiles = 10 });
            actor.DistanceToEnemies["enemy"] = blockedBy == "setup-range" ? 11 : 5;
            if (blockedBy == "setup-los") actor.EnemiesOutOfSight.Add("enemy");
            var ally = new UnitSnapshot { UniqueId = "ally", Ap = blockedBy == "ally-ap" ? 0 : 1, PrimaryAmmo = blockedBy == "ally-ammo" ? 0 : 1, WeaponRange = 10 };
            ally.Abilities.Add(new AbilitySnapshot { IsWeaponAbility = true, ApCost = 1, EstimatedDamage = 20 });
            ally.DistanceToEnemies["enemy"] = 5;
            if (blockedBy == "ally-los") ally.EnemiesOutOfSight.Add("enemy");
            var enemy = new UnitSnapshot { UniqueId = "enemy" };
            var squad = new SquadBlackboard();
            squad.SetRemainingActors(new[] { "ally" });

            BrainDecision decision = PhasedTurnEngine.PlanNext(
                actor, new List<UnitSnapshot> { actor, ally }, new List<UnitSnapshot> { enemy },
                new List<TileSnapshot>(), new CoreSettings(), squad: squad);

            Assert.Equal("EndTurn", decision.Kind);
        }

        [Theory]
        [InlineData(true, false, false, true, false)]
        [InlineData(false, true, true, false, false)]
        [InlineData(true, false, true, true, true)]
        [InlineData(false, true, false, true, true)]
        public void HealingMustAddressAnActualPatientNeed(
            bool healsHp, bool healsWounds, bool missingHp, bool wounds, bool expected)
        {
            Assert.Equal(expected, AbilityCorrectnessGuard.HelpsPatient(healsHp, healsWounds, missingHp, wounds));
        }

        [Theory]
        [InlineData(true, 1, false, true)]
        [InlineData(true, 0, false, false)]
        [InlineData(false, 3, false, false)]
        [InlineData(true, 3, true, false)]
        public void DuplicateBuffIsOnlyRejectedWhenItCannotHaveOtherEffects(
            bool ignoresDuplicate, int rounds, bool otherEffects, bool expected)
        {
            Assert.Equal(expected, AbilityCorrectnessGuard.IsRedundantBuff(ignoresDuplicate, rounds, otherEffects));
        }
    }
}
