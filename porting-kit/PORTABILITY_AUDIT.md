# Portability Audit — Sofia's AI Suite

This audit classifies every source file in the repository (`SofiasAISuite.Core`, `SofiasAISuite`, and `SofiasAISuite.Tests`) into three portability buckets for porting to other C#/Unity RPGs or non-C# engines (e.g., Baldur's Gate 3 Lua, Python, GDScript).

---

## 1. Boundary & Dependency Leak Audit
- **`SofiasAISuite.Core` (`netstandard2.0`):** **ZERO leaks.** Verified zero references to Unity, Harmony, UnityModManager, or any game-specific assemblies. Only depends on `Newtonsoft.Json` for forward-compatible JSON settings serialization.
- **`SofiasAISuite.Tests` (`net8.0`):** **ZERO leaks.** Runs 37/37 tests natively in ~49 ms with zero game DLLs.

---

## 2. File Classification

### Bucket A — Direct Reuse (C# Shared NuGet / Git Submodule Library — Zero Edits Required)
These files in `SofiasAISuite.Core` can be extracted directly into a shared cross-game C# library (`TacticalAI.Core`):
- `SofiasAISuite.Core/Snapshots/CoreSnapshots.cs` — Plain-C# immutable/DTO records (`UnitSnapshot`, `AbilitySnapshot`, `BeltItemSnapshot`, `TileSnapshot`, `ITimeProvider`, `FakeTimeProvider`, `IActionDispatcher`)
- `SofiasAISuite.Core/Logic/ControlAndWatchdog.cs` — `ControlEvaluator` (Solo / Auto-Battler / CustomPerUnit / Pause / Non-Ground guard) & `TurnWatchdogAndGuard` (wall-clock watchdog, action cap, anti-loop deduplicator)
- `SofiasAISuite.Core/Logic/SpatialEngine.cs` — `ThreatMapScorer`, `FriendlyFireEngine`, and `FindStepAsideTile`
- `SofiasAISuite.Core/Logic/HudVisibilityLogic.cs` — `HudStateController` (cutscene/dialogue/loading visibility gate)
- `SofiasAISuite.Core/Logic/ConcurrencyEngine.cs` — `CoreReservationLedger` (Tile Locks, Overkill Damage, Support Locks, Hot Firing Lanes), `WaveClusterLogic` (Mode A / Mode B / Enemy Swarm), and `CircuitBreakerState`
- `SofiasAISuite.Core/Settings/SuiteSettings.cs` — Versioned JSON settings schema, presets, partial-JSON migration, party-only persistence guard, and `AbilityRule` evaluator
- `SofiasAISuite.Core/Settings/CoreSettings.cs` — Lightweight XML-serializable settings model

### Bucket B — Refactorable Pattern (Light Renaming to Generalize RPG Terminology)
These files contain universal tactical RPG logic that uses a few game-flavored names (e.g., `MedicaeSkill` → `HealingSkill`, `MotiveForceStacks` → `BuilderResourceStacks`, `VeilDegradation` → `RiskMeter`):
- `SofiasAISuite.Core/Logic/ExplorationAndBeltEngine.cs` — Solo exploration selection, out-of-combat triage, reserve-item policy, and equipped-consumable classifier
- `SofiasAISuite.Core/Logic/CombatBrainEngine.cs` — `RoleInferenceEngine`, `WeaponSetEngine`, and 6-stage `PhasedTurnEngine`
- `SofiasAISuite.Core/Logic/DlcHandlersEngine.cs` — Archetype mechanic handlers (see `MECHANIC_HANDLERS_CATALOG.md`)
- `SofiasAISuite.Core/Logic/SpaceCombatEngine.cs` — Directional-shield / naval / vehicle combat math (reusable for any hex-grid ship/mech/vehicle tactical game)
- `SofiasAISuite/Settings/SettingsStore.cs` — JSON file & `Profiles/*.json` I/O (swap `ModEntry.Path` for any target mod directory path)

### Bucket C — Game-Specific Throwaway (Reimplement via `GAME_ADAPTER_CONTRACT.md`)
These files are thin engine/mod-loader adapters specific to the host game and should be rewritten against the target engine's native API:
- `SofiasAISuite/Main.cs`, `SofiasAISuite/Settings.cs`, `SofiasAISuite/Core/ControlMode.cs`, `SofiasAISuite/Core/Hotkeys.cs`, `SofiasAISuite/Core/TurnOrchestrator.cs`
- `SofiasAISuite/Brain/*` (live entity wrappers around `PhasedTurnPlanner`, `RoleDetector`, `UtilityScorer`, `WeaponSetEvaluator`)
- `SofiasAISuite/Spatial/*` (`ThreatMap.cs`, `FriendlyFireSimulator.cs` — grid & pattern extractors)
- `SofiasAISuite/Exploration/*` (`SoloSelectionController.cs`, `OutOfCombatTriage.cs`, `PostCombatAutoReload.cs`, `SpottedTrapAvoidance.cs`)
- `SofiasAISuite/Items/BeltConsumableScanner.cs`
- `SofiasAISuite/Handlers/*` (live entity bindings for the 6 specialist handlers)
- `SofiasAISuite/SpaceCombat/*` (live vehicle/ship turn orchestrator & navigation adapter)
- `SofiasAISuite/Concurrency/*` (`CurrentUnitScope.cs`, `InitiativeWavePatch.cs`, `EnemySwarmRunner.cs`, `WaveOrchestrator.cs`, `WaveReservationLedger.cs`, `WaveInterruptListener.cs`)
- `SofiasAISuite/UI/CombatOverlayHUD.cs`, `SofiasAISuite/UI/SettingsUI.cs`, `SofiasAISuite/Diagnostics/LiveSmokeTestRunner.cs`
