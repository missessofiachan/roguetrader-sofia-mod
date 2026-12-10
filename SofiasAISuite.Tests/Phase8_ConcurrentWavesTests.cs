using System.Collections.Generic;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Tests.Builders;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase8_ConcurrentWavesTests
    {
        [Fact]
        public void ModeA_ClustersConsecutiveAiAllies_StopsBeforeManualLordCaptain()
        {
            var settings = new CoreSettings { ActiveControlMode = ControlMode.SoloProtagonist, ActiveWaveMode = WaveMode.ModeA_Opportunistic };
            var a1 = UnitBuilder.CreateCompanion("a1", "Abelard");
            var a2 = UnitBuilder.CreateCompanion("a2", "Argenta");
            var a3 = UnitBuilder.CreateCompanion("a3", "Yrliet");
            var mc = UnitBuilder.CreateLordCaptain();
            var a4 = UnitBuilder.CreateCompanion("a4", "Cassia");

            var cluster = WaveClusterLogic.GatherModeACluster(new List<UnitSnapshot> { a1, a2, a3, mc, a4 }, settings, isPaused: false);
            Assert.Equal(3, cluster.Count);
            Assert.DoesNotContain(cluster, u => u.IsMainCharacter);
        }

        [Fact]
        public void ModeB_GroupsSideBasedWaves_RespectsGrandStrategist_AndLordCaptainFirst()
        {
            var enemy = UnitBuilder.CreateEnemy("e1", "Chaos Marine", init: 30.0);
            var gs = UnitBuilder.CreateCompanion("cassia", "Cassia", init: 10.0);
            gs.IsGrandStrategist = true;
            var mc = UnitBuilder.CreateLordCaptain();
            mc.InitiativePriority = 12.0;

            var order = new List<UnitSnapshot> { enemy, mc, gs };

            var modeBAll = WaveClusterLogic.ReorderModeB(order, WaveMode.ModeB_SideBasedAllParty);
            Assert.True(modeBAll[0].IsInPlayerParty);
            Assert.True(modeBAll[1].IsInPlayerParty);
            Assert.False(modeBAll[2].IsInPlayerParty);

            var modeBLcFirst = WaveClusterLogic.ReorderModeB(order, WaveMode.ModeB_LordCaptainThenSquad);
            Assert.True(modeBLcFirst[0].IsMainCharacter);
            Assert.Equal("cassia", modeBLcFirst[1].UniqueId);
            Assert.Equal("e1", modeBLcFirst[2].UniqueId);
        }

        [Fact]
        public void ReservationLedger_EnforcesTileLocks2x2_OverkillSplitFire_SupportLocks_AndHotLaneTtl()
        {
            var clock = new FakeTimeProvider { NowSeconds = 10f };
            var ledger = new CoreReservationLedger(clock);

            // Ulfar 2x2 tile lock reserves all 4 cells
            ledger.ReserveTile(5, 5, width: 2, height: 2);
            Assert.True(ledger.IsTileReserved(5, 5));
            Assert.True(ledger.IsTileReserved(6, 6));
            Assert.False(ledger.IsTileReserved(7, 7));

            // Overkill split fire
            var enemy = UnitBuilder.CreateEnemy("e1", "Cultist", hp: 30);
            ledger.AddProjectedDamage("e1", 35);
            Assert.Equal(0, ledger.GetEffectiveHp(enemy));

            // Support lock prevents double Medkit
            Assert.True(ledger.TryLockSupport("ally1", "Heal"));
            Assert.False(ledger.TryLockSupport("ally1", "Heal"));

            // Hot firing lane expires cleanly after 1.5s TTL
            ledger.RegisterHotLane(new[] { (2, 2), (2, 3) }, ttlSeconds: 1.5f);
            Assert.True(ledger.IsHotLane(2, 2));
            clock.Advance(2.0f);
            Assert.False(ledger.IsHotLane(2, 2));
        }

        [Fact]
        public void EnemySwarm_ClustersFodderUpToCap_ExcludesBossesAndMiniBosses()
        {
            var e1 = UnitBuilder.CreateEnemy("e1", "Cultist1");
            var e2 = UnitBuilder.CreateEnemy("e2", "Cultist2");
            var boss = UnitBuilder.CreateEnemy("b1", "Chaos Lord", isBoss: true);
            var e3 = UnitBuilder.CreateEnemy("e3", "Cultist3");

            var swarm = WaveClusterLogic.GatherEnemySwarm(new List<UnitSnapshot> { e1, e2, boss, e3 }, maxSwarmSize: 6);
            Assert.Equal(2, swarm.Count);
            Assert.DoesNotContain(swarm, u => u.IsBossOrMiniBoss);
        }

        [Fact]
        public void CircuitBreakers_HandleCutscene_ExtraTurn_DownedUnit_AndEarlyDeathReplans()
        {
            var cb = new CircuitBreakerState();

            cb.OnCutsceneOrBossPhase();
            Assert.True(cb.HaltedByCutscene);

            cb.OnExtraTurnTriggered();
            Assert.True(cb.PausedForExtraTurn);
            cb.OnExtraTurnCompleted();
            Assert.False(cb.PausedForExtraTurn);

            var downed = UnitBuilder.CreateCompanion("a1", "Abelard");
            downed.IsIncapacitated = true;
            cb.EvaluateUnitStatus(downed);
            Assert.Contains("a1", cb.DroppedUnitIds);

            Assert.True(cb.TryRequestEarlyDeathReplan("a2", unusedAp: 2, maxReplans: 2));
            Assert.True(cb.TryRequestEarlyDeathReplan("a2", unusedAp: 1, maxReplans: 2));
            Assert.False(cb.TryRequestEarlyDeathReplan("a2", unusedAp: 1, maxReplans: 2)); // cap at 2
        }
    }
}
