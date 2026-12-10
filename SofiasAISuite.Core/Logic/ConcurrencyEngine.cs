using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Logic
{
    public sealed class ProjectedDamageLedger
    {
        private readonly Dictionary<string, int> _damage = new Dictionary<string, int>();

        public void Add(string enemyId, int damage)
        {
            if (string.IsNullOrEmpty(enemyId)) throw new ArgumentException("Enemy ID is required.", nameof(enemyId));
            if (damage <= 0) throw new ArgumentOutOfRangeException(nameof(damage));
            _damage[enemyId] = (_damage.TryGetValue(enemyId, out int current) ? current : 0) + damage;
        }

        public void Release(string enemyId, int damage)
        {
            if (string.IsNullOrEmpty(enemyId)) throw new ArgumentException("Enemy ID is required.", nameof(enemyId));
            if (damage <= 0) throw new ArgumentOutOfRangeException(nameof(damage));
            if (!_damage.TryGetValue(enemyId, out int current) || damage > current)
                throw new InvalidOperationException("Projected damage reservation does not exist.");
            if (damage == current) _damage.Remove(enemyId);
            else _damage[enemyId] = current - damage;
        }

        public int Get(string enemyId)
            => _damage.TryGetValue(enemyId, out int damage) ? damage : 0;

        public void Clear() => _damage.Clear();
    }

    public sealed class CoreReservationLedger
    {
        private readonly ITimeProvider _time;
        private readonly HashSet<(int X, int Y)> _reservedTiles = new HashSet<(int, int)>();
        private readonly ProjectedDamageLedger _projectedDamage = new ProjectedDamageLedger();
        private readonly HashSet<string> _supportLocks = new HashSet<string>();
        private readonly Dictionary<(int X, int Y), float> _hotLanes = new Dictionary<(int, int), float>();

        public CoreReservationLedger(ITimeProvider time) => _time = time;

        public void ReserveTile(int x, int y, int width = 1, int height = 1)
        {
            if (!TryReserveTile(x, y, width, height))
                throw new InvalidOperationException("The tile footprint is already reserved.");
        }

        public bool TryReserveTile(int x, int y, int width = 1, int height = 1)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (IsFootprintReserved(x, y, width, height)) return false;
            for (int dx = 0; dx < width; dx++)
            {
                for (int dy = 0; dy < height; dy++)
                {
                    _reservedTiles.Add((x + dx, y + dy));
                }
            }
            return true;
        }

        public bool IsTileReserved(int x, int y) => _reservedTiles.Contains((x, y));

        public bool IsFootprintReserved(int x, int y, int width = 1, int height = 1)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            for (int dx = 0; dx < width; dx++)
                for (int dy = 0; dy < height; dy++)
                    if (IsTileReserved(x + dx, y + dy)) return true;
            return false;
        }

        public void AddProjectedDamage(string enemyId, int damage)
        {
            _projectedDamage.Add(enemyId, damage);
        }

        public void ReleaseProjectedDamage(string enemyId, int damage) => _projectedDamage.Release(enemyId, damage);

        public int GetEffectiveHp(UnitSnapshot enemy)
        {
            int proj = _projectedDamage.Get(enemy.UniqueId);
            return Math.Max(0, enemy.Hp - proj);
        }

        public bool TryLockSupport(string unitId, string category) => _supportLocks.Add($"{unitId}::{category}");
        public bool IsSupportLocked(string unitId, string category) => _supportLocks.Contains($"{unitId}::{category}");

        public void RegisterHotLane(IEnumerable<(int X, int Y)> cells, float ttlSeconds = 1.5f)
        {
            float exp = _time.NowSeconds + ttlSeconds;
            foreach (var c in cells) _hotLanes[c] = exp;
        }

        public bool IsHotLane(int x, int y)
        {
            if (_hotLanes.TryGetValue((x, y), out float exp))
            {
                if (_time.NowSeconds <= exp) return true;
                _hotLanes.Remove((x, y));
            }
            return false;
        }
    }

    public static class WaveClusterLogic
    {
        public static List<UnitSnapshot> GatherModeACluster(List<UnitSnapshot> remainingOrder, CoreSettings settings, bool isPaused)
        {
            var cluster = new List<UnitSnapshot>();
            for (int i = 0; i < remainingOrder.Count; i++)
            {
                UnitSnapshot u = remainingOrder[i];
                if (!u.IsAlive || u.IsIncapacitated || !ControlEvaluator.ShouldAiControl(u, settings, isPaused, isSpaceCombat: false))
                {
                    break;
                }
                cluster.Add(u);
            }
            return cluster;
        }

        public static List<UnitSnapshot> ReorderModeB(List<UnitSnapshot> originalOrder, WaveMode mode)
        {
            if (mode != WaveMode.ModeB_SideBasedAllParty && mode != WaveMode.ModeB_LordCaptainThenSquad)
            {
                return originalOrder;
            }

            var players = originalOrder.Where(u => u.IsInPlayerParty).ToList();
            var enemies = originalOrder.Where(u => !u.IsInPlayerParty).ToList();
            if (players.Count == 0 || enemies.Count == 0) return originalOrder;

            double pMax = players.Max(u => u.IsGrandStrategist ? 1000.0 : u.InitiativePriority);
            double eMax = enemies.Max(u => u.InitiativePriority);
            bool playerFirst = pMax >= eMax;

            if (mode == WaveMode.ModeB_LordCaptainThenSquad)
            {
                int mcIdx = players.FindIndex(u => u.IsMainCharacter);
                if (mcIdx > 0)
                {
                    UnitSnapshot mc = players[mcIdx];
                    players.RemoveAt(mcIdx);
                    players.Insert(0, mc);
                }
            }

            var result = new List<UnitSnapshot>(originalOrder.Count);
            if (playerFirst) { result.AddRange(players); result.AddRange(enemies); }
            else { result.AddRange(enemies); result.AddRange(players); }
            return result;
        }

        public static List<UnitSnapshot> GatherEnemySwarm(List<UnitSnapshot> remainingOrder, int maxSwarmSize)
        {
            var swarm = new List<UnitSnapshot>();
            for (int i = 0; i < remainingOrder.Count && swarm.Count < maxSwarmSize; i++)
            {
                UnitSnapshot u = remainingOrder[i];
                if (u.IsInPlayerParty || !u.IsAlive || u.IsIncapacitated || u.IsBossOrMiniBoss)
                {
                    break;
                }
                swarm.Add(u);
            }
            return swarm;
        }
    }

    public sealed class CircuitBreakerState
    {
        public bool HaltedByCutscene { get; private set; }
        public bool PausedForExtraTurn { get; private set; }
        public HashSet<string> DroppedUnitIds { get; } = new HashSet<string>();
        public Dictionary<string, int> ReplanCounts { get; } = new Dictionary<string, int>();

        public void OnCutsceneOrBossPhase() => HaltedByCutscene = true;
        public void OnExtraTurnTriggered() => PausedForExtraTurn = true;
        public void OnExtraTurnCompleted() => PausedForExtraTurn = false;

        public void EvaluateUnitStatus(UnitSnapshot unit)
        {
            if (!unit.IsAlive || unit.IsIncapacitated)
            {
                DroppedUnitIds.Add(unit.UniqueId);
            }
        }

        public bool TryRequestEarlyDeathReplan(string unitId, int unusedAp, int maxReplans = 2)
        {
            if (unusedAp <= 0) return false;
            int current = ReplanCounts.TryGetValue(unitId, out int c) ? c : 0;
            if (current >= maxReplans) return false;
            ReplanCounts[unitId] = current + 1;
            return true;
        }
    }
}
