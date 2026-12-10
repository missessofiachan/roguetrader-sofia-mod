using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.Pathfinding;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.Utility;
using SofiasAISuite.Brain;
using SofiasAISuite.Handlers;
using SofiasAISuite.Items;
using SofiasAISuite.Spatial;
using UnityEngine;

namespace SofiasAISuite.Diagnostics
{
    /// <summary>
    /// Read-only in-game health check. Never dispatches commands or mutates game state.
    /// Targets the adapter layer (live Owlcat API usage) that native unit tests cannot reach.
    /// </summary>
    public static class LiveSmokeTestRunner
    {
        public static string LastReport { get; private set; } = "Click 'Run Live Smoke Test' (works best inside a loaded save or active combat).";

        private static readonly string[] ExpectedPatchTargets =
        {
            "TurnController.Tick",
            "SelectionManagerBase.SwitchSelectionUnitInGroup",
            "CameraRig.ScrollTo",
            "TurnOrderQueue.get_UnitsOrder"
        };

        private sealed class Report
        {
            public readonly StringBuilder Sb = new StringBuilder();
            public int Pass, Warn, Fail, Skip;

            public void Ok(string m) { Pass++; Sb.AppendLine($"[PASS] {m}"); }
            public void W(string m) { Warn++; Sb.AppendLine($"[WARN] {m}"); }
            public void F(string m) { Fail++; Sb.AppendLine($"[FAIL] {m}"); }
            public void S(string m) { Skip++; Sb.AppendLine($"[SKIP] {m}"); }
            public void D(string m) { Sb.AppendLine($"       {m}"); }
        }

        public static string RunAll()
        {
            var r = new Report();
            var total = Stopwatch.StartNew();
            r.Sb.AppendLine($"=== Sofia's AI Suite Live Smoke Test ({DateTime.Now:HH:mm:ss}) ===");

            Run(r, "Harmony", CheckHarmony);
            Run(r, "Settings", CheckSettings);
            Run(r, "Scene", CheckScene);
            Run(r, "Party", CheckParty);
            Run(r, "Weapons", CheckWeaponAbilityDiscovery);
            Run(r, "Belt", CheckBelt);
            Run(r, "Combat", CheckCombatDryRun);
            Run(r, "Orchestrator", CheckOrchestratorState);

            total.Stop();
            r.Sb.AppendLine($"=== Result: {r.Pass} PASS, {r.Warn} WARN, {r.Fail} FAIL, {r.Skip} SKIP ({total.Elapsed.TotalMilliseconds:F0} ms) ===");

            LastReport = r.Sb.ToString();
            Main.Log(LastReport);
            return LastReport;
        }

        private static void Run(Report r, string name, Action<Report> check)
        {
            try { check(r); }
            catch (Exception ex)
            {
                r.F($"{name}: exception {ex.GetType().Name}: {ex.Message}");
                Main.Error($"LiveSmokeTestRunner.{name}", ex);
            }
        }

        // 1. Harmony: count + verify each expected patch target exists
        private static void CheckHarmony(Report r)
        {
            string id = Main.ModEntry?.Info?.Id ?? "SofiasAISuite";
            var owned = new List<string>();
            foreach (MethodBase m in Harmony.GetAllPatchedMethods())
            {
                Patches info = Harmony.GetPatchInfo(m);
                if (info?.Owners != null && info.Owners.Contains(id))
                {
                    owned.Add($"{m.DeclaringType?.Name}.{m.Name}");
                }
            }

            if (owned.Count == 0) { r.F($"Harmony: 0 patches owned by '{id}' (mod not enabled?)"); return; }

            var missing = ExpectedPatchTargets.Where(t => !owned.Contains(t)).ToList();
            if (missing.Count == 0) r.Ok($"Harmony: {owned.Count} patches active, all {ExpectedPatchTargets.Length} core targets present");
            else r.W($"Harmony: {owned.Count} active, missing: {string.Join(", ", missing)}");
        }

        // 2. Settings: JSON sub-configs non-null and runtime sync consistent
        private static void CheckSettings(Report r)
        {
            var s = Main.SuiteSettings;
            if (s == null) { r.F("Settings: SuiteSettings is null"); return; }

            var gen = s.General;
            var wave = s.WaveConcurrency;
            var diag = s.Diagnostics;
            if (gen == null || wave == null || diag == null || s.Exploration == null || s.CombatGlobal == null
                || s.Dlc == null || s.HudAndPacing == null || s.SpaceCombat == null)
            {
                r.F("Settings: one or more sub-configs are null");
                return;
            }

            bool synced = Main.Settings != null
                          && (int)Main.Settings.ActiveControlMode == (int)gen.ControlMode
                          && Main.Settings.MaxActionsPerTurn == gen.MaxActionsPerTurn;
            if (synced) r.Ok($"Settings: profile '{s.ActiveProfileName}', mode {gen.ControlMode}, wave {wave.WaveMode}, paused={Core.ControlModeState.IsPaused}");
            else r.W("Settings: JSON settings and runtime settings out of sync (open/close Ctrl+F10 to resync)");

            if (diag.VerboseLogging) r.D("Note: VerboseLogging is ON (log will be noisy)");
        }

        // 3. Scene detection
        private static void CheckScene(Report r)
        {
            var tc = Game.Instance?.TurnController;
            if (tc == null) { r.S("Scene: TurnController unavailable (main menu?)"); return; }
            string scene = tc.IsSpaceCombat ? "Voidship Space Combat" : "Ground";
            r.Ok($"Scene: {scene} | GameMode={Game.Instance?.CurrentMode} | TurnBased={tc.TurnBasedModeActive} | PlayerTurn={tc.IsPlayerTurn}");
        }

        // 4. Party snapshot integrity + AI control status
        private static void CheckParty(Report r)
        {
            List<BaseUnitEntity>? party = Game.Instance?.Player?.PartyAndPets;
            if (party == null || party.Count == 0) { r.S("Party: no save loaded"); return; }

            int bad = 0;
            foreach (BaseUnitEntity u in party)
            {
                if (u == null || u is StarshipEntity) continue;
                bool ok = !string.IsNullOrEmpty(u.CharacterName) && u.Progression != null && u.CombatState != null
                          && u.Body?.HandsEquipmentSets != null && u.Abilities != null && u.Health != null;
                if (!ok) bad++;

                r.D($"{(ok ? "✓" : "✗")} {u.CharacterName,-18} Role={RoleDetector.DetectRole(u),-14} AI={Core.ControlModeState.ShouldAiControlUnit(u),-5} " +
                    $"HP={UtilityScorer.GetHpPercent(u):F0}% AP={u.CombatState?.ActionPointsYellow ?? 0} MP={u.CombatState?.ActionPointsBlue ?? 0f:F1}" +
                    (u.IsPet ? $" (pet of {u.Master?.CharacterName})" : ""));
            }

            if (bad == 0) r.Ok($"Party: {party.Count} units snapshot cleanly");
            else r.F($"Party: {bad} unit(s) with null core parts");
        }

        // 5. Regression check: weapon attacks must be discoverable (SourceItem != null bug)
        private static void CheckWeaponAbilityDiscovery(Report r)
        {
            List<BaseUnitEntity>? party = Game.Instance?.Player?.Party;
            if (party == null || party.Count == 0) { r.S("Weapons: no save loaded"); return; }

            int noAttacks = 0;
            foreach (BaseUnitEntity u in party)
            {
                if (u == null || u is StarshipEntity) continue;
                var set = u.Body?.CurrentHandsEquipmentSet;
                ItemEntityWeapon? primary = set?.PrimaryHand?.MaybeWeapon;
                int attacks = (primary?.Abilities?.Count(a => a?.Data != null && !UtilityScorer.IsReloadAbility(a.Data)) ?? 0)
                              + (set?.SecondaryHand?.MaybeWeapon?.Abilities?.Count(a => a?.Data != null && !UtilityScorer.IsReloadAbility(a.Data)) ?? 0);

                string ammo = primary?.Blueprint != null && !primary.Blueprint.IsMelee && primary.Blueprint.WarhammerMaxAmmo > 0
                    ? $" ammo {primary.CurrentAmmo}/{primary.Blueprint.WarhammerMaxAmmo}" : "";
                r.D($"{u.CharacterName,-18} weapon='{primary?.Name ?? "none"}' attacks={attacks}{ammo}");
                if (attacks == 0) noAttacks++;
            }

            if (noAttacks == 0) r.Ok("Weapons: every party member has discoverable weapon attacks");
            else r.W($"Weapons: {noAttacks} unit(s) have no weapon attacks (unarmed, or discovery regression)");
        }

        // 6. Belt scan
        private static void CheckBelt(Report r)
        {
            List<BaseUnitEntity>? party = Game.Instance?.Player?.Party;
            if (party == null || party.Count == 0) { r.S("Belt: no save loaded"); return; }

            int total = 0, permitted = 0;
            foreach (BaseUnitEntity u in party)
            {
                if (u == null || u is StarshipEntity) continue;
                var all = BeltConsumableScanner.ScanEquippedBelt(u, respectPermissions: false);
                var ok = BeltConsumableScanner.ScanEquippedBelt(u, respectPermissions: true);
                total += all.Count;
                permitted += ok.Count;
                if (all.Count > 0)
                {
                    r.D($"{u.CharacterName,-18} {string.Join(", ", all.Select(i => $"{i.Item.Name}[{i.Category}x{i.RemainingUses}{(ok.Contains(i) ? "" : ",blocked")}]"))}");
                }
            }
            r.Ok($"Belt: {total} classified belt item(s), {permitted} usable under current permissions");
        }

        // 7. Combat dry-run: ThreatMap, path reconstruction, scorer, handlers, full planner
        private static void CheckCombatDryRun(Report r)
        {
            var tc = Game.Instance?.TurnController;
            if (tc == null || !tc.TurnBasedModeActive || tc.IsSpaceCombat || !(tc.CurrentUnit is BaseUnitEntity unit) || unit is StarshipEntity)
            {
                r.S("Combat: not in ground turn-based combat (start a fight for the full dry-run)");
                return;
            }

            if (!unit.IsInPlayerParty)
            {
                r.S($"Combat: current unit '{unit.CharacterName}' is an enemy; run again on a party turn");
                return;
            }

            var sw = Stopwatch.StartNew();
            CombatRole role = RoleDetector.DetectRole(unit);
            List<BaseUnitEntity> enemies = ThreatMap.GetLivingEnemies(unit);
            List<BaseUnitEntity> allies = Game.Instance?.Player?.PartyAndPets ?? new List<BaseUnitEntity> { unit };
            ThreatMap map = ThreatMap.Build(unit);
            double mapMs = sw.Elapsed.TotalMilliseconds;

            r.D($"Unit={unit.CharacterName} Role={role} Enemies={enemies.Count} AP={unit.CombatState?.ActionPointsYellow} MP={unit.CombatState?.ActionPointsBlue:F1}");

            // ThreatMap
            float mp = unit.CombatState?.ActionPointsBlue ?? 0f;
            if (map.Tiles.Count == 0) r.F("ThreatMap: 0 tiles (pathfinding failure)");
            else if (map.Tiles.Count == 1 && mp > 1f) r.W($"ThreatMap: only current tile found despite {mp:F1} MP (reachability issue)");
            else r.Ok($"ThreatMap: {map.Tiles.Count} tiles in {mapMs:F1} ms");

            for (int i = 0; i < Math.Min(3, map.Tiles.Count); i++)
            {
                var t = map.Tiles[i];
                r.D($"Tile #{i + 1}: MP={t.MpCost:F1} Total={t.TotalScore:F1} [Cover={t.CoverScore:F0} LoS={t.RangeAndLosScore:F0} AoO={t.AoOScore:F0} Hazard={t.HazardPenalty:F0}]");
            }

            // Path reconstruction regression check (empty vectorPath bug)
            TileScore? moveTile = map.Tiles.FirstOrDefault(t => t.MpCost > 0.5f);
            if (moveTile == null) r.S("PathBuilder: no reachable non-current tile to test");
            else
            {
                ForcedPath? path = PathBuilder.BuildCombatMovePath(unit, moveTile.Node, mp);
                if (path?.vectorPath != null && path.vectorPath.Count >= 2) r.Ok($"PathBuilder: rebuilt {path.vectorPath.Count}-point path to tile (MP {moveTile.MpCost:F1})");
                else r.F("PathBuilder: failed to rebuild movement path (AI will not move)");
            }

            // Scorer stages + handlers
            var planCtx = new TurnPlanContext();
            var handlerCtx = new HandlerTurnContext(unit, role, enemies, allies, map, planCtx);
            var cands = new List<(string stage, PlannedAction? a)>
            {
                ("S1 Survival", UtilityScorer.ScoreBestSurvivalAction(unit, allies, planCtx.UsedAbilityGuids)),
                ("S2 Setup", UtilityScorer.ScoreBestPreOffenseSetup(unit, role, enemies, allies, planCtx.UsedAbilityGuids)),
                ("S4 Offense", UtilityScorer.ScoreBestOffensiveAction(unit, enemies, map, planCtx.UsedAbilityGuids)),
                ("S5 ExtraTurn", UtilityScorer.ScoreExtraTurnDelegation(unit, allies, planCtx.UsedAbilityGuids))
            };

            var scored = cands.Where(c => c.a != null).Select(c => (c.stage, s: new ScoredAction(c.a!))).ToList();
            MechanicHandlerRegistry.ApplyAll(handlerCtx, scored.Select(x => x.s).ToList());

            foreach (var c in cands)
            {
                var match = scored.FirstOrDefault(x => x.stage == c.stage);
                if (c.a == null) r.D($"{c.stage,-13}: (none)");
                else if (match.s.IsBlocked) r.D($"{c.stage,-13}: BLOCKED by handler ({match.s.BlockReason}) — {c.a.Reason}");
                else r.D($"{c.stage,-13}: {c.a.Reason} (Score={c.a.Score:F1})");
            }

            bool hasOffense = cands[2].a != null;
            if (enemies.Count > 0 && !hasOffense)
                r.W("Offense: no attack candidate from current position (out of range/LoS, or no weapon attacks) — planner should move");
            else if (hasOffense) r.Ok("Offense: attack candidate found");

            // Full planner decision (what the AI would actually do next)
            PlannedAction decision = PhasedTurnPlanner.PlanNextAction(unit, new TurnPlanContext());
            sw.Stop();
            if (decision.Kind == ActionKind.EndTurn && enemies.Count > 0 && (unit.CombatState?.ActionPointsYellow ?? 0) > 0)
                r.W($"Planner: would END TURN with AP left and enemies alive ({decision.Reason})");
            else r.Ok($"Planner: next action = {decision.Kind} — {decision.Reason}");
            r.D($"Total planning time: {sw.Elapsed.TotalMilliseconds:F1} ms");
        }

        // 8. Orchestrator / watchdog health
        private static void CheckOrchestratorState(Report r)
        {
            r.Ok($"Orchestrator: ground={Core.TurnOrchestrator.State}, wave={(Concurrency.WaveOrchestrator.IsWaveActive ? "active" : "idle")}, " +
                 $"space={SpaceCombat.SpaceCombatOrchestrator.State}, swarm={(Concurrency.EnemySwarmRunner.IsSwarmActive ? "active" : "idle")}");
            r.D($"Last AI decision: {Core.TurnOrchestrator.LastDecisionSummary}");
        }

        public static void CopyReportToClipboard()
        {
            GUIUtility.systemCopyBuffer = LastReport;
            Main.Log("Live Smoke Test report copied to clipboard.");
        }
    }
}
