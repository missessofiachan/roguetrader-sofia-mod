using System.Collections.Generic;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Tests.Builders;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class EdgeCaseAndRegressionTests
    {
        // ---------- Control ----------
        [Fact]
        public void Control_DeadOrNonPartyUnits_NeverAiControlled()
        {
            var s = new CoreSettings { ActiveControlMode = ControlMode.FullAutoBattler };
            var dead = UnitBuilder.CreateCompanion("d", "Dead");
            dead.IsAlive = false;
            var enemy = UnitBuilder.CreateEnemy("e", "Enemy");

            Assert.False(ControlEvaluator.ShouldAiControl(dead, s, false, false));
            Assert.False(ControlEvaluator.ShouldAiControl(enemy, s, false, false));
        }

        [Fact]
        public void Control_GlobalKillSwitch_DisablesEveryone()
        {
            var s = new CoreSettings { ActiveControlMode = ControlMode.FullAutoBattler, GlobalAiEnabled = false };
            Assert.False(ControlEvaluator.ShouldAiControl(UnitBuilder.CreateCompanion("a", "A"), s, false, false));
        }

        [Fact]
        public void CustomPerUnit_NoOverride_DefaultsCompanionOn_LordCaptainOff()
        {
            var s = new CoreSettings { ActiveControlMode = ControlMode.CustomPerUnit };
            Assert.True(ControlEvaluator.ShouldAiControl(UnitBuilder.CreateCompanion("a", "A"), s, false, false));
            Assert.False(ControlEvaluator.ShouldAiControl(UnitBuilder.CreateLordCaptain(), s, false, false));
        }

        // ---------- Watchdog ----------
        [Fact]
        public void Watchdog_SameAbilityDifferentTargets_AreDistinctKeys()
        {
            var guard = new TurnWatchdogAndGuard(new FakeTimeProvider(), 8f, 15);
            Assert.True(guard.TryRecordAction("u", "shot", "e1"));
            Assert.True(guard.TryRecordAction("u", "shot", "e2"));
            Assert.Equal(2, guard.ActionsTaken);
        }

        [Fact]
        public void Watchdog_JustBeforeTimeout_StillAllowsActions()
        {
            var clock = new FakeTimeProvider();
            var guard = new TurnWatchdogAndGuard(clock, 8f, 15);
            clock.Advance(7.9f);
            Assert.False(guard.IsTimedOut);
            Assert.True(guard.TryRecordAction("u", "a", "t"));
            clock.Advance(0.2f);
            Assert.False(guard.TryRecordAction("u", "b", "t"));
        }

        // ---------- Belt / Triage ----------
        [Fact]
        public void Belt_ZeroRemainingUses_IsIgnored()
        {
            var s = new CoreSettings();
            var u = UnitBuilder.CreateCompanion("c", "C");
            u.Items.Add(new BeltItemSnapshot { Name = "Empty", Category = BeltCategory.HealAlly, RemainingUses = 0 });
            Assert.Empty(BeltConsumableClassifier.GetPermittedBeltItems(u, s));
        }

        [Fact]
        public void Belt_LordCaptainAllowedWhenToggleOn()
        {
            var s = new CoreSettings { AllowLordCaptainBeltConsumables = true };
            var mc = UnitBuilder.CreateLordCaptain();
            mc.Items.Add(new BeltItemSnapshot { Name = "Kit", Category = BeltCategory.HealSelf });
            Assert.Single(BeltConsumableClassifier.GetPermittedBeltItems(mc, s));
        }

        [Fact]
        public void Triage_HealthyParty_ReturnsNull()
        {
            var party = new List<UnitSnapshot> { UnitBuilder.CreateLordCaptain(), UnitBuilder.CreateCompanion("a", "A") };
            Assert.Null(OutOfCombatTriageEngine.PlanTriage(party, new CoreSettings()));
        }

        [Fact]
        public void Triage_MedkitsDisabled_NoFreeHeal_ReturnsNull()
        {
            var s = new CoreSettings { AllowBeltMedkits = false };
            var hurt = UnitBuilder.CreateLordCaptain();
            hurt.Hp = 20;
            var medic = UnitBuilder.CreateCompanion("m", "M");
            medic.Items.Add(new BeltItemSnapshot { Name = "Kit", Category = BeltCategory.HealAlly, HealsHp = true, RemainingUses = 5 });
            Assert.Null(OutOfCombatTriageEngine.PlanTriage(new List<UnitSnapshot> { hurt, medic }, s));
        }

        [Fact]
        public void Triage_InjuredPatientPrioritizedOverLowerHpUninjured()
        {
            var s = new CoreSettings();
            var injured = UnitBuilder.CreateCompanion("inj", "Injured");
            injured.Hp = 70;
            injured.FreshInjuries = 1;
            var lowHp = UnitBuilder.CreateCompanion("low", "Low");
            lowHp.Hp = 40;
            var healer = UnitBuilder.CreateCompanion("h", "Healer");
            healer.Abilities.Add(new AbilitySnapshot { Name = "Mend", IsHeal = true, TargetsAllies = true });

            var d = OutOfCombatTriageEngine.PlanTriage(new List<UnitSnapshot> { lowHp, injured, healer }, s);
            Assert.Equal("inj", d!.PatientId);
        }

        // ---------- Spatial ----------
        [Fact]
        public void ThreatMap_ReservedOrHotLaneTiles_Penalized()
        {
            var t = new TileSnapshot { CoverVsRanged = CoverLevel.Full };
            Assert.Equal(float.MinValue, ThreatMapScorer.ScoreTile(t, false, isReserved: true));
            Assert.True(ThreatMapScorer.ScoreTile(t, false, isHotFiringLane: true) < ThreatMapScorer.ScoreTile(t, false));
        }

        [Fact]
        public void ThreatMap_PickBestTile_SkipsBlockedFootprints()
        {
            var tiles = new List<TileSnapshot>
            {
                new TileSnapshot { X = 1, CoverVsRanged = CoverLevel.Full, FootprintClear = false },
                new TileSnapshot { X = 2, CoverVsRanged = CoverLevel.Half }
            };
            Assert.Equal(2, ThreatMapScorer.PickBestTile(tiles, false)!.X);
        }

        [Fact]
        public void ThreatMap_NoLos_ScoresLowerThanLos()
        {
            var los = new TileSnapshot { HasLosToEnemy = true };
            var noLos = new TileSnapshot { HasLosToEnemy = false };
            Assert.True(ThreatMapScorer.ScoreTile(los, false) > ThreatMapScorer.ScoreTile(noLos, false));
        }

        [Fact]
        public void FriendlyFire_NoUnitsInPattern_AllowedWithZeroHits()
        {
            var r = FriendlyFireEngine.Evaluate(new[] { (9, 9) }, new List<(int, int, bool)> { (0, 0, true) }, new CoreSettings());
            Assert.True(r.IsAllowed);
            Assert.Equal(0, r.EnemiesHit);
        }

        [Fact]
        public void StepAside_IgnoresTilesBeyondMaxMp()
        {
            var units = new List<(int X, int Y, bool IsEnemy)> { (1, 0, false), (3, 0, true) };
            var tiles = new List<TileSnapshot> { new TileSnapshot { X = 0, Y = 5, MpCost = 5f } };
            var result = FriendlyFireEngine.FindStepAsideTile(tiles, _ => new[] { (3, 0) }, units, new CoreSettings(), maxStepMp: 3f);
            Assert.Null(result);
        }

        // ---------- Brain ----------
        [Fact]
        public void Role_ThreePsykerPowers_IsPsykerHybrid()
        {
            var u = UnitBuilder.CreateCompanion("p", "Idira");
            for (int i = 0; i < 3; i++) u.Abilities.Add(new AbilitySnapshot { Name = $"P{i}", IsPsyker = true });
            Assert.Equal(CombatRole.PsykerHybrid, RoleInferenceEngine.InferRole(u, new CoreSettings()));
        }

        [Fact]
        public void Role_BladedancerMelee_IsMeleeStriker()
        {
            Assert.Equal(CombatRole.MeleeStriker, RoleInferenceEngine.InferRole(UnitBuilder.CreateKibellah(), new CoreSettings()));
        }

        [Fact]
        public void WeaponSwap_NoBackupSet_DoesNotSwap()
        {
            var u = UnitBuilder.CreateCompanion("a", "A");
            u.EngagedInMelee = true;
            Assert.False(WeaponSetEngine.ShouldSwapWeaponSet(u, out _));
        }

        [Fact]
        public void WeaponSwap_OutOfAmmoButCanAffordReload_DoesNotSwap()
        {
            var u = UnitBuilder.CreateCompanion("a", "A");
            u.PrimaryAmmo = 0;
            u.Ap = 3;
            u.ReloadApCost = 2;
            u.HasLoadedRangedBackupSet = true;
            Assert.False(WeaponSetEngine.ShouldSwapWeaponSet(u, out _));
        }

        [Fact]
        public void Planner_HeroicAct_AllowedAgainstBoss()
        {
            var s = new CoreSettings { HeroicActMinEnemies = 3 };
            var u = UnitBuilder.CreateCompanion("u", "U");
            u.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, EstimatedDamage = 10 });
            u.Abilities.Add(new AbilitySnapshot { Name = "Heroic", IsHeroicAct = true, EstimatedDamage = 10, ApCost = 0 });
            var boss = UnitBuilder.CreateEnemy("b", "Boss", hp: 500, isBoss: true);

            var d = PhasedTurnEngine.PlanNext(u, new List<UnitSnapshot> { u }, new List<UnitSnapshot> { boss }, new List<TileSnapshot>(), s);
            Assert.Equal("Heroic", d.ActionName);
        }

        [Fact]
        public void Planner_InsufficientAp_EndsTurn()
        {
            var u = UnitBuilder.CreateCompanion("u", "U");
            u.Ap = 0;
            u.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true, ApCost = 1 });
            var d = PhasedTurnEngine.PlanNext(u, new List<UnitSnapshot> { u }, new List<UnitSnapshot> { UnitBuilder.CreateEnemy("e", "E") }, new List<TileSnapshot>(), new CoreSettings());
            Assert.Equal("EndTurn", d.Kind);
        }

        [Fact]
        public void Planner_PostAttack_RetreatsToCover_AvoidsHazard()
        {
            var u = UnitBuilder.CreateCompanion("u", "U");
            u.Mp = 5f;
            var tiles = new List<TileSnapshot>
            {
                new TileSnapshot { X = 1, Y = 1, MpCost = 2f, CoverVsRanged = CoverLevel.Full, InHazard = true },
                new TileSnapshot { X = 2, Y = 2, MpCost = 2f, CoverVsRanged = CoverLevel.Half }
            };
            var d = PhasedTurnEngine.PlanNext(u, new List<UnitSnapshot> { u }, new List<UnitSnapshot> { UnitBuilder.CreateEnemy("e", "E") }, tiles, new CoreSettings(), hasAttackedThisTurn: true);
            Assert.Equal(6, d.Stage);
            Assert.Equal("2,2", d.TargetId);
        }

        [Fact]
        public void Planner_IgnoresDeadEnemies()
        {
            var u = UnitBuilder.CreateCompanion("u", "U");
            u.Abilities.Add(new AbilitySnapshot { Name = "Shot", IsWeaponAbility = true });
            var dead = UnitBuilder.CreateEnemy("dead", "Dead");
            dead.IsAlive = false;
            var alive = UnitBuilder.CreateEnemy("alive", "Alive");
            var d = PhasedTurnEngine.PlanNext(u, new List<UnitSnapshot> { u }, new List<UnitSnapshot> { dead, alive }, new List<TileSnapshot>(), new CoreSettings());
            Assert.Equal("alive", d.TargetId);
        }

        // ---------- DLC ----------
        [Fact]
        public void Veil_BossEmergency_BypassesCap()
        {
            var c = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "Shriek", IsPsyker = true, ApCost = 2 } };
            DlcHandlersEngine.ApplyPsykerVeil(new List<ScoredAbilityCandidate> { c }, 20, new CoreSettings(), isBossEmergency: true, psychicTrailAlreadyUsed: false);
            Assert.False(c.IsBlocked);
        }

        [Fact]
        public void Veil_UnsanctionedRiskAllowed_BypassesCap()
        {
            var c = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { Name = "Shriek", IsPsyker = true, ApCost = 2 } };
            DlcHandlersEngine.ApplyPsykerVeil(new List<ScoredAbilityCandidate> { c }, 20, new CoreSettings { AllowUnsanctionedRisk = true }, false, false);
            Assert.False(c.IsBlocked);
        }

        [Fact]
        public void Bladedancer_AboveFloor_SelfDamageAllowed_AndDetonatorPenalizedWithoutDots()
        {
            var k = UnitBuilder.CreateKibellah(); // 100% HP
            var self = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { IsSelfDamage = true, SelfDamageCost = 5 } };
            var det = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { IsDotDetonator = true }, Target = UnitBuilder.CreateEnemy("e", "E") };
            DlcHandlersEngine.ApplyBladedancerExecutioner(k, new List<ScoredAbilityCandidate> { self, det }, new CoreSettings());
            Assert.False(self.IsBlocked);
            Assert.True(det.Score < 50f);
        }

        [Fact]
        public void Overseer_NonMaster_DoesNotBoostProtocols()
        {
            var c = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { IsFamiliarProtocol = true } };
            DlcHandlersEngine.ApplyOverseerFamiliarProtocols(UnitBuilder.CreateCompanion("x", "X"), new List<ScoredAbilityCandidate> { c });
            Assert.Equal(50f, c.Score);
        }

        [Fact]
        public void Familiar_OfManualLordCaptain_InSoloMode_IsNotAi()
        {
            var s = new CoreSettings { ActiveControlMode = ControlMode.SoloProtagonist };
            var mc = UnitBuilder.CreateLordCaptain();
            var pet = UnitBuilder.CreateCompanion("pet", "Pet");
            pet.IsPet = true;
            pet.MasterUnitId = mc.UniqueId;
            Assert.False(DlcHandlersEngine.ShouldFamiliarInheritOwnerAi(pet, mc, s, false));
        }

        [Fact]
        public void Versatility_NoPriorAttack_NoBonus_NonWeaponIgnored()
        {
            var a = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { IsWeaponAbility = true } };
            DlcHandlersEngine.ApplyArchMilitantVersatility(AttackCategory.None, new List<ScoredAbilityCandidate> { a });
            Assert.Equal(50f, a.Score);

            var buff = new ScoredAbilityCandidate { Ability = new AbilitySnapshot { IsWeaponAbility = false } };
            DlcHandlersEngine.ApplyArchMilitantVersatility(AttackCategory.SingleRanged, new List<ScoredAbilityCandidate> { buff });
            Assert.Equal(50f, buff.Score);
        }

        // ---------- HUD ----------
        [Fact]
        public void Hud_HiddenOutOfCombat_OrWhenDisabled()
        {
            var s = new CoreSettings();
            Assert.Equal(HudDisplayMode.Hidden, HudStateController.GetDisplayMode(s, true, false, false, false, false, false));
            Assert.Equal(HudDisplayMode.Hidden, HudStateController.GetDisplayMode(s, false, true, false, false, false, false));
            s.ShowCombatOverlayHUD = false;
            Assert.Equal(HudDisplayMode.Hidden, HudStateController.GetDisplayMode(s, true, true, false, false, false, false));
        }

        // ---------- Space ----------
        [Theory]
        [InlineData(0f, 0f, 10f, ShieldQuadrant.Fore)]
        [InlineData(0f, 0f, -10f, ShieldQuadrant.Aft)]
        [InlineData(0f, 10f, 0f, ShieldQuadrant.Starboard)]
        [InlineData(0f, -10f, 0f, ShieldQuadrant.Port)]
        public void ShieldQuadrant_AllFourBearings(float heading, float tx, float tz, ShieldQuadrant expected)
        {
            Assert.Equal(expected, ShieldFacingLogic.ComputeFacingQuadrant(0f, 0f, heading, tx, tz));
        }

        [Fact]
        public void Ordnance_UnavailableWeapons_Skipped()
        {
            var ship = new ShipSnapshot();
            ship.Weapons.Add(new SpaceWeaponSnapshot { Name = "Lance", Arc = SpaceWeaponArc.Dorsal, IsShieldStripper = true, IsAvailable = false });
            ship.Weapons.Add(new SpaceWeaponSnapshot { Name = "Macro", Arc = SpaceWeaponArc.Port });
            Assert.Equal("Macro", OrdnanceArcLogic.PickBestWeapon(ship, 80, false)!.Name);
        }

        [Fact]
        public void BridgePost_HealthyAndArcsLinedUp_ReturnsNull()
        {
            var ship = new ShipSnapshot();
            ship.BridgeAbilities.Add(new BridgePostAbilitySnapshot { Name = "Repair", IsRepair = true });
            ship.BridgeAbilities.Add(new BridgePostAbilitySnapshot { Name = "Helm", IsHelmsmanBoost = true });
            Assert.Null(BridgePostLogic.PickPreMovementAbility(ship, new CoreSettings(), anyWeaponArcLinedUp: true));
        }

        // ---------- Waves ----------
        [Fact]
        public void ModeA_FirstUnitManual_EmptyCluster()
        {
            var s = new CoreSettings { ActiveControlMode = ControlMode.SoloProtagonist };
            var cluster = WaveClusterLogic.GatherModeACluster(new List<UnitSnapshot> { UnitBuilder.CreateLordCaptain(), UnitBuilder.CreateCompanion("a", "A") }, s, false);
            Assert.Empty(cluster);
        }

        [Fact]
        public void ModeA_FullAutoBattler_IncludesLordCaptain_StopsAtIncapacitated()
        {
            var s = new CoreSettings { ActiveControlMode = ControlMode.FullAutoBattler };
            var stunned = UnitBuilder.CreateCompanion("s", "Stunned");
            stunned.IsIncapacitated = true;
            var cluster = WaveClusterLogic.GatherModeACluster(new List<UnitSnapshot>
            {
                UnitBuilder.CreateCompanion("a", "A"), UnitBuilder.CreateLordCaptain(), stunned, UnitBuilder.CreateCompanion("b", "B")
            }, s, false);
            Assert.Equal(2, cluster.Count);
        }

        [Fact]
        public void ModeB_EnemyWinsInitiative_EnemyBlockFirst()
        {
            var order = new List<UnitSnapshot>
            {
                UnitBuilder.CreateCompanion("a", "A", init: 5), UnitBuilder.CreateEnemy("e", "E", init: 30)
            };
            var r = WaveClusterLogic.ReorderModeB(order, WaveMode.ModeB_SideBasedAllParty);
            Assert.False(r[0].IsInPlayerParty);
        }

        [Fact]
        public void ModeB_OffOrModeA_ReturnsOriginalOrder()
        {
            var order = new List<UnitSnapshot> { UnitBuilder.CreateEnemy("e", "E"), UnitBuilder.CreateLordCaptain() };
            Assert.Same(order, WaveClusterLogic.ReorderModeB(order, WaveMode.Off));
            Assert.Same(order, WaveClusterLogic.ReorderModeB(order, WaveMode.ModeA_Opportunistic));
        }

        [Fact]
        public void EnemySwarm_RespectsCap_AndStopsAtPlayer()
        {
            var list = new List<UnitSnapshot>();
            for (int i = 0; i < 8; i++) list.Add(UnitBuilder.CreateEnemy($"e{i}", $"E{i}"));
            Assert.Equal(3, WaveClusterLogic.GatherEnemySwarm(list, 3).Count);

            var mixed = new List<UnitSnapshot> { UnitBuilder.CreateEnemy("e1", "E1"), UnitBuilder.CreateCompanion("a", "A"), UnitBuilder.CreateEnemy("e2", "E2") };
            Assert.Single(WaveClusterLogic.GatherEnemySwarm(mixed, 6));
        }

        [Fact]
        public void Ledger_ProjectedDamage_Accumulates_AndNeverNegative()
        {
            var ledger = new CoreReservationLedger(new FakeTimeProvider());
            var e = UnitBuilder.CreateEnemy("e", "E", hp: 50);
            ledger.AddProjectedDamage("e", 20);
            Assert.Equal(30, ledger.GetEffectiveHp(e));
            ledger.AddProjectedDamage("e", 100);
            Assert.Equal(0, ledger.GetEffectiveHp(e));
        }

        [Fact]
        public void Ledger_SupportLocks_AreCategoryScoped()
        {
            var ledger = new CoreReservationLedger(new FakeTimeProvider());
            Assert.True(ledger.TryLockSupport("ally", "Heal"));
            Assert.True(ledger.TryLockSupport("ally", "Buff"));
            Assert.True(ledger.IsSupportLocked("ally", "Heal"));
            Assert.False(ledger.IsSupportLocked("other", "Heal"));
        }

        [Fact]
        public void CircuitBreaker_ZeroUnusedAp_NoReplan_PerUnitCounters()
        {
            var cb = new CircuitBreakerState();
            Assert.False(cb.TryRequestEarlyDeathReplan("a", 0));
            Assert.True(cb.TryRequestEarlyDeathReplan("a", 1));
            Assert.True(cb.TryRequestEarlyDeathReplan("b", 1));
            Assert.True(cb.TryRequestEarlyDeathReplan("b", 1));
            Assert.False(cb.TryRequestEarlyDeathReplan("b", 1));
        }

        // ---------- Settings ----------
        [Fact]
        public void SuiteSettings_EmptyOrNullJson_ReturnsDefaults()
        {
            Assert.Equal(15, SuiteSettings.FromJson(null).General.MaxActionsPerTurn);
            Assert.Equal(15, SuiteSettings.FromJson("").General.MaxActionsPerTurn);
            Assert.Equal(15, SuiteSettings.FromJson("{}").General.MaxActionsPerTurn);
        }

        [Fact]
        public void SuiteSettings_ExplicitNullSubConfig_RestoredToDefault()
        {
            var s = SuiteSettings.FromJson("{\"Dlc\":null,\"UnitProfiles\":null}");
            Assert.NotNull(s.Dlc);
            Assert.NotNull(s.UnitProfiles);
        }

        [Fact]
        public void SuiteSettings_Clone_IsDeepCopy()
        {
            var a = new SuiteSettings();
            a.TryUpsertUnitProfile(new UnitTacticalProfile { UnitKey = "x" }, true);
            var b = a.Clone("Copy");
            b.General.MaxActionsPerTurn = 3;
            b.UnitProfiles["x"].AiEnabled = false;
            Assert.Equal(15, a.General.MaxActionsPerTurn);
            Assert.True(a.UnitProfiles["x"].AiEnabled);
            Assert.Equal("Copy", b.ActiveProfileName);
        }

        [Fact]
        public void SuiteSettings_PruneNonParty_KeepsMainCharacterAndValidKeys()
        {
            var s = new SuiteSettings();
            s.TryUpsertUnitProfile(new UnitTacticalProfile { UnitKey = "MAIN_CHARACTER" }, true);
            s.TryUpsertUnitProfile(new UnitTacticalProfile { UnitKey = "abelard" }, true);
            s.TryUpsertUnitProfile(new UnitTacticalProfile { UnitKey = "stale-summon" }, true);
            s.PruneNonPartyProfiles(new HashSet<string> { "abelard" });
            Assert.Equal(2, s.UnitProfiles.Count);
            Assert.False(s.UnitProfiles.ContainsKey("stale-summon"));
        }

        [Fact]
        public void SuiteSettings_EmptyUnitKey_Rejected()
        {
            Assert.False(new SuiteSettings().TryUpsertUnitProfile(new UnitTacticalProfile { UnitKey = "" }, true));
        }

        [Fact]
        public void AbilityRule_NullProfileOrUnknownAbility_AllowsUnchanged()
        {
            float score = 50f;
            Assert.True(SuiteSettings.ApplyAbilityRule(null, "x", false, ref score));
            Assert.True(SuiteSettings.ApplyAbilityRule(new UnitTacticalProfile(), "unknown", false, ref score));
            Assert.Equal(50f, score);
        }
    }
}
