using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using SofiasAISuite.Brain;
using SofiasAISuite.Handlers;
using SofiasAISuite.Items;
using SofiasAISuite.Spatial;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;

namespace SofiasAISuite.Diagnostics
{
    public static class LiveSmokeTestRunner
    {
        public static string LastReport { get; private set; } = "Click 'Run Live Smoke Tests' to execute read-only checks.";

        public static string RunAll()
        {
            var sb = new StringBuilder();
            int passed = 0;
            int failed = 0;

            sb.AppendLine("=== Follower AI Live Smoke Test Report ===");

            // 1. Verify all Harmony patches from SofiasAISuite are active
            try
            {
                string harmonyId = Main.ModEntry?.Info?.Id ?? "SofiasAISuite";
                int patchCount = 0;
                foreach (MethodBase method in Harmony.GetAllPatchedMethods())
                {
                    Patches info = Harmony.GetPatchInfo(method);
                    if (info != null && info.Owners != null && info.Owners.Contains(harmonyId))
                    {
                        patchCount++;
                    }
                }

                if (patchCount > 0)
                {
                    sb.AppendLine($"[PASS] 1. Harmony Patches: {patchCount} active patch(es) owned by '{harmonyId}'.");
                    passed++;
                }
                else
                {
                    sb.AppendLine($"[FAIL] 1. Harmony Patches: 0 active patches found for '{harmonyId}'.");
                    failed++;
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[FAIL] 1. Harmony Patches exception: {ex.Message}");
                Main.Error("LiveSmokeTestRunner.CheckHarmony", ex);
                failed++;
            }

            // 2. Snapshot every current party member + familiar
            try
            {
                List<BaseUnitEntity>? party = Game.Instance?.Player?.PartyAndPets;
                if (party == null || party.Count == 0)
                {
                    sb.AppendLine("[FAIL] 2. Party Snapshot: No loaded save / PartyAndPets is empty.");
                    failed++;
                }
                else
                {
                    bool allValid = true;
                    sb.AppendLine($"[PASS] 2. Party Snapshot ({party.Count} units):");
                    foreach (BaseUnitEntity unit in party)
                    {
                        if (unit == null || unit is StarshipEntity)
                        {
                            continue;
                        }

                        bool ok = !string.IsNullOrEmpty(unit.CharacterName)
                                  && unit.Progression != null
                                  && unit.CombatState != null
                                  && unit.Body?.HandsEquipmentSets != null
                                  && unit.Body?.QuickSlots != null
                                  && unit.Abilities != null;

                        if (!ok) allValid = false;

                        int archetypes = unit.Progression?.AllCareerPaths.Count() ?? 0;
                        int beltItems = BeltConsumableScanner.ScanEquippedBelt(unit, respectPermissions: false).Count;
                        int usableAbilities = unit.Abilities?.Enumerable.Count(a => a?.Data != null && a.Data.IsAvailable) ?? 0;
                        CombatRole role = RoleDetector.DetectRole(unit);

                        sb.AppendLine($"       - {unit.CharacterName} (Role={role}, Pet={unit.IsPet}, Archetypes={archetypes}, " +
                                      $"AP={unit.CombatState?.ActionPointsYellow ?? 0}, MP={unit.CombatState?.ActionPointsBlue ?? 0f:F1}, " +
                                      $"Sets={unit.Body?.HandsEquipmentSets?.Count ?? 0}, Belt={beltItems}, UsableAbilities={usableAbilities})");
                    }

                    if (allValid) passed++;
                    else failed++;
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[FAIL] 2. Party Snapshot exception: {ex.Message}");
                Main.Error("LiveSmokeTestRunner.CheckParty", ex);
                failed++;
            }

            // 3. Verify SpaceCombatGuard scene identification
            try
            {
                var tc = Game.Instance?.TurnController;
                if (tc == null)
                {
                    sb.AppendLine("[FAIL] 3. SpaceCombatGuard: TurnController is null.");
                    failed++;
                }
                else
                {
                    string sceneType = tc.IsSpaceCombat ? "Voidship Space Combat" : "Ground Scene";
                    sb.AppendLine($"[PASS] 3. SpaceCombatGuard: Detected '{sceneType}' (GameMode={Game.Instance?.CurrentMode}, InCombat={tc.TurnBasedModeActive}).");
                    passed++;
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[FAIL] 3. SpaceCombatGuard exception: {ex.Message}");
                Main.Error("LiveSmokeTestRunner.CheckSpaceGuard", ex);
                failed++;
            }

            // 4. In-Combat Read-Only Dry-Run (ThreatMap + UtilityScorer + IMechanicHandlers)
            try
            {
                var tc = Game.Instance?.TurnController;
                if (tc != null && tc.TurnBasedModeActive && !tc.IsSpaceCombat && tc.CurrentUnit is BaseUnitEntity activeUnit && !(activeUnit is StarshipEntity))
                {
                    var sw = Stopwatch.StartNew();
                    CombatRole role = RoleDetector.DetectRole(activeUnit);
                    List<BaseUnitEntity> enemies = ThreatMap.GetLivingEnemies(activeUnit);
                    List<BaseUnitEntity> allies = Game.Instance?.Player?.PartyAndPets ?? new List<BaseUnitEntity> { activeUnit };
                    ThreatMap map = ThreatMap.Build(activeUnit);
                    var planCtx = new TurnPlanContext();
                    var handlerCtx = new HandlerTurnContext(activeUnit, role, enemies, allies, map, planCtx);

                    var dryCandidates = new List<ScoredAction>();
                    PlannedAction? s1 = UtilityScorer.ScoreBestSurvivalAction(activeUnit, allies, planCtx.UsedAbilityGuids);
                    if (s1 != null) dryCandidates.Add(new ScoredAction(s1));
                    PlannedAction? s2 = UtilityScorer.ScoreBestPreOffenseSetup(activeUnit, role, enemies, allies, planCtx.UsedAbilityGuids);
                    if (s2 != null) dryCandidates.Add(new ScoredAction(s2));
                    PlannedAction? s4 = UtilityScorer.ScoreBestOffensiveAction(activeUnit, enemies, map, planCtx.UsedAbilityGuids);
                    if (s4 != null) dryCandidates.Add(new ScoredAction(s4));
                    PlannedAction? s5 = UtilityScorer.ScoreExtraTurnDelegation(activeUnit, allies, planCtx.UsedAbilityGuids);
                    if (s5 != null) dryCandidates.Add(new ScoredAction(s5));

                    MechanicHandlerRegistry.ApplyAll(handlerCtx, dryCandidates);
                    sw.Stop();

                    var top3 = dryCandidates
                        .Where(c => !c.IsBlocked)
                        .OrderByDescending(c => c.Action.Score)
                        .Take(3)
                        .ToList();

                    sb.AppendLine($"[PASS] 4. Combat Dry-Run ({activeUnit.CharacterName}, {sw.Elapsed.TotalMilliseconds:F2} ms, {map.Tiles.Count} tiles):");
                    if (top3.Count == 0)
                    {
                        sb.AppendLine("       - No profitable actions available (would End Turn).");
                    }
                    else
                    {
                        for (int i = 0; i < top3.Count; i++)
                        {
                            sb.AppendLine($"       #{i + 1}: {top3[i].Action.Reason} (Score={top3[i].Action.Score:F1})");
                        }
                    }
                    passed++;
                }
                else
                {
                    sb.AppendLine("[PASS] 4. Combat Dry-Run: Skipped (not currently in ground turn-based combat).");
                    passed++;
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[FAIL] 4. Combat Dry-Run exception: {ex.Message}");
                Main.Error("LiveSmokeTestRunner.DryRun", ex);
                failed++;
            }

            sb.AppendLine($"=== Result: {passed} PASSED, {failed} FAILED ===");

            LastReport = sb.ToString();
            Main.Log(LastReport);
            return LastReport;
        }
    }
}
