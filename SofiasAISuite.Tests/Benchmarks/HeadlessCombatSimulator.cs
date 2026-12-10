using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SofiasAISuite.Core.Brain;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using SofiasAISuite.Core.Synergy;

namespace SofiasAISuite.Tests.Benchmarks
{
    public sealed class ArenaActionRule
    {
        public int UsesPerTurn { get; set; } = 1;
        public int Healing { get; set; }
        public int DamageBonus { get; set; }
        public int ExtraTurnAp { get; set; }
        public int ExploitStacks { get; set; }
        public int ArmorReduction { get; set; }
        public bool ActivatesAugment { get; set; }
    }

    public sealed class ArenaAction
    {
        public string UnitId { get; set; } = string.Empty;
        public string AbilityName { get; set; } = string.Empty;
        public string TargetId { get; set; } = string.Empty;
        public int Stage { get; set; }
        public int ApBefore { get; set; }
        public int ApAfter { get; set; }
        public int VeilBefore { get; set; }
        public int VeilAfter { get; set; }
        public int DispatchMilliseconds { get; set; }
    }

    public sealed class HeadlessCombatSimulator
    {
        private readonly Dictionary<(string UnitId, string Ability), ArenaActionRule> _rules =
            new Dictionary<(string, string), ArenaActionRule>();
        private long _planningTicks;
        private int _planningCalls;
        private int _plannedTurns;
        private readonly SquadBlackboard _squad = new SquadBlackboard();
        private readonly CriticalHealthPauseGuard _criticalPause = new CriticalHealthPauseGuard();
        private List<UnitSnapshot>? _roundActors;
        private HashSet<string>? _remainingActors;
        private int _nextActorIndex;
        private int _roundTurnCount;

        public List<UnitSnapshot> Party { get; } = new List<UnitSnapshot>();
        public List<UnitSnapshot> Enemies { get; } = new List<UnitSnapshot>();
        public List<ArenaAction> ActionLog { get; } = new List<ArenaAction>();
        public CoreSettings Settings { get; } = new CoreSettings();
        public int VeilDegradation => _squad.VeilDegradation;
        public bool IsPaused { get; private set; }
        public double AveragePlanningMilliseconds => _planningCalls == 0
            ? 0
            : _planningTicks * 1000.0 / Stopwatch.Frequency / _planningCalls;
        public double AveragePlanningMillisecondsPerTurn => _plannedTurns == 0
            ? 0
            : _planningTicks * 1000.0 / Stopwatch.Frequency / _plannedTurns;

        public void SetRule(string unitId, string abilityName, ArenaActionRule rule)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (rule.UsesPerTurn < 1 || rule.Healing < 0 || rule.DamageBonus < 0 || rule.ExtraTurnAp < 0
                || rule.ExploitStacks < 0 || rule.ArmorReduction < 0)
                throw new ArgumentOutOfRangeException(nameof(rule));
            _rules.Add((unitId, abilityName), rule);
        }

        public void SetArmor(string unitId, int armor)
        {
            if (armor < 0) throw new ArgumentOutOfRangeException(nameof(armor));
            Party.Concat(Enemies).Single(unit => unit.UniqueId == unitId).Armor = armor;
        }

        public void SetVeilDegradation(int value) => _squad.SetVeilDegradation(value);

        public void Resume() => IsPaused = false;

        public int ReloadAfterCombat()
        {
            if (Enemies.Any(e => e.IsAlive)) throw new InvalidOperationException("Cannot reload as post-combat cleanup while enemies remain.");
            if (!Settings.PostCombatAutoReload) return 0;
            int reloaded = 0;
            foreach (UnitSnapshot unit in Party.Where(u => u.IsAlive && u.IsInPlayerParty))
            {
                foreach (WeaponAmmoSnapshot weapon in unit.EquippedWeapons.Where(w => !w.IsMelee && w.MaxAmmo > 0 && w.CurrentAmmo < w.MaxAmmo))
                {
                    weapon.CurrentAmmo = weapon.MaxAmmo;
                    reloaded++;
                }
                if (unit.ActiveWeaponIndex >= 0)
                {
                    if (unit.ActiveWeaponIndex >= unit.EquippedWeapons.Count)
                        throw new InvalidOperationException("The active weapon index is outside the equipped weapon list.");
                    unit.PrimaryAmmo = unit.EquippedWeapons[unit.ActiveWeaponIndex].CurrentAmmo;
                }
            }
            return reloaded;
        }

        public void RunSequentialRound()
        {
            if (_roundActors == null)
            {
                _roundActors = Party.Where(u => u.IsAlive && !u.IsIncapacitated).ToList();
                _remainingActors = new HashSet<string>(_roundActors.Select(u => u.UniqueId));
                _nextActorIndex = 0;
                _roundTurnCount = 0;
            }
            while (_nextActorIndex < _roundActors.Count)
            {
                if (CheckCriticalPause()) return;
                UnitSnapshot actor = _roundActors[_nextActorIndex++];
                _remainingActors!.Remove(actor.UniqueId);
                _squad.SetRemainingActors(_remainingActors);
                if (ShouldControl(actor))
                    RunTurn(actor, null, ref _roundTurnCount);
            }
            _roundActors = null;
            _remainingActors = null;
        }

        public void RunSingleDispatchWave()
        {
            if (Settings.ActiveWaveMode != WaveMode.ModeB_SideBasedAllParty)
                throw new InvalidOperationException("The arena wave currently supports Mode B side-based party waves only.");
            if (_roundActors != null)
                throw new InvalidOperationException("Cannot start a wave during an active sequential round.");
            if (CheckCriticalPause()) return;
            List<UnitSnapshot> actors = Party.Where(u => u.IsAlive && !u.IsIncapacitated
                && ShouldControl(u)).ToList();
            var ordered = new List<(UnitSnapshot Actor, bool Early, int Ordinal)>();
            for (int i = 0; i < actors.Count; i++)
            {
                UnitSnapshot actor = actors[i];
                _squad.SetRemainingActors(actors.Where(a => a != actor).Select(a => a.UniqueId));
                long start = Stopwatch.GetTimestamp();
                BrainDecision preview = PhasedTurnEngine.PlanNext(actor, Party, Enemies, new List<TileSnapshot>(), Settings, squad: _squad);
                _planningTicks += Stopwatch.GetTimestamp() - start;
                _planningCalls++;
                ordered.Add((actor, preview.Stage == 1 || preview.Stage == 2, i));
            }
            var ledger = new CoreReservationLedger(new FakeTimeProvider());
            var pendingAttacks = new List<Action>();
            int turnCount = 0;
            foreach (var member in ordered.OrderBy(m => WaveMicroOrdering.InitialDelayMilliseconds(m.Early, m.Ordinal)).ThenBy(m => m.Ordinal))
            {
                _squad.SetRemainingActors(actors.Where(a => a != member.Actor).Select(a => a.UniqueId));
                int delay = WaveMicroOrdering.InitialDelayMilliseconds(member.Early, member.Ordinal);
                RunTurn(member.Actor, null, ref turnCount, ledger, pendingAttacks, 1, delay);
            }
            foreach (Action resolve in pendingAttacks) resolve();
        }

        private bool CheckCriticalPause()
        {
            UnitSnapshot? captain = Party.FirstOrDefault(u => u.IsMainCharacter);
            if (_criticalPause.ShouldPause(Settings.AutoPauseOnLordCaptainCritical
                && Settings.ActiveControlMode == ControlMode.FullAutoBattler, true, IsPaused,
                captain?.IsAlive == true, captain?.HpPercent ?? 0f, Settings.LordCaptainCriticalPausePercent))
                IsPaused = true;
            return IsPaused;
        }

        private bool ShouldControl(UnitSnapshot unit)
        {
            if (Settings.FamiliarsInheritOwnerAiToggle && unit.IsPet && !string.IsNullOrEmpty(unit.MasterUnitId))
            {
                UnitSnapshot? owner = Party.FirstOrDefault(u => u.UniqueId == unit.MasterUnitId);
                return owner != null && DlcHandlersEngine.ShouldFamiliarInheritOwnerAi(unit, owner, Settings, IsPaused);
            }
            return ControlEvaluator.ShouldAiControl(unit, Settings, IsPaused, false);
        }

        private void RunTurn(UnitSnapshot actor, int? extraTurnAp, ref int turnCount,
            CoreReservationLedger? reservations = null, List<Action>? pendingAttacks = null,
            int? actionLimit = null, int dispatchMilliseconds = 0)
        {
            if (++turnCount > 1000)
                throw new InvalidOperationException("Arena extra-turn limit exceeded.");
            _plannedTurns++;
            int normalAp = actor.Ap;
            if (extraTurnAp.HasValue) actor.Ap = extraTurnAp.Value;
            var uses = new Dictionary<string, int>();
            var originalAvailability = actor.Abilities.ToDictionary(a => a, a => a.IsAvailable);
            bool attacked = false;
            try
            {
                for (int actionCount = 0; actionCount < (actionLimit ?? Settings.MaxActionsPerTurn); actionCount++)
                {
                    if (!Enemies.Any(e => e.IsAlive)) break;
                    _squad.Refresh(Enemies.Where(e => e.IsAlive && (reservations == null || reservations.GetEffectiveHp(e) > 0)).Select(e => new SquadThreat
                    {
                        Id = e.UniqueId,
                        Priority = (e.IsBossOrMiniBoss ? 40f : 0f) + (100f - e.HpPercent) * 0.1f
                    }));
                    long start = Stopwatch.GetTimestamp();
                    BrainDecision decision = PhasedTurnEngine.PlanNext(
                        actor, Party, Enemies, new List<TileSnapshot>(), Settings, attacked, _squad, reservations: reservations);
                    _planningTicks += Stopwatch.GetTimestamp() - start;
                    _planningCalls++;
                    if (decision.Kind == "EndTurn") break;
                    if (decision.Kind == "UseBeltItem")
                    {
                        BeltItemSnapshot item = actor.Items.Single(i => i.Id == decision.BeltItemId && i.Name == decision.ActionName);
                        UnitSnapshot patient = Party.Single(u => u.UniqueId == decision.TargetId);
                        if (!_rules.TryGetValue((actor.UniqueId, item.Name), out ArenaActionRule? itemRule))
                            throw new InvalidOperationException($"Missing arena rule for {actor.UniqueId}/{item.Name}.");
                        if (!item.IsEquippedInBelt || item.RemainingUses <= 0 || item.ApCost < 0 || item.ApCost > actor.Ap)
                            throw new InvalidOperationException("The core planner selected an unavailable belt item.");
                        int beforeItem = actor.Ap;
                        actor.Ap -= item.ApCost;
                        item.RemainingUses--;
                        if (item.HealsHp) patient.Hp = Math.Min(patient.MaxHp, patient.Hp + itemRule.Healing);
                        if (item.RemovesInjuries) patient.FreshInjuries = 0;
                        ActionLog.Add(new ArenaAction
                        {
                            UnitId = actor.UniqueId, AbilityName = item.Name, TargetId = patient.UniqueId,
                            Stage = decision.Stage, ApBefore = beforeItem, ApAfter = actor.Ap,
                            VeilBefore = _squad.VeilDegradation, VeilAfter = _squad.VeilDegradation,
                            DispatchMilliseconds = dispatchMilliseconds
                        });
                        continue;
                    }
                    if (decision.Kind != "UseAbility")
                        throw new NotSupportedException($"Arena does not yet resolve {decision.Kind}.");

                    AbilitySnapshot ability = actor.Abilities.Single(a => a.Name == decision.ActionName);
                    if (!_rules.TryGetValue((actor.UniqueId, ability.Name), out ArenaActionRule? rule))
                        throw new InvalidOperationException($"Missing arena rule for {actor.UniqueId}/{ability.Name}.");
                    if (ability.ApCost < 0 || ability.ApCost > actor.Ap)
                        throw new InvalidOperationException("The core planner selected an unaffordable ability.");
                    if (ability.IsSelfDamage && !AbilityCorrectnessGuard.CanPayHpCost(
                        actor.Hp, actor.MaxHp, ability.SelfDamageCost, Settings.BladedancerMinHpPercent))
                        throw new InvalidOperationException("The core planner selected an unsafe HP cost.");
                    bool attacks = ability.IsWeaponAbility || ability.IsDotApplicator || ability.IsDotDetonator
                        || (ability.IsMotiveDrain && ability.TargetsEnemies) || ability.IsMotiveEmpower || ability.IsPsychicFlare;
                    bool setup = ability.IsBuffOrExploit || ability.IsAugmentAbility
                        || (ability.IsMotiveDrain && ability.TargetsSelf) || ability.IsPsychicTrail || ability.IsVeilStabilizer
                        || ability.IsPull;
                    bool healing = ability.IsHeal || ability.RemovesInjuries;
                    int effectKinds = (healing ? 1 : 0) + (attacks ? 1 : 0)
                        + (setup ? 1 : 0) + (ability.IsExtraTurn ? 1 : 0);
                    if (effectKinds != 1)
                        throw new NotSupportedException($"Arena does not yet resolve {ability.Name}.");
                    UnitSnapshot target = Party.Concat(Enemies).Single(u => u.UniqueId == decision.TargetId);
                    PullKillBoxPlan? plannedPull = ability.IsPull
                        ? PullKillBoxPlanner.Find(actor, ability, Party, Enemies, _squad, Settings)
                        : null;
                    if (ability.IsPull && (plannedPull == null || plannedPull.PullTargetId != target.UniqueId))
                        throw new InvalidOperationException("The chosen pull no longer has a safe follow-up.");
                    int before = actor.Ap;
                    int veilBefore = _squad.VeilDegradation;
                    if (ability.VeilChange > 0 && !Settings.AllowUnsanctionedRisk
                        && (long)veilBefore + ability.VeilChange > Settings.MaxVeilDegradation)
                        throw new InvalidOperationException("The core planner selected an unsafe Veil change.");
                    actor.Ap -= ability.ApCost;
                    if (healing && !ability.IsWeaponAbility)
                    {
                        target.Hp = Math.Min(target.MaxHp, target.Hp + rule.Healing);
                        if (ability.RemovesInjuries) target.FreshInjuries = 0;
                    }
                    else if (attacks && !healing)
                    {
                        if (ability.IsWeaponAbility && !actor.PrimaryIsMelee && actor.PrimaryMaxAmmo > 0)
                        {
                            if (actor.PrimaryAmmo <= 0) throw new InvalidOperationException("Weapon has no ammunition.");
                            if (actor.ActiveWeaponIndex >= 0)
                            {
                                if (actor.ActiveWeaponIndex >= actor.EquippedWeapons.Count)
                                    throw new InvalidOperationException("The active weapon index is outside the equipped weapon list.");
                                WeaponAmmoSnapshot weapon = actor.EquippedWeapons[actor.ActiveWeaponIndex];
                                if (weapon.IsMelee || weapon.CurrentAmmo != actor.PrimaryAmmo || weapon.MaxAmmo != actor.PrimaryMaxAmmo)
                                    throw new InvalidOperationException("Active weapon ammunition does not match the unit snapshot.");
                                weapon.CurrentAmmo--;
                            }
                            actor.PrimaryAmmo--;
                        }
                        IEnumerable<UnitSnapshot> targets;
                        if (ability.IsBurstOrAoe && ability.AreaRadius >= 0)
                        {
                            if (PullKillBoxPlanner.SafeHitCount(actor, ability, target, Party, Enemies) <= 0)
                                throw new InvalidOperationException("The core planner selected unsafe or unknown area geometry.");
                            var center = new GridCell(target.GridX, target.GridY);
                            targets = Enemies.Where(e => e.IsAlive
                                && new GridCell(e.GridX, e.GridY).DistanceTo(center) <= ability.AreaRadius);
                        }
                        else
                        {
                            targets = ability.IsBurstOrAoe && ability.AffectedEnemyIds.Count > 0
                                ? Enemies.Where(e => e.IsAlive && ability.AffectedEnemyIds.Contains(e.UniqueId))
                                : new[] { target }.AsEnumerable();
                        }
                        foreach (UnitSnapshot affected in targets)
                        {
                            int dotDamage = ability.IsDotDetonator ? affected.ActiveDotStacks * ability.DotDamagePerStack : 0;
                            int damage = Math.Max(0, ability.EstimatedDamage + actor.AttackDamageBonus + dotDamage - affected.Armor);
                            void Resolve()
                            {
                                affected.Hp = Math.Max(0, affected.Hp - damage);
                                if (ability.IsDotDetonator) affected.ActiveDotStacks = 0;
                                if (ability.IsDotApplicator) affected.ActiveDotStacks += ability.DotStacksApplied;
                                if (ability.IsPsychicFlare) affected.PsychicTrailPrimed = false;
                                affected.IsAlive = affected.Hp > 0;
                                if (reservations != null && damage > 0) reservations.ReleaseProjectedDamage(affected.UniqueId, damage);
                            }
                            if (pendingAttacks == null) Resolve();
                            else
                            {
                                if (reservations == null) throw new InvalidOperationException("A wave attack requires a reservation ledger.");
                                if (damage > 0) reservations.AddProjectedDamage(affected.UniqueId, damage);
                                pendingAttacks.Add(Resolve);
                            }
                        }
                        if (decision.Stage == 4) attacked = true;
                    }
                    else if (setup)
                    {
                        if (rule.DamageBonus <= 0 && rule.ExploitStacks <= 0 && rule.ArmorReduction <= 0
                            && !rule.ActivatesAugment && ability.MotiveForceDelta == 0
                            && !ability.IsPsychicTrail && !ability.IsVeilStabilizer && !ability.IsPull)
                            throw new NotSupportedException($"Arena has no setup effect for {ability.Name}.");
                        if (ability.IsPull)
                        {
                            foreach (UnitSnapshot enemy in Enemies.Where(e => e.IsAlive))
                            {
                                GridCell cell = plannedPull!.EnemyPositions[enemy.UniqueId];
                                enemy.GridX = cell.X;
                                enemy.GridY = cell.Y;
                            }
                            foreach (UnitSnapshot ally in Party.Where(a => a.HasGridPosition))
                                foreach (UnitSnapshot enemy in Enemies.Where(e => e.IsAlive))
                                    ally.DistanceToEnemies[enemy.UniqueId] =
                                        new GridCell(ally.GridX, ally.GridY).DistanceTo(new GridCell(enemy.GridX, enemy.GridY));
                            _squad.SetKillBox(plannedPull!.ShooterId, plannedPull.FollowupTargetId, plannedPull.KillBox.X, plannedPull.KillBox.Y);
                        }
                        target.AttackDamageBonus += rule.DamageBonus;
                        target.ExploitStacks += rule.ExploitStacks;
                        target.Armor = Math.Max(0, target.Armor - rule.ArmorReduction);
                        if (rule.ActivatesAugment)
                            target.ActiveAugments.Add(string.IsNullOrEmpty(ability.Guid) ? ability.Name : ability.Guid);
                        if (ability.IsPsychicTrail)
                        {
                            var primed = ability.IsBurstOrAoe
                                ? Enemies.Where(e => e.IsAlive && ability.AffectedEnemyIds.Contains(e.UniqueId))
                                : new[] { target }.AsEnumerable();
                            foreach (UnitSnapshot affected in primed) affected.PsychicTrailPrimed = true;
                        }
                    }
                    else if (ability.IsExtraTurn && rule.ExtraTurnAp <= 0)
                    {
                        throw new NotSupportedException($"Arena has no extra-turn AP for {ability.Name}.");
                    }
                    if (actor.MotiveForceStacks + ability.MotiveForceDelta < 0)
                        throw new InvalidOperationException("Ability spends more Motive Force than available.");
                    actor.MotiveForceStacks += ability.MotiveForceDelta;
                    long veilAfter = Math.Max(0L, (long)veilBefore + ability.VeilChange);
                    if (veilAfter > int.MaxValue) throw new InvalidOperationException("Veil value exceeds the arena's supported range.");
                    _squad.SetVeilDegradation((int)veilAfter);
                    if (ability.IsSelfDamage) actor.Hp -= ability.SelfDamageCost!.Value;

                    uses.TryGetValue(ability.Name, out int count);
                    count++;
                    uses[ability.Name] = count;
                    if (count >= rule.UsesPerTurn) ability.IsAvailable = false;
                    ActionLog.Add(new ArenaAction
                    {
                        UnitId = actor.UniqueId,
                        AbilityName = ability.Name,
                        TargetId = target.UniqueId,
                        Stage = decision.Stage,
                        ApBefore = before,
                        ApAfter = actor.Ap,
                        VeilBefore = veilBefore,
                        VeilAfter = _squad.VeilDegradation,
                        DispatchMilliseconds = dispatchMilliseconds
                    });
                    if (ability.IsExtraTurn && target.IsAlive && !target.IsIncapacitated
                        && ShouldControl(target))
                        RunTurn(target, rule.ExtraTurnAp, ref turnCount);
                }
            }
            finally
            {
                foreach (var item in originalAvailability) item.Key.IsAvailable = item.Value;
                if (extraTurnAp.HasValue) actor.Ap = normalAp;
            }
        }
    }
}
