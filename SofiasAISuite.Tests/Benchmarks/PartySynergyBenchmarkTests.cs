using System.Linq;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using Xunit;

namespace SofiasAISuite.Tests.Benchmarks
{
    public class PartySynergyBenchmarkTests
    {
        [Fact]
        public void OfficerRoutesBuffAndExtraTurnToBurstPayoffInAutoBattler()
        {
            HeadlessCombatSimulator arena = CreateSpotlightArena(ControlMode.FullAutoBattler, captainReady: false);

            arena.RunSequentialRound();

            Assert.Collection(arena.ActionLog,
                action => { Assert.Equal("Inspire", action.AbilityName); Assert.Equal("burst", action.TargetId); },
                action => { Assert.Equal("Extra Turn", action.AbilityName); Assert.Equal("burst", action.TargetId); },
                action => { Assert.Equal("Burst", action.AbilityName); Assert.Equal("burst", action.UnitId); });
            Assert.All(arena.Enemies, enemy => Assert.False(enemy.IsAlive));
        }

        [Fact]
        public void OfficerPrioritizesReadyLordCaptainInSoloModeWithoutPlayingTheirTurn()
        {
            HeadlessCombatSimulator arena = CreateSpotlightArena(ControlMode.SoloProtagonist, captainReady: true);

            arena.RunSequentialRound();

            Assert.Equal("captain", arena.ActionLog[0].TargetId);
            Assert.Equal("captain", arena.ActionLog[1].TargetId);
            Assert.DoesNotContain(arena.ActionLog, action => action.UnitId == "captain");
        }

        [Theory]
        [InlineData("ammo")]
        [InlineData("range")]
        [InlineData("sight")]
        public void SpotlightDoesNotPreferCaptainWithoutAnImmediatelyUsableWeapon(string blockedBy)
        {
            HeadlessCombatSimulator arena = CreateSpotlightArena(ControlMode.SoloProtagonist, captainReady: true);
            UnitSnapshot captain = arena.Party.Single(unit => unit.UniqueId == "captain");
            if (blockedBy == "ammo") captain.PrimaryAmmo = 0;
            if (blockedBy == "range")
                foreach (UnitSnapshot enemy in arena.Enemies) captain.DistanceToEnemies[enemy.UniqueId] = 100;
            if (blockedBy == "sight")
                foreach (UnitSnapshot enemy in arena.Enemies) captain.EnemiesOutOfSight.Add(enemy.UniqueId);

            arena.RunSequentialRound();

            Assert.Equal("burst", arena.ActionLog[0].TargetId);
            Assert.Equal("burst", arena.ActionLog[1].TargetId);
        }

        [Fact]
        public void SpotlightDoesNotSpendAnActionWhenNoAllyHasAnAvailableAttack()
        {
            HeadlessCombatSimulator arena = CreateSpotlightArena(ControlMode.FullAutoBattler, captainReady: false);
            arena.Party.Single(unit => unit.UniqueId == "burst").PrimaryAmmo = 0;

            arena.RunSequentialRound();

            Assert.Empty(arena.ActionLog);
        }

        [Fact]
        public void OperativePrimesAndShredsHighArmorTargetForSniper()
        {
            var arena = new HeadlessCombatSimulator();
            var operative = new UnitSnapshot { UniqueId = "operative", Ap = 2 };
            operative.Abilities.Add(new AbilitySnapshot { Name = "Exploit", IsBuffOrExploit = true, IsExploitPrimer = true, ApCost = 1, RangeTiles = 12 });
            operative.Abilities.Add(new AbilitySnapshot { Name = "Shred", IsBuffOrExploit = true, IsArmorShred = true, ApCost = 1, RangeTiles = 12 });
            var sniper = new UnitSnapshot { UniqueId = "sniper", Ap = 1, WeaponRange = 20 };
            sniper.Abilities.Add(new AbilitySnapshot { Name = "Sniper Shot", IsWeaponAbility = true, ApCost = 1, EstimatedDamage = 100 });
            var cultist = new UnitSnapshot { UniqueId = "cultist", Hp = 10, MaxHp = 10 };
            var elite = new UnitSnapshot { UniqueId = "elite", Hp = 80, MaxHp = 80, Armor = 60, IsBossOrMiniBoss = true };
            sniper.DistanceToEnemies["cultist"] = 10;
            sniper.DistanceToEnemies["elite"] = 10;
            operative.DistanceToEnemies["cultist"] = 10;
            operative.DistanceToEnemies["elite"] = 10;
            arena.Party.Add(operative);
            arena.Party.Add(sniper);
            arena.Enemies.Add(cultist);
            arena.Enemies.Add(elite);
            arena.SetRule("operative", "Exploit", new ArenaActionRule { ExploitStacks = 4 });
            arena.SetRule("operative", "Shred", new ArenaActionRule { ArmorReduction = 40 });
            arena.SetRule("sniper", "Sniper Shot", new ArenaActionRule());

            arena.RunSequentialRound();

            Assert.Collection(arena.ActionLog,
                action => { Assert.Equal("Exploit", action.AbilityName); Assert.Equal("elite", action.TargetId); },
                action => { Assert.Equal("Shred", action.AbilityName); Assert.Equal("elite", action.TargetId); },
                action => { Assert.Equal("Sniper Shot", action.AbilityName); Assert.Equal("elite", action.TargetId); });
            Assert.Equal(4, elite.ExploitStacks);
            Assert.Equal(20, elite.Armor);
            Assert.False(elite.IsAlive);
            Assert.True(cultist.IsAlive);
        }

        [Fact]
        public void DotPrimerEnablesDetonationWithoutCrossingHpFloor()
        {
            var arena = new HeadlessCombatSimulator();
            var primer = new UnitSnapshot { UniqueId = "primer", Ap = 1, WeaponRange = 10 };
            primer.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, ApCost = 1, EstimatedDamage = 10 });
            primer.Abilities.Add(new AbilitySnapshot
            {
                Name = "Burning", IsDotApplicator = true, DotStacksApplied = 3,
                ApCost = 1, RangeTiles = 10, EstimatedDamage = 5
            });
            var executioner = new UnitSnapshot { UniqueId = "executioner", Hp = 40, MaxHp = 100, Ap = 1, WeaponRange = 10 };
            executioner.Abilities.Add(new AbilitySnapshot
            {
                Name = "Unsafe strike", IsWeaponAbility = true, IsSelfDamage = true, SelfDamageCost = 10,
                ApCost = 1, EstimatedDamage = 200
            });
            executioner.Abilities.Add(new AbilitySnapshot
            {
                Name = "Detonate", IsDotDetonator = true, DotDamagePerStack = 15,
                ApCost = 1, RangeTiles = 10, EstimatedDamage = 10
            });
            var enemy = new UnitSnapshot { UniqueId = "brute", Hp = 120, MaxHp = 120, IsBossOrMiniBoss = true };
            primer.DistanceToEnemies["brute"] = 5;
            executioner.DistanceToEnemies["brute"] = 5;
            arena.Party.Add(primer);
            arena.Party.Add(executioner);
            arena.Enemies.Add(enemy);
            arena.SetRule("primer", "Shot", new ArenaActionRule());
            arena.SetRule("primer", "Burning", new ArenaActionRule());
            arena.SetRule("executioner", "Unsafe strike", new ArenaActionRule());
            arena.SetRule("executioner", "Detonate", new ArenaActionRule());

            arena.RunSequentialRound();

            Assert.Collection(arena.ActionLog,
                action => Assert.Equal("Burning", action.AbilityName),
                action => Assert.Equal("Detonate", action.AbilityName));
            Assert.Equal(40, executioner.Hp);
            Assert.Equal(60, enemy.Hp);
            Assert.Equal(0, enemy.ActiveDotStacks);
        }

        [Fact]
        public void MotiveDrainThenAugmentEnablesEmpoweredAttack()
        {
            var arena = new HeadlessCombatSimulator();
            var actor = new UnitSnapshot { UniqueId = "tech", Ap = 3, MotiveForceStacks = 1 };
            actor.ActiveAugments.Add("existing-ferrum-buff");
            actor.Abilities.Add(new AbilitySnapshot
            {
                Name = "Drain", IsMotiveDrain = true, TargetsEnemies = true, MotiveForceDelta = 3,
                RangeTiles = 10, ApCost = 1, EstimatedDamage = 0
            });
            actor.Abilities.Add(new AbilitySnapshot
            {
                Name = "Augment", IsAugmentAbility = true, TargetsSelf = true, ApCost = 1
            });
            actor.Abilities.Add(new AbilitySnapshot
            {
                Name = "Empower", IsMotiveEmpower = true, MotiveForceDelta = -4,
                RangeTiles = 10, ApCost = 1, EstimatedDamage = 45
            });
            var enemy = new UnitSnapshot { UniqueId = "enemy", Hp = 50, MaxHp = 50 };
            actor.DistanceToEnemies["enemy"] = 5;
            arena.Party.Add(actor);
            arena.Enemies.Add(enemy);
            arena.SetRule("tech", "Drain", new ArenaActionRule());
            arena.SetRule("tech", "Augment", new ArenaActionRule { ActivatesAugment = true, DamageBonus = 5 });
            arena.SetRule("tech", "Empower", new ArenaActionRule());

            arena.RunSequentialRound();

            Assert.Collection(arena.ActionLog,
                action => Assert.Equal("Drain", action.AbilityName),
                action => Assert.Equal("Augment", action.AbilityName),
                action => Assert.Equal("Empower", action.AbilityName));
            Assert.Equal(0, actor.MotiveForceStacks);
            Assert.Contains("Augment", actor.ActiveAugments);
            Assert.False(enemy.IsAlive);
        }

        [Fact]
        public void PsychicTrailAndFlareRespectVeilAndFriendlyFire()
        {
            HeadlessCombatSimulator arena = CreatePsychicArena(14, includeStabilizer: true, unsafeFlare: false);

            arena.RunSequentialRound();

            Assert.Collection(arena.ActionLog,
                action => { Assert.Equal("Stabilize", action.AbilityName); Assert.Equal(11, action.VeilAfter); },
                action => { Assert.Equal("Trail", action.AbilityName); Assert.Equal(13, action.VeilAfter); },
                action => { Assert.Equal("Flare", action.AbilityName); Assert.Equal(15, action.VeilAfter); });
            Assert.All(arena.Enemies, enemy => Assert.False(enemy.IsAlive));
            Assert.Equal(100, arena.Party[0].Hp);
        }

        [Theory]
        [InlineData(14, false)]
        [InlineData(0, true)]
        public void PsychicSetupIsSkippedIfVeilOrFriendlyFirePreventsFollowup(int veil, bool unsafeFlare)
        {
            HeadlessCombatSimulator arena = CreatePsychicArena(veil, includeStabilizer: false, unsafeFlare: unsafeFlare);
            arena.RunSequentialRound();
            Assert.Empty(arena.ActionLog);
            Assert.All(arena.Enemies, enemy => Assert.True(enemy.IsAlive));
        }

        [Fact]
        public void PsychicTrailRequiresVerifiedGeometryAndMustAffectItsTarget()
        {
            HeadlessCombatSimulator arena = CreatePsychicArena(0, includeStabilizer: false, unsafeFlare: false);
            AbilitySnapshot trail = arena.Party[0].Abilities.Single(a => a.IsPsychicTrail);
            trail.FriendlyFireChecked = false;
            arena.RunSequentialRound();
            Assert.Empty(arena.ActionLog);

            trail.FriendlyFireChecked = true;
            trail.AffectedEnemyIds.Clear();
            arena.RunSequentialRound();
            Assert.Empty(arena.ActionLog);
        }

        [Fact]
        public void CriticalCaptainReceivesTheLastEquippedMedkitDuringCombat()
        {
            var arena = new HeadlessCombatSimulator();
            arena.Settings.ActiveControlMode = ControlMode.FullAutoBattler;
            arena.Settings.KeepReserveMedkits = 1;
            var captain = new UnitSnapshot
            {
                UniqueId = "captain", IsMainCharacter = true, Hp = 22, FreshInjuries = 1,
                ActiveWeaponIndex = 0, PrimaryAmmo = 0, PrimaryMaxAmmo = 8
            };
            var medic = new UnitSnapshot { UniqueId = "medic", Ap = 2, ActiveWeaponIndex = 0, PrimaryAmmo = 2, PrimaryMaxAmmo = 6 };
            medic.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, EstimatedDamage = 100, ApCost = 1 });
            medic.EquippedWeapons.Add(new WeaponAmmoSnapshot { CurrentAmmo = 2, MaxAmmo = 6 });
            medic.EquippedWeapons.Add(new WeaponAmmoSnapshot { IsMelee = true, CurrentAmmo = 0, MaxAmmo = 1 });
            captain.EquippedWeapons.Add(new WeaponAmmoSnapshot { CurrentAmmo = 0, MaxAmmo = 8 });
            captain.EquippedWeapons.Add(new WeaponAmmoSnapshot { CurrentAmmo = 0, MaxAmmo = 4 });
            var kit = new BeltItemSnapshot
            {
                Id = "kit", Name = "Medkit", Category = BeltCategory.HealAlly,
                HealsHp = true, RemovesInjuries = true, RemainingUses = 1
            };
            medic.Items.Add(kit);
            arena.Party.Add(medic);
            arena.Party.Add(captain);
            arena.Enemies.Add(new UnitSnapshot { UniqueId = "enemy" });
            arena.SetRule("medic", "Medkit", new ArenaActionRule { Healing = 50 });
            arena.SetRule("medic", "Shot", new ArenaActionRule());

            arena.RunSequentialRound();
            Assert.True(arena.IsPaused);
            Assert.Empty(arena.ActionLog);
            Assert.Throws<System.InvalidOperationException>(() => arena.ReloadAfterCombat());
            arena.Resume();
            arena.RunSequentialRound();

            Assert.Equal(2, arena.ActionLog.Count);
            ArenaAction action = arena.ActionLog[0];
            Assert.Equal("captain", action.TargetId);
            Assert.Equal("Medkit", action.AbilityName);
            Assert.Equal(1, action.ApAfter);
            Assert.Equal(72, captain.Hp);
            Assert.Equal(0, captain.FreshInjuries);
            Assert.Equal(0, kit.RemainingUses);
            Assert.Equal("Shot", arena.ActionLog[1].AbilityName);
            Assert.Equal(3, arena.ReloadAfterCombat());
            Assert.Equal(6, medic.EquippedWeapons[0].CurrentAmmo);
            Assert.Equal(6, medic.PrimaryAmmo);
            Assert.Equal(0, medic.EquippedWeapons[1].CurrentAmmo);
            Assert.Equal(8, captain.EquippedWeapons[0].CurrentAmmo);
            Assert.Equal(8, captain.PrimaryAmmo);
            Assert.Equal(4, captain.EquippedWeapons[1].CurrentAmmo);
        }

        [Theory]
        [InlineData(true, 50)]
        [InlineData(false, 22)]
        public void CombatTriageNeverConsumesTheReservedKitWithoutEmergencyOrFromBackpack(bool equipped, int hp)
        {
            var arena = new HeadlessCombatSimulator();
            arena.Settings.ActiveControlMode = ControlMode.FullAutoBattler;
            var medic = new UnitSnapshot { UniqueId = "medic", Ap = 1 };
            medic.Items.Add(new BeltItemSnapshot
            {
                Id = "kit", Name = "Medkit", Category = BeltCategory.HealAlly, HealsHp = true,
                RemainingUses = 1, IsEquippedInBelt = equipped
            });
            arena.Party.Add(medic);
            arena.Party.Add(new UnitSnapshot { UniqueId = "captain", IsMainCharacter = true, Hp = hp });
            arena.Enemies.Add(new UnitSnapshot { UniqueId = "enemy" });

            arena.RunSequentialRound();
            if (arena.IsPaused)
            {
                arena.Resume();
                arena.RunSequentialRound();
            }

            Assert.Empty(arena.ActionLog);
            Assert.Equal(1, medic.Items[0].RemainingUses);
        }

        [Fact]
        public void SingleDispatchWaveOrdersShredBeforePayoffsAndSplitsInFlightKills()
        {
            var arena = new HeadlessCombatSimulator();
            arena.Settings.ActiveControlMode = ControlMode.FullAutoBattler;
            arena.Settings.ActiveWaveMode = WaveMode.ModeB_SideBasedAllParty;
            var burst = new UnitSnapshot { UniqueId = "burst", Ap = 1 };
            var burstAttack = new AbilitySnapshot
            {
                Name = "Burst", IsWeaponAbility = true, IsBurstOrAoe = true,
                FriendlyFireChecked = true, EstimatedDamage = 30
            };
            burstAttack.AffectedEnemyIds.Add("cultist-1");
            burst.Abilities.Add(burstAttack);
            var sniper = new UnitSnapshot { UniqueId = "sniper", Ap = 1 };
            sniper.Abilities.Add(new AbilitySnapshot { Name = "Sniper", IsWeaponAbility = true, EstimatedDamage = 30 });
            var primer = new UnitSnapshot { UniqueId = "primer", Ap = 1 };
            primer.Abilities.Add(new AbilitySnapshot { Name = "Shred", IsBuffOrExploit = true, IsArmorShred = true, RangeTiles = 10 });
            primer.DistanceToEnemies["elite"] = 5;
            var first = new UnitSnapshot { UniqueId = "cultist-1", Hp = 30, MaxHp = 30 };
            var second = new UnitSnapshot { UniqueId = "cultist-2", Hp = 30, MaxHp = 30 };
            var elite = new UnitSnapshot { UniqueId = "elite", Hp = 150, MaxHp = 150, Armor = 60, IsBossOrMiniBoss = true };
            burst.DistanceToEnemies["elite"] = 5;
            sniper.DistanceToEnemies["elite"] = 5;
            burst.DistanceToEnemies["cultist-1"] = 5;
            sniper.DistanceToEnemies["cultist-1"] = 5;
            sniper.DistanceToEnemies["cultist-2"] = 5;
            arena.Party.Add(burst);
            arena.Party.Add(sniper);
            arena.Party.Add(primer);
            arena.Enemies.Add(first);
            arena.Enemies.Add(second);
            arena.Enemies.Add(elite);
            arena.SetRule("burst", "Burst", new ArenaActionRule());
            arena.SetRule("sniper", "Sniper", new ArenaActionRule());
            arena.SetRule("primer", "Shred", new ArenaActionRule { ArmorReduction = 30 });

            arena.RunSingleDispatchWave();

            Assert.Collection(arena.ActionLog,
                action => { Assert.Equal("Shred", action.AbilityName); Assert.InRange(action.DispatchMilliseconds, 0, 150); },
                action => { Assert.Equal("cultist-1", action.TargetId); Assert.InRange(action.DispatchMilliseconds, 250, 450); },
                action => { Assert.Equal("cultist-2", action.TargetId); Assert.InRange(action.DispatchMilliseconds, 250, 450); });
            Assert.False(first.IsAlive);
            Assert.False(second.IsAlive);
            Assert.Equal(30, elite.Armor);
        }

        [Fact]
        public void SingleDispatchWaveHonorsCriticalPauseUntilResumed()
        {
            var arena = new HeadlessCombatSimulator();
            arena.Settings.ActiveControlMode = ControlMode.FullAutoBattler;
            arena.Settings.ActiveWaveMode = WaveMode.ModeB_SideBasedAllParty;
            arena.Party.Add(new UnitSnapshot { UniqueId = "captain", IsMainCharacter = true, Hp = 22 });
            var shooter = new UnitSnapshot { UniqueId = "shooter", Ap = 1 };
            shooter.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, EstimatedDamage = 30 });
            arena.Party.Add(shooter);
            arena.Enemies.Add(new UnitSnapshot { UniqueId = "enemy", Hp = 30, MaxHp = 30 });
            arena.SetRule("shooter", "Shot", new ArenaActionRule());

            arena.RunSingleDispatchWave();
            Assert.True(arena.IsPaused);
            Assert.Empty(arena.ActionLog);
            arena.Resume();
            arena.RunSingleDispatchWave();
            Assert.Single(arena.ActionLog);
        }

        [Fact]
        public void FamiliarFollowsDisabledOwnerUnlessInheritanceIsOff()
        {
            var arena = new HeadlessCombatSimulator();
            arena.Settings.ActiveControlMode = ControlMode.CustomPerUnit;
            arena.Settings.PerUnitOverrides.Add(new UnitOverrideRecord { UnitKey = "owner", AiEnabled = false });
            arena.Settings.PerUnitOverrides.Add(new UnitOverrideRecord { UnitKey = "familiar", AiEnabled = true });
            var owner = new UnitSnapshot { UniqueId = "owner", IsMaster = true };
            var familiar = new UnitSnapshot { UniqueId = "familiar", IsPet = true, MasterUnitId = "owner", Ap = 1 };
            familiar.Abilities.Add(new AbilitySnapshot { Name = "Attack", IsWeaponAbility = true, EstimatedDamage = 30 });
            arena.Party.Add(owner);
            arena.Party.Add(familiar);
            arena.Enemies.Add(new UnitSnapshot { UniqueId = "enemy", Hp = 30, MaxHp = 30 });
            arena.SetRule("familiar", "Attack", new ArenaActionRule());

            arena.RunSequentialRound();
            Assert.Empty(arena.ActionLog);
            arena.Settings.FamiliarsInheritOwnerAiToggle = false;
            arena.RunSequentialRound();
            Assert.Equal("familiar", Assert.Single(arena.ActionLog).UnitId);
        }

        [Fact]
        public void PullCreatesAZeroFriendlyFireClusterForTheFollowingBurst()
        {
            HeadlessCombatSimulator arena = CreatePullArena();

            arena.RunSequentialRound();

            Assert.Collection(arena.ActionLog,
                action => { Assert.Equal("Pull", action.AbilityName); Assert.Equal("enemy-2", action.TargetId); },
                action => { Assert.Equal("Burst", action.AbilityName); Assert.Equal("enemy-1", action.TargetId); });
            Assert.All(arena.Enemies, enemy => Assert.False(enemy.IsAlive));
            Assert.All(arena.Party, ally => Assert.Equal(100, ally.Hp));
            Assert.Equal((3, 0), (arena.Enemies[0].GridX, arena.Enemies[0].GridY));
            Assert.Equal((4, 0), (arena.Enemies[1].GridX, arena.Enemies[1].GridY));
            Assert.Equal((4, 1), (arena.Enemies[2].GridX, arena.Enemies[2].GridY));
            Assert.True(arena.AveragePlanningMillisecondsPerTurn < 15);
        }

        [Fact]
        public void PullDoesNotAssumeUnknownFriendlyGeometryIsSafe()
        {
            HeadlessCombatSimulator arena = CreatePullArena();
            arena.Party.Single(u => u.UniqueId == "shooter").HasGridPosition = false;

            arena.RunSequentialRound();

            Assert.DoesNotContain(arena.ActionLog, action => action.AbilityName == "Pull" || action.AbilityName == "Burst");
            Assert.All(arena.Enemies, enemy => Assert.True(enemy.IsAlive));
        }

        [Theory]
        [InlineData("ammo")]
        [InlineData("range")]
        [InlineData("sight")]
        [InlineData("friendly")]
        public void PullRequiresAnAvailableSafeFollowup(string blockedBy)
        {
            HeadlessCombatSimulator arena = CreatePullArena();
            UnitSnapshot shooter = arena.Party.Single(u => u.UniqueId == "shooter");
            if (blockedBy == "ammo") shooter.PrimaryAmmo = 0;
            if (blockedBy == "range") shooter.Abilities.Single().RangeTiles = 1;
            if (blockedBy == "sight")
                foreach (UnitSnapshot enemy in arena.Enemies) shooter.EnemiesOutOfSight.Add(enemy.UniqueId);
            if (blockedBy == "friendly")
                arena.Party.Add(new UnitSnapshot { UniqueId = "bystander", Ap = 0, HasGridPosition = true, GridX = 3, GridY = 1 });

            arena.RunSequentialRound();

            Assert.DoesNotContain(arena.ActionLog, action => action.AbilityName == "Pull");
            Assert.All(arena.Party, ally => Assert.Equal(100, ally.Hp));
        }

        private static HeadlessCombatSimulator CreatePullArena()
        {
            var arena = new HeadlessCombatSimulator();
            var caster = new UnitSnapshot { UniqueId = "caster", Ap = 1, HasGridPosition = true, GridX = 0, GridY = 0 };
            caster.Abilities.Add(new AbilitySnapshot
            {
                Name = "Pull", IsPull = true, TargetsEnemies = true, AreaRadius = 2,
                PullDistance = 2, RangeTiles = 10, ApCost = 1
            });
            caster.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, EstimatedDamage = 5, ApCost = 1 });
            var shooter = new UnitSnapshot { UniqueId = "shooter", Ap = 1, HasGridPosition = true, GridX = 0, GridY = 5, WeaponRange = 10 };
            shooter.Abilities.Add(new AbilitySnapshot
            {
                Name = "Burst", IsWeaponAbility = true, IsBurstOrAoe = true,
                AreaRadius = 1, RangeTiles = 10, EstimatedDamage = 30, ApCost = 1
            });
            int[] y = { -2, 0, 2 };
            for (int i = 0; i < y.Length; i++)
            {
                string id = $"enemy-{i + 1}";
                arena.Enemies.Add(new UnitSnapshot { UniqueId = id, Hp = 30, MaxHp = 30, HasGridPosition = true, GridX = 5, GridY = y[i] });
                caster.DistanceToEnemies[id] = 5;
                shooter.DistanceToEnemies[id] = 7;
            }
            arena.Party.Add(caster);
            arena.Party.Add(shooter);
            arena.SetRule("caster", "Pull", new ArenaActionRule());
            arena.SetRule("caster", "Shot", new ArenaActionRule());
            arena.SetRule("shooter", "Burst", new ArenaActionRule());
            return arena;
        }

        private static HeadlessCombatSimulator CreatePsychicArena(int veil, bool includeStabilizer, bool unsafeFlare)
        {
            var arena = new HeadlessCombatSimulator();
            arena.SetVeilDegradation(veil);
            var psyker = new UnitSnapshot { UniqueId = "psyker", Ap = 3, WeaponRange = 10 };
            if (includeStabilizer)
            {
                psyker.Abilities.Add(new AbilitySnapshot
                {
                    Name = "Stabilize", IsVeilStabilizer = true, TargetsSelf = true, VeilChange = -3, ApCost = 1
                });
                arena.SetRule("psyker", "Stabilize", new ArenaActionRule());
            }
            var trail = new AbilitySnapshot
            {
                Name = "Trail", IsPsychicTrail = true, IsPsyker = true, TargetsEnemies = true,
                IsBurstOrAoe = true, FriendlyFireChecked = true, RangeTiles = 10, VeilChange = 2, ApCost = 1
            };
            var flare = new AbilitySnapshot
            {
                Name = "Flare", IsPsychicFlare = true, IsPsyker = true,
                IsBurstOrAoe = true, FriendlyFireChecked = true, RangeTiles = 10, VeilChange = 2, ApCost = 1, EstimatedDamage = 20
            };
            if (unsafeFlare) flare.AffectedPartyIds.Add("psyker");
            psyker.Abilities.Add(trail);
            psyker.Abilities.Add(flare);
            for (int i = 0; i < 3; i++)
            {
                string id = $"enemy-{i}";
                arena.Enemies.Add(new UnitSnapshot { UniqueId = id, Hp = 20, MaxHp = 20 });
                psyker.DistanceToEnemies[id] = 5;
                trail.AffectedEnemyIds.Add(id);
                flare.AffectedEnemyIds.Add(id);
            }
            arena.Party.Add(psyker);
            arena.SetRule("psyker", "Trail", new ArenaActionRule());
            arena.SetRule("psyker", "Flare", new ArenaActionRule());
            return arena;
        }

        private static HeadlessCombatSimulator CreateSpotlightArena(ControlMode mode, bool captainReady)
        {
            var arena = new HeadlessCombatSimulator();
            arena.Settings.ActiveControlMode = mode;
            var officer = new UnitSnapshot { UniqueId = "officer", Ap = 2 };
            officer.Abilities.Add(new AbilitySnapshot { Name = "Inspire", IsBuffOrExploit = true, TargetsAllies = true, ApCost = 1 });
            officer.Abilities.Add(new AbilitySnapshot { Name = "Extra Turn", IsExtraTurn = true, ApCost = 1 });
            var captain = new UnitSnapshot
            {
                UniqueId = "captain", IsMainCharacter = true, Ap = 1, PrimaryMaxAmmo = 6,
                PrimaryAmmo = captainReady ? 6 : 0, WeaponRange = 10
            };
            captain.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, ApCost = 1, EstimatedDamage = 18 });
            var burst = new UnitSnapshot { UniqueId = "burst", Ap = 1, PrimaryMaxAmmo = 4, PrimaryAmmo = 4, WeaponRange = 12 };
            var burstAbility = new AbilitySnapshot { Name = "Burst", IsWeaponAbility = true, IsBurstOrAoe = true, FriendlyFireChecked = true, ApCost = 1, EstimatedDamage = 25 };
            burst.Abilities.Add(burstAbility);
            for (int i = 0; i < 4; i++)
            {
                string id = $"enemy-{i}";
                arena.Enemies.Add(new UnitSnapshot { UniqueId = id, Hp = 40, MaxHp = 40 });
                captain.DistanceToEnemies[id] = captainReady ? 8 : 20;
                burst.DistanceToEnemies[id] = 8;
                burstAbility.AffectedEnemyIds.Add(id);
            }
            arena.Party.Add(officer);
            arena.Party.Add(captain);
            arena.Party.Add(burst);
            arena.SetRule("officer", "Inspire", new ArenaActionRule { DamageBonus = 20 });
            arena.SetRule("officer", "Extra Turn", new ArenaActionRule { ExtraTurnAp = 1 });
            arena.SetRule("captain", "Shot", new ArenaActionRule());
            arena.SetRule("burst", "Burst", new ArenaActionRule());
            return arena;
        }

        [Fact]
        public void SequentialBaselineUsesCorePlannerAndRecordsCostsAndArmor()
        {
            var arena = new HeadlessCombatSimulator();
            var medic = new UnitSnapshot { UniqueId = "medic", Name = "Medic", Ap = 2, Hp = 40 };
            medic.Abilities.Add(new AbilitySnapshot { Name = "Heal", IsHeal = true, TargetsSelf = true, ApCost = 1 });
            var shooter = new UnitSnapshot { UniqueId = "shooter", Name = "Shooter", Ap = 2 };
            shooter.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, ApCost = 1, EstimatedDamage = 30 });
            var enemy = new UnitSnapshot { UniqueId = "enemy", Name = "Enemy", Hp = 25, MaxHp = 25 };
            arena.Party.Add(medic);
            arena.Party.Add(shooter);
            arena.Enemies.Add(enemy);
            arena.SetRule("medic", "Heal", new ArenaActionRule { Healing = 20 });
            arena.SetRule("shooter", "Shot", new ArenaActionRule { UsesPerTurn = 2 });
            arena.SetArmor("enemy", 5);

            arena.RunSequentialRound();

            Assert.Collection(arena.ActionLog,
                action =>
                {
                    Assert.Equal("Heal", action.AbilityName);
                    Assert.Equal("medic", action.TargetId);
                    Assert.Equal(2, action.ApBefore);
                    Assert.Equal(1, action.ApAfter);
                },
                action =>
                {
                    Assert.Equal("Shot", action.AbilityName);
                    Assert.Equal("enemy", action.TargetId);
                    Assert.Equal(2, action.ApBefore);
                    Assert.Equal(1, action.ApAfter);
                });
            Assert.Equal(60, medic.Hp);
            Assert.False(enemy.IsAlive);
        }

        [Fact]
        public void SequentialSquadFocusesTheHigherPriorityLiveThreat()
        {
            var arena = new HeadlessCombatSimulator();
            for (int i = 0; i < 2; i++)
            {
                string id = $"shooter-{i}";
                var shooter = new UnitSnapshot { UniqueId = id, Ap = 1 };
                shooter.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, ApCost = 1, EstimatedDamage = 10 });
                arena.Party.Add(shooter);
                arena.SetRule(id, "Shot", new ArenaActionRule());
            }
            var ordinary = new UnitSnapshot { UniqueId = "ordinary", Hp = 100, MaxHp = 100 };
            var boss = new UnitSnapshot { UniqueId = "boss", Hp = 100, MaxHp = 100, IsBossOrMiniBoss = true };
            arena.Enemies.Add(ordinary);
            arena.Enemies.Add(boss);

            arena.RunSequentialRound();

            Assert.Equal(2, arena.ActionLog.Count);
            Assert.All(arena.ActionLog, action => Assert.Equal("boss", action.TargetId));
            Assert.Equal(80, boss.Hp);
            Assert.Equal(100, ordinary.Hp);
        }

        [Fact]
        public void BaselinePlanningLatencyIsBelowRequestedLimit()
        {
            var arena = new HeadlessCombatSimulator();
            arena.Settings.MaxActionsPerTurn = 1;
            arena.Enemies.Add(new UnitSnapshot { UniqueId = "enemy", Hp = 10000, MaxHp = 10000 });
            for (int i = 0; i < 100; i++)
            {
                string id = $"unit-{i}";
                var unit = new UnitSnapshot { UniqueId = id, Ap = 1 };
                unit.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, ApCost = 1, EstimatedDamage = 1 });
                arena.Party.Add(unit);
                arena.SetRule(id, "Shot", new ArenaActionRule());
            }

            arena.RunSequentialRound();

            Assert.Equal(100, arena.ActionLog.Count);
            Assert.True(arena.AveragePlanningMillisecondsPerTurn < 15);
        }
    }
}
