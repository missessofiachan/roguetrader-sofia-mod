using System.Collections.Generic;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Tests.Builders;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase4_UtilityBrainAndAutoBattlerTests
    {
        [Fact]
        public void RoleDetector_InfersAllRoles_AndRespectsManualOverride()
        {
            var settings = new CoreSettings();

            var tank = UnitBuilder.CreateLordCaptain();
            tank.PrimaryIsMelee = true;
            tank.Archetypes.Add("Vanguard");
            Assert.Equal(CombatRole.MeleeTank, RoleInferenceEngine.InferRole(tank, settings));

            var sniper = UnitBuilder.CreateCompanion("yrliet", "Yrliet");
            sniper.WeaponRange = 18;
            Assert.Equal(CombatRole.RangedSniper, RoleInferenceEngine.InferRole(sniper, settings));

            var officer = UnitBuilder.CreateCompanion("cassia", "Cassia");
            officer.Archetypes.Add("Officer");
            Assert.Equal(CombatRole.SupportOfficer, RoleInferenceEngine.InferRole(officer, settings));

            settings.PerUnitOverrides.Add(new UnitOverrideRecord { UnitKey = "yrliet", RoleOverride = CombatRole.PsykerHybrid });
            Assert.Equal(CombatRole.PsykerHybrid, RoleInferenceEngine.InferRole(sniper, settings));
        }

        [Fact]
        public void WeaponSetEvaluator_SwapsInMeleeOrWhenOutOfAmmo()
        {
            var ranged = UnitBuilder.CreateCompanion("argenta", "Argenta");
            ranged.PrimaryIsMelee = false;
            ranged.EngagedInMelee = true;
            ranged.HasMeleeBackupSet = true;
            Assert.True(WeaponSetEngine.ShouldSwapWeaponSet(ranged, out string reason1));
            Assert.Equal("EngagedInMelee", reason1);

            ranged.EngagedInMelee = false;
            ranged.PrimaryAmmo = 0;
            ranged.PrimaryMaxAmmo = 8;
            ranged.Ap = 1;
            ranged.ReloadApCost = 2;
            ranged.HasLoadedRangedBackupSet = true;
            Assert.True(WeaponSetEngine.ShouldSwapWeaponSet(ranged, out string reason2));
            Assert.Equal("OutOfAmmoSwap", reason2);
        }

        [Fact]
        public void PhasedTurnPlanner_PrioritizesEmergencyHeal_ThenBuffs_ThenLethalKills_WithholdsHeroicOnSingleWeakEnemy()
        {
            var settings = new CoreSettings { HealThresholdPercent = 65, HeroicActMinEnemies = 3 };
            var unit = UnitBuilder.CreateCompanion("u1", "Unit");
            unit.Abilities.Add(new AbilitySnapshot { Name = "Heal", IsHeal = true, TargetsAllies = true, ApCost = 1 });
            unit.Abilities.Add(new AbilitySnapshot { Name = "Exploit", IsBuffOrExploit = true, ApCost = 0 });
            unit.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, EstimatedDamage = 25, ApCost = 1 });
            unit.Abilities.Add(new AbilitySnapshot { Name = "FinestHour", IsHeroicAct = true, EstimatedDamage = 50, ApCost = 0 });

            var woundedAlly = UnitBuilder.CreateLordCaptain();
            woundedAlly.Hp = 40;
            var weakEnemy = UnitBuilder.CreateEnemy("e1", "Cultist", hp: 20);
            var fullEnemy = UnitBuilder.CreateEnemy("e2", "Traitor", hp: 80);

            // Stage 1: Heal wounded ally first
            var d1 = PhasedTurnEngine.PlanNext(unit, new List<UnitSnapshot> { unit, woundedAlly }, new List<UnitSnapshot> { weakEnemy, fullEnemy }, new List<TileSnapshot>(), settings);
            Assert.Equal(1, d1.Stage);
            Assert.Equal("Heal", d1.ActionName);

            // Stage 2: Pre-attack buff before firing
            woundedAlly.Hp = 100;
            var d2 = PhasedTurnEngine.PlanNext(unit, new List<UnitSnapshot> { unit, woundedAlly }, new List<UnitSnapshot> { weakEnemy, fullEnemy }, new List<TileSnapshot>(), settings);
            Assert.Equal(2, d2.Stage);
            Assert.Equal("Exploit", d2.ActionName);

            // Stage 4: Lethal kill on weakEnemy over fullEnemy, and Heroic Act withheld when < 3 enemies
            unit.Abilities.RemoveAll(a => a.IsBuffOrExploit);
            var d4 = PhasedTurnEngine.PlanNext(unit, new List<UnitSnapshot> { unit, woundedAlly }, new List<UnitSnapshot> { fullEnemy, weakEnemy }, new List<TileSnapshot>(), settings);
            Assert.Equal(4, d4.Stage);
            Assert.Equal("Shot", d4.ActionName);
            Assert.Equal("e1", d4.TargetId);
        }

        [Fact]
        public void OfficerExtraTurn_SpotlightsLordCaptainInSoloMode_PicksHighestDpsInAutoBattler()
        {
            var officer = UnitBuilder.CreateCompanion("officer", "Cassia");
            officer.Abilities.Add(new AbilitySnapshot { Name = "Bring It Down!", IsExtraTurn = true, ApCost = 2 });

            var mc = UnitBuilder.CreateLordCaptain();
            mc.Abilities.Add(new AbilitySnapshot { Name = "Pistol", IsWeaponAbility = true, EstimatedDamage = 15 });

            var argenta = UnitBuilder.CreateCompanion("argenta", "Argenta");
            argenta.Abilities.Add(new AbilitySnapshot { Name = "Heavy Bolter", IsWeaponAbility = true, EstimatedDamage = 60 });

            var allies = new List<UnitSnapshot> { officer, mc, argenta };
            var enemies = new List<UnitSnapshot> { UnitBuilder.CreateEnemy("e1", "Heretic") };

            var soloSettings = new CoreSettings { ActiveControlMode = ControlMode.SoloProtagonist };
            var soloDecision = PhasedTurnEngine.PlanNext(officer, allies, enemies, new List<TileSnapshot>(), soloSettings);
            Assert.Equal(mc.UniqueId, soloDecision.TargetId);

            var autoSettings = new CoreSettings { ActiveControlMode = ControlMode.FullAutoBattler };
            var autoDecision = PhasedTurnEngine.PlanNext(officer, allies, enemies, new List<TileSnapshot>(), autoSettings);
            Assert.Equal(argenta.UniqueId, autoDecision.TargetId);
        }
    }
}
