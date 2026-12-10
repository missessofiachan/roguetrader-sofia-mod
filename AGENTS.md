# AGENTS.md — Sofia's AI Suite (Warhammer 40,000: Rogue Trader)

## 1. Project Identity & Vision
**Sofia's AI Suite** (`SofiasAISuite`) is a modular Unity Mod Manager (UMM) mod for *Warhammer 40,000: Rogue Trader* that brings Skyrim-style follower autonomy, full-party Auto-Battler control, optional Voidship Space Combat AI, and optional Simultaneous Wave ("pseudo-RTwP") execution while preserving 100% of Rogue Trader's tabletop mechanics.

### Live-Switchable Combat Control Modes
1. **Skyrim Solo Mode (`SoloProtagonist`):** Player controls the Lord Captain manually; AI controls all companions, mercenaries, and persistent familiars/pets.
2. **Full Auto-Battler Mode (`FullAutoBattler`):** AI controls the entire party in combat—including the Lord Captain—while the player focuses on builds, gear, equipped belt consumables, and live tactical overrides.
3. **Custom Per-Unit Mode (`CustomPerUnit`):** Independent AI toggles, tactical role presets, and per-ability rules for every party member (including the Lord Captain and familiars).

Outside combat, **Skyrim Exploration Mode** keeps selection anchored on the Lord Captain so followers trail in formation, automatically triage HP/injuries using renewable healing or equipped belt Medkits, avoid spotted traps, and reload weapons post-combat.

---

## 2. Solution Layout, Naming & Runtime Targets
Never leave stale `FollowerAI` identifiers anywhere in code, namespaces, configs, or logs.

- **Display Name:** `Sofia's AI Suite`
- **UMM ID / Harmony ID / Folder:** `SofiasAISuite`
- **Root Namespace:** `SofiasAISuite`
- **Log Prefix:** `[SofiasAISuite]`
- **`Info.json` (flat at mod root):**
  - `"Id": "SofiasAISuite"`
  - `"DisplayName": "Sofia's AI Suite"`
  - `"AssemblyName": "SofiasAISuite.dll"`
  - `"EntryMethod": "SofiasAISuite.Main.Load"`
- **Multi-Project Solution (`SofiasAISuite.sln`):**
  - `SofiasAISuite.Core` (`netstandard2.0`): Pure C# decision engine, immutable snapshots, utility scorer, spatial math, mechanic handlers, settings schema, wave reservation ledger, and space combat math. **ZERO references to `UnityEngine`, `HarmonyLib`, `UnityModManager`, or Owlcat/Kingmaker assemblies.**
  - `SofiasAISuite` (`net481`): Thin Unity/UMM/Harmony adapter (`Main.cs`, Harmony patches, Owlcat state extractors, command dispatchers, UMM settings UI, IMGUI overlay HUD, and in-game smoke test runner). References `lib/umm/UnityModManager.dll` and `lib/umm/0Harmony.dll` with `Private="false"` — **NEVER copy UMM or Harmony DLLs into the deployed mod folder.**
  - `SofiasAISuite.Tests` (`net8.0`, xUnit): Fast native unit test suite referencing `SofiasAISuite.Core` so `dotnet test` runs in under 2 seconds without Unity, Mono, or game DLLs.
- **Reference Dumps (git-ignored):** `./refs/decompiled/` holds `ilspycmd` output of Rogue Trader's Managed DLLs (`Code.dll`, `RogueTrader.GameCore.dll`, `Owlcat.Runtime.Core.dll`, etc.).

---

## 3. Non-Negotiable Engineering Invariants
1. **Zero API Hallucination:** NEVER guess Owlcat/Kingmaker class names, namespaces, properties, or method signatures (do not confuse *Pathfinder: WotR* APIs with *Rogue Trader*). Always grep `./refs/decompiled/` first and verify the exact file and signature before writing or editing any Harmony patch or game adapter.
2. **Zero Softlocks:** Wrap every Harmony patch, tick loop, orchestrator step, and UI callback in `try/catch` blocks that log full stack traces via UMM logger (`GameLogFull.txt`) and cleanly yield/end the turn on error.
3. **Dual Watchdog & Loop Immunity:**
   - Enforce BOTH a per-turn action counter cap (`MaxActionsPerTurn`, default `15`) AND a wall-clock watchdog timer (`TurnWatchdogSeconds`, default `8.0s`; Space default `10.0s`; Wave default `14.0s`).
   - Maintain a per-turn `HashSet` of `(UnitId, AbilityBlueprintGuid, TargetKey)` attempts. Never retry a failed, cancelled, or zero-state-change action twice in the same turn.
4. **Dynamic Runtime Discovery (No Hardcoded Companion Lists):** Never hardcode companion names or ability GUIDs in core loops. Discover base companions, mercenaries, secret companions, DLC companions, and persistent familiars dynamically via player-faction party APIs (`!unit.IsMainCharacter` where applicable), and inspect live abilities, weapon sets, and equipped belt items at turn start.
5. **Ground vs. Space Combat Isolation:** Explicitly detect Voidship Space Combat, cutscenes, dialogue locks, loading screens, and scripted non-combat states. Ground `SpaceCombatGuard` routes Voidship turns to `SpaceCombatOrchestrator` ONLY when `Settings.SpaceCombat.EnableSpaceCombatAI` is enabled, and remains completely hands-off otherwise.
6. **Strict Belt-Only Consumables:** Followers may ONLY consume items equipped in their personal belt/quick slots—never pull items from shared backpack or cargo.
7. **Party-Only Settings Persistence Guard:** Only serialize `UnitProfiles` for the Lord Captain, recruited companions, custom mercenaries, and persistent companion familiars. NEVER persist transient enemies, allied NPCs, or temporary combat summons into settings JSON.
8. **Clean Concurrency Boundaries:** Simultaneous Wave execution applies ONLY to ground tactical combat. Voidship combat, cutscenes, tutorials, and Extra Turns (`Bring It Down!`, `Finest Hour!`, kill-reset bonus turns) MUST always fall back to sequential execution.

---

## 4. Directory Architecture
- `SofiasAISuite.Core/` (`netstandard2.0` — Engine-Agnostic)
  - `Snapshots/` — Immutable plain-C# records (`UnitSnapshot`, `AbilitySnapshot`, `BeltItemSnapshot`, `TileSnapshot`, `GridSnapshot`, `ShipSnapshot`, `SpaceGridSnapshot`)
  - `Abstractions/` — `ITimeProvider`, `IActionDispatcher`, `IGameAdapter`, `ILogSink`
  - `Settings/` — Versioned `SuiteSettings`, 8 sub-configs, `UnitTacticalProfile`, `AbilityRule` (`Normal` | `Prioritize` | `BossesOnly` | `Blocked`), built-in presets, schema migration, and party-only persistence guard
  - `Brain/` — `RoleDetector`, `PhasedTurnPlanner`, `UtilityScorer`, `WeaponSetEvaluator`, `TurnStateMachine`, `ActionLoopGuard`
  - `Spatial/` — `ThreatMap`, `CoverAndLosScorer`, `FriendlyFireSimulator`, `StepAsideSolver`
  - `Items/` — `BeltConsumableClassifier`, `ConsumablePolicy`, `OutOfCombatTriagePlanner`
  - `Handlers/` — `IMechanicHandler` interface + Base & All-DLC specialist handlers
  - `SpaceCombat/` — `StarshipNavigator`, `ShieldFacingEvaluator`, `BridgePostEvaluator`, `OrdnanceAndArcScorer`
  - `Concurrency/` — `WaveMode`, `WavePlanner`, `WaveReservationLedger`, `EnemySwarmFilter`
- `SofiasAISuite/` (`net481` — Rogue Trader UMM Adapter)
  - `Info.json`, `SofiasAISuite.csproj`, `Main.cs`
  - `Core/` — Harmony patches, `TurnOrchestrator`, `SpaceCombatGuard`, `Hotkeys`, `CombatSpeedupPatch`, `CameraSnapSuppressor`
  - `Adapters/` — Live Owlcat extractors (`OwlcatUnitExtractor`, `OwlcatGridExtractor`, `OwlcatSpaceExtractor`) and command dispatchers
  - `Exploration/` — `SoloSelectionController`, `OutOfCombatTriageRunner`, `PostCombatAutoReload`, `SpottedTrapAvoidance`
  - `SpaceCombat/` — `SpaceCombatOrchestrator`
  - `Concurrency/` — `WaveOrchestrator`, `CurrentUnitScope`, `InitiativeWavePatch`, `EnemySwarmRunner`, `WaveInterruptListener`
  - `Settings/` — `SettingsStore` (JSON file & `Profiles/*.json` I/O)
  - `UI/` — 8-tab UMM `SettingsUI` (`Ctrl+F10`) + draggable collapsible `CombatOverlayHUD` with Live Thought Ticker
  - `Diagnostics/` — `LiveSmokeTestRunner` & party blueprint dumper
- `SofiasAISuite.Tests/` (`net8.0` — xUnit Suite)
  - Builders (`UnitBuilder`, `GridBuilder`, `ShipBuilder`) + Phase 1–8B & Default QoL test fixtures

---

## 5. Phased Implementation Map (Phases 1–8B)

### Phase 1: Turn Orchestrator, Control Modes & Watchdog
- Implements `ControlMode` (`SoloProtagonist`, `FullAutoBattler`, `CustomPerUnit`), `SpaceCombatGuard`, `TurnOrchestrator` state machine (`Idle -> Thinking -> ExecutingAction -> WaitingForAnimation -> Complete`), watchdog timer, action cap, and loop deduplicator.
- Rebindable hotkeys: `F8` (Pause/Resume AI mid-turn), `F9` (Cycle Solo / Auto-Battler), `F10` (Toggle Combat HUD), `F7` (Manual Out-of-Combat Triage), `Ctrl+End` (Emergency Force End AI Turn).

### Phase 2: Skyrim Exploration, Out-of-Combat Triage & Belt Economy
- `SoloSelectionController`: anchors selection on Lord Captain outside combat; yields immediately on manual portrait click or party hotkey; pauses during dialogue/menus/bridge/world map; optionally re-selects Lord Captain after combat.
- `OutOfCombatTriage`: runs post-combat (1.5s delay) and on throttled exploration ticks; prioritizes renewable healing abilities first, then highest-Medicae companion with an equipped belt Medkit; honors `ReserveMedkitsPerUnit` (default 1) unless an ally has an injury or drops below `EmergencyMedkitBypassPercent` (35%).
- `BeltConsumableClassifier`: scans equipped belt/quick slots ONLY into `HealSelf`, `HealAlly`, `InjuryRemoval`, `CombatStimm`, `OffensiveGrenade`, `UtilityDeployable`, enforcing independent permission toggles.
- Extra QoL helpers: `PostCombatAutoReload`, `OutOfCombatSpottedTrapAvoidance`, `AutoPauseOnLordCaptainCritical` (in Auto-Battler mode at <= 25% HP), `RememberHudCollapseState`.

### Phase 3: Spatial Engine, Threat Maps & Friendly-Fire Geometry
- `ThreatMap`: scores reachable combat tiles on directional Half/Full Cover, active damaging `AreaEffect` hazards, AoO/melee exposure vs. tank engagement, weapon optimal range/LoS, and full `SizeRect` clearance for 2x2 units (Ulfar).
- `FriendlyFireSimulator`: enumerates all affected cells of AoE/Burst/Cone/Overpenetration patterns, blocks ally hits when `MaxAlliesInAoE == 0`, and runs `StepAsideSolver` (1–3 MP shift to open a clean firing lane).

### Phase 4: Multi-Phase Utility Brain, Role Inference & Auto-Battler
- `RoleDetector`: infers `MeleeTank`, `MeleeStriker`, `RangedBurst`, `RangedSniper`, `SupportOfficer`, `PsykerHybrid`, `Overseer`, or `AdaptiveHybrid` from live loadouts/archetypes (supports manual per-unit override).
- `WeaponSetEvaluator`: swaps between Weapon Set 1 and Set 2 when locked in melee, out of ammo with insufficient reload AP, or rotating for Arch-Militant Versatility.
- `PhasedTurnPlanner` 6-stage loop:
  1. Emergency Survival & Triage (heals, hazard escape, critical disengage)
  2. Pre-Offense Setup & Buffs (0-AP stances, Operative Exploits, Officer/Psyker buffs, boss Stimms)
  3. Reload, Weapon Swap & Tactical Positioning
  4. Primary Offense, AoE/Grenades & Momentum Heroic Acts (gated by min enemies or boss flag)
  5. Extra-Turn Delegation (`LordCaptainFirst` in Solo mode; highest kill potential in Auto-Battler mode)
  6. Post-Attack Cover Retreat with remaining MP

### Phase 5: Base & All-DLC `IMechanicHandler` Specialist Suite
Handlers attach dynamically via unit archetypes, features, equipped items, or pet links (`AppliesTo` + `ModifyActionScores`):
- **Psykers, Veil & *Processional of the Damned* (Idira, Heinrix, Psyker MC, Stella / Miraculist):** Enforce `MaxVeilDegradationThreshold`, stabilize Veil when approaching threshold, sequence `Psychic Trail` before `Psychic Flare`, and validate Grenade Launcher / Aeldari blast friendly-fire safety.
- **Bladedancer & Executioner (*Void Shadows* / Kibellah):** Enforce `SelfDamageMinHpFloorPercent` (35%) on HP-spending skills; apply Bleeding/Burning/Toxin before DoT detonation; chain multi-hop kill resets.
- **Overseer & Familiars (*Lex Imperialis* / Solomorne Anthar, Glaito, Servo-Skull, Psyber-Raven, Cyber-Mastiff, Cyber-Eagle):** Inherit owner AI enablement onto familiars, sequence Familiar Protocols, and score Arbites Shield positioning.
- **Motive Force & Ferrum Sanctum (*The Infinite Museion* / Eogunn Februs & Tech-Priests):** Boost Drain skills when Motive Force is low, Empower skills when high, and dynamically classify active cybernetic augmentation abilities on any party