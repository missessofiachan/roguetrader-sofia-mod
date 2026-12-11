# Sofia's AI Suite - development handoff

Status as of 11 December 2026. Latest implementation commit: `8b113e5`
("Add experimental ability audit and party synergy foundations"). The latest
installed build is **experimental**. The requested ability audit, squad synergy
engine, and ten tactical benchmarks are **not complete**, and the live changes
have not been verified through an in-game playtest.

## Project and safety context

- [README](README.md) describes the existing mod, controls, configuration,
  builds, and experimental limitations. [AGENTS.md](AGENTS.md) contains the
  project-specific engineering invariants.
- The solution consists of an engine-independent `netstandard2.0` core, a
  `net481` game adapter, and a `net8.0` xUnit project.
- **The headless and live planners are separate implementations.** Passing
  core tests does not establish that the live adapter makes the same decisions.
- Before changing a game adapter or Harmony patch, verify the exact Rogue Trader
  API against the game assemblies and the partial, git-ignored reference dump
  at `SofiasAISuite/refs/decompiled/`. Do not guess Owlcat signatures.
- Preserve the watchdogs, manual takeover, space/ground isolation, extra-turn
  restrictions, party-only settings persistence, and belt-only consumable rules.
  Never deploy UMM or Harmony DLLs with the mod.

## Completed or partially implemented

### Ability coverage and diagnostics

- [AbilityTagClassifier](SofiasAISuite.Core/Brain/AbilityTagClassifier.cs) and
  [LiveAbilityTagClassifier](SofiasAISuite/Brain/LiveAbilityTagClassifier.cs)
  provide multi-tag **evidence** from selected verified direct and nested game
  actions, including damage, several forms of healing, DoTs, movement, and
  extra turns. Evidence from a conditional branch does not prove execution.
- [AbilityAuditReporter](SofiasAISuite/Diagnostics/AbilityAuditReporter.cs)
  adds **Audit Current Party Abilities** in Diagnostics. It scans active party
  and pets, weapon sets, and equipped belt items, reporting tags, targeting,
  and unit-eligible handlers. Every entry remains `UNCLASSIFIED` deliberately:
  the scan is not exhaustive and does not establish handler coverage.
- [MissedOpportunityTracker](SofiasAISuite/Diagnostics/MissedOpportunityTracker.cs)
  and [AbilityOpportunityLedger](SofiasAISuite.Core/Brain/AbilityOpportunityLedger.cs)
  implement optional sampled post-combat reporting and rejection counts.
  Sampling every 0.5 seconds and on observed turn/cast starts can miss events;
  execution starts can include cancelled casts. Reports do not prove an ability
  was usable or never successfully cast.
- [AbilityCorrectnessGuard](SofiasAISuite.Core/Brain/AbilityCorrectnessGuard.cs)
  contains pure predicates for redundant buffs, useful healing, wasteful armor
  shred, and projected HP costs. The
  [live duplicate-buff guard](SofiasAISuite/Brain/LiveAbilityCorrectnessGuard.cs)
  is intentionally narrow: it applies only to a simple, verified
  non-stacking buff with no independent effects.
- The live scorer conservatively withholds detected caster-targeted direct
  damage when its maximum final HP cost is unknown. This is not a complete
  self-damage or HP-floor guarantee.
- [Ability component catalog](docs/ability-component-catalog.md) records the
  verified APIs and known gaps. It is not a complete base-game/DLC catalog.

### Party tactics, safety and exploration

- [SquadBlackboard](SofiasAISuite.Core/Synergy/SquadBlackboard.cs) provides
  focus-target, remaining-actor, Veil and kill-box state for the implemented
  uses; it is not the requested comprehensive live priming map. A configurable
  focus-fire bonus and heuristic extra-turn recipient scoring are integrated
  in live planning.
- [WaveMicroOrdering](SofiasAISuite.Core/Synergy/WaveMicroOrdering.cs) and
  [WaveOrchestrator](SofiasAISuite/Concurrency/WaveOrchestrator.cs) provide
  initial setup ordering. The gate waits for a detected setup/emergency command
  to finish or for the unit to move on, but does not prove its effect succeeded.
  Wave damage reservations are estimates, and destination-footprint
  reservations do not ensure collision-free paths.
- Critical Lord Captain health can pause ground AI, including wave routing;
  resuming does not re-pause until health recovers or combat ends. Already
  running commands may finish. Familiar control can inherit its owner's toggle,
  including custom-per-unit mode.
- Combat and exploration triage use equipped belt items, respect medkit
  reserves with injury/emergency exceptions, and improve treatment selection.
  Post-combat reload and other baseline features exist; see the README.
- [SpottedTrapAvoidance](SofiasAISuite/Exploration/SpottedTrapAvoidance.cs)
  currently samples five points on a straight line against active area effects;
  it does not demonstrate detection of every spotted trap or the actual
  navigated path. Missing state or an exception can result in a safe return.

### Headless benchmark work

[HeadlessCombatSimulator](SofiasAISuite.Tests/Benchmarks/HeadlessCombatSimulator.cs)
uses core logic and records actions. The
[benchmark tests](SofiasAISuite.Tests/Benchmarks/PartySynergyBenchmarkTests.cs)
include simplified scenarios and negative cases:

| Requested puzzle | Current state |
| --- | --- |
| Officer spotlight | Simplified auto-battler and Solo recipient selection; not live validation. |
| Pull to burst | Simplified pull and follow-up with unavailable/unsafe follow-up cases. Open single-cell grid and static line-of-sight hints; no realistic cover or post-move LoS. |
| Exploit, shred, sniper | Simplified core scenario. |
| Strategist zones and repositioning | Not implemented as the requested benchmark. |
| DoT and Executioner | Simplified core scenario including HP floor. |
| Overseer and familiar relay | Owner-control inheritance is tested; relay positioning and protocol combo benchmark remains missing. |
| Motive Force and augment | Simplified core cycle scenario. |
| Psychic Trail and Flare | Simplified Veil/sequence and explicit friendly-fire facts, not actual game geometry. |
| Wave ordering and split | One dispatch per unit with estimated projected damage; not full wave execution or proof of collision-free paths. |
| Triage and reload | Simplified emergency/reserve/pause and post-combat behavior; live behavior remains unverified. |

There is no honest 10/10 Tactical IQ report yet. The simulator is not a
complete Rogue Trader combat model, and its individual latency assertions are
not the requested end-of-run aggregate report.

## Validation and installed build

- On 10 December 2026, the solution built with **zero warnings** using
  `-p:AutoDeploy=false -warnaserror`, and all **163 tests passed**. This is the
  last recorded verification, not a claim about a later environment.
- The resulting experimental build was installed while the game was not
  detected as running. Both assemblies and `Info.json` were compared to build
  outputs; existing `Settings.json` and `Settings.xml` hashes were unchanged.
  There has been no confirmed in-game playtest.
- The previous installed binaries were backed up under the session directory
  `files/pre-pull-deploy/`; session storage is not a permanent backup.
- Local game files:
  `/var/mnt/nvme-game-1/SteamLibrary/steamapps/common/Warhammer 40,000 Rogue Trader/`.
  The installed mod is under:
  `/var/mnt/nvme-game-1/SteamLibrary/steamapps/compatdata/2186680/pfx/drive_c/users/steamuser/AppData/LocalLow/Owlcat Games/Warhammer 40000 Rogue Trader/UnityModManager/SofiasAISuite/`.
  These are machine-specific paths and may change.

The last verified local build used an isolated SDK/cache. From the repository
root, if it still exists:

```bash
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_CLI_HOME=/var/mnt/nvme-game-1/sofia-synergy-00c61cd3
export NUGET_PACKAGES="$DOTNET_CLI_HOME/nuget"
export NUGET_HTTP_CACHE_PATH="$DOTNET_CLI_HOME/nuget-http"
DOTNET="$DOTNET_CLI_HOME/dotnet/dotnet"
"$DOTNET" build SofiasAISuite.sln --no-restore -p:AutoDeploy=false -warnaserror
"$DOTNET" test SofiasAISuite.Tests/SofiasAISuite.Tests.csproj --no-build --no-restore
```

The adapter needs local game/UMM references. The project's default `RTModDir`
may not point to the library above; inspect it before enabling automatic
deployment. Before any new install, check whether the game is running, back up
the current binaries, deploy both mod assemblies and `Info.json`, and verify
file matches and unchanged settings.

## Remaining work / suggested order

1. **Playtest and establish a baseline:** with a safe save, exercise Solo and
   auto-battler turns, pause/resume, triage, familiar inheritance, diagnostics,
   and then experimental waves. Capture UMM/game logs and distinguish test
   evidence from assumptions. Verify space combat and interrupt isolation.
2. **Finish the ability audit:** inspect more decompiled components and runtime
   actions/facts for target shapes, costs, cooldowns and each requested effect.
   Handle conditional/custom behavior conservatively. Add explicit
   `OK`/`UNCLASSIFIED`/`NEEDS HANDLER` only when supported by evidence; validate
   live legality and avoid silently ignoring unknown abilities.
3. **Complete correctness and telemetry:** cover mixed effects, non-stacking
   buffs, armor and deflection shred, healing thresholds, forced movement and
   cover/tank engagement, and setup expiration with actual remaining actors.
   Use verified live resources, ammo, range, LoS, faction, Veil and HP state.
   Track successful casts and rejection causes throughout combat without
   implying sampled observations are complete.
4. **Build the full squad engine:** maintain live round actors and enemy/tile
   priming after allied actions; implement modular setup/payoff, safe pull
   kill-box, strategist zones and zone-seeking, DoT detonation, Officer routing,
   familiar relay, Motive Force/psychic timing, and lane/flanking rules. Add the
   missing `AlliesSeekStrategistZones` toggle and useful synergy ticker output.
   Prove actual wave ordering, extra-turn sequential fallback, reservation
   release, and movement safety.
5. **Complete all ten benchmarks:** implement the missing zone and familiar
   puzzles, expand the partial cases and full sequential/wave action execution,
   include large-unit path/footprint collision checks and realistic safety
   inputs, and report genuine per-benchmark results plus average per-unit
   planning latency under 15 ms. Do not equate passing simulator tests with
   live behavior or claim 10/10 until all requested assertions really pass.
6. Run targeted tests, the warning-free full build and suite, then perform and
   document in-game smoke tests before another installation.
