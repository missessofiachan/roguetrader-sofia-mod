# Sofia's AI Suite — *Warhammer 40,000: Rogue Trader*

**Sofia's AI Suite** (`SofiasAISuite`) is a modular Unity Mod Manager (UMM) mod for *Warhammer 40,000: Rogue Trader* that brings Skyrim-style follower autonomy, Full-Party Auto-Battler control, optional Voidship Space Combat AI, and optional Simultaneous Wave ("pseudo-RTwP") execution while preserving 100% of Rogue Trader's tabletop mechanics.

---

## Features

### Live-Switchable Combat Control Modes
- **Solo Protagonist (`SoloProtagonist` — Default):** You control the Lord Captain manually; AI controls all companions, mercenaries, and companion-owned familiars.
- **Full Auto-Battler (`FullAutoBattler`):** AI controls the entire party including the Lord Captain, with automatic critical-HP safety pause (`<= 25%` HP) so you can step in before a game over. After resuming, the alert re-arms when HP rises above the threshold or combat ends; already-running game commands may still finish.
- **Custom Per-Unit (`CustomPerUnit`):** Independent AI toggles, tactical role presets, belt-consumable overrides, and per-ability rules (`Normal` | `Prioritize` | `Bosses Only` | `Blocked`) for every party member.
- **Familiar control:** When owner inheritance is enabled, familiars follow their owner's AI-control setting, including in Custom Per-Unit mode. Disable inheritance to use a familiar's own custom toggle.

### Skyrim Exploration & Belt-Slot Economy
- **Solo Exploration Mode:** Keeps selection anchored on the Lord Captain so followers trail in formation, automatically yielding if you click a companion portrait or press a party hotkey.
- **Out-of-Combat Triage:** Automatically heals HP and fresh injuries post-combat and during exploration—prioritizing free/renewable healing first, then the highest-Medicae companion with an equipped belt Medkit while preserving reserve stock (`ReserveMedkitsPerUnit`).
- **Strict Belt-Only Consumables:** Followers only ever use items equipped in their personal belt/quick slots—never pulling from shared cargo or backpack. Combat and exploration triage preserve the configured medkit reserve unless the patient has a fresh injury or falls below the configured emergency threshold.
- **Post-Combat Auto-Reload & Spotted Trap Avoidance:** Automatically reloads partially empty ranged weapons 1 second after combat ends and avoids walking through active environmental hazards during triage.

### Tactical Spatial Brain & All-DLC Specialist Handlers
- **Spatial ThreatMap & Friendly-Fire Geometry:** Evaluates directional Half/Full Cover, active ground hazards, melee AoO exposure, weapon range bands, 2x2 `SizeRect` clearance (Ulfar), and exact AoE/Burst patterns with **Step-Aside Search** (1–3 MP shift for a clean firing lane).
- **Focus-fire coordination:** Party Synergy Strength in the Tactics tab adjusts a shared focus-target bonus (set it to zero to disable it). In sequential turns, extra-turn recipient scoring includes an approximate usable weapon-damage estimate and a configurable Solo-mode Lord Captain bonus. Optional initial wave ordering waits for detected setup or emergency commands to finish, or for their unit to move on, before dispatching other units; a finished command does not guarantee its effect succeeded.
- **Partial ability evidence scan:** The Diagnostics tab can log party, weapon-set, and equipped-belt abilities. It recognizes some direct actions and selected nested action lists; all entries remain `UNCLASSIFIED` because effects are not exhaustively inspected. Nested evidence may come from conditional branches and is not proof that an effect will occur. Optional missed-opportunity logging samples off-cooldown or bonus-use abilities every 0.5 seconds and at observed turn and cast starts; it is not a completeness or correctness guarantee.
- **Conservative self-damage safeguard:** Abilities with detected direct damage inside a caster-targeted action are withheld because their maximum final HP cost is not yet verified. Other self-damage mechanisms remain unclassified, so this is not a complete HP-floor guarantee.
- **Dynamic Role Inference & Weapon-Set Swapping:** Automatically infers roles (`MeleeTank`, `MeleeStriker`, `RangedBurst`, `RangedSniper`, `SupportOfficer`, `PsykerHybrid`, `AdaptiveHybrid`) for any custom Lord Captain or mercenary build.
- **Base & All-DLC Specialist Handlers:**
  - *Psykers, Veil & Processional of the Damned:* Veil Degradation cap, Veil stabilization, `Psychic Trail` → `Psychic Flare` sequencing.
  - *Bladedancer & Executioner (Void Shadows):* Strict HP floor on self-damage skills, DoT application → detonation sequencing, multi-hop kill chaining.
  - *Overseer & Familiars (Lex Imperialis):* Familiar AI inheritance, Familiar Protocols, Arbites Shield tactics.
  - *Motive Force & Ferrum Sanctum (The Infinite Museion):* Drain when low / Empower when high, dynamic cybernetic augmentation scoring.
  - *Navigator, 2x2 Large Units & Arch-Militant:* Forced-movement grouping, 2x2 footprint safety, automatic Versatility attack-category rotation.

### Optional Voidship Space Combat AI & Simultaneous Waves
- **Voidship Space Combat Auto-Battler (Opt-In):** Reachable hex/heading evaluation, directional Void Shield facing (present intact shields, hide collapsed quadrants), Bridge Post ability windows, Shield Strip → Hull Punish weapon sequencing, safe Torpedo corridors, and Launch Bay Strike Craft deployment.
- **Simultaneous Waves (Mode A & Mode B):** Runs consecutive AI allies (and optionally non-boss enemy swarms) concurrently with a `WaveReservationLedger` (Tile Locks, Overkill Damage splitting, Support Locks, Hot Firing Lanes) and 4 combat circuit-breakers (Cutscenes, Extra-Turn interrupts, Downed-unit isolation, Early Target-Death re-plan).

Wave mode is experimental: footprint reservations cover the planned destination, but do not guarantee collision-free movement paths or successful commands. Damage reservations are estimates.

---

## Hotkeys

| Hotkey | Action |
|---|---|
| **`Ctrl+F10`** | Open 8-tab UMM Settings & Live Smoke Test Runner |
| **`F8`** | Instant Pause / Resume AI mid-turn (immediate manual takeover) |
| **`F9`** | Cycle **Solo Protagonist** / **Full Auto-Battler** live |
| **`F10`** | Show / Hide floating **Combat Overlay HUD** |
| **`F7`** | Manual Out-of-Combat Triage trigger |
| **`Ctrl+End`** | Emergency Force End current AI turn |

---

## Installation

1. Build the solution or grab the compiled files (`SofiasAISuite.dll`, `SofiasAISuite.Core.dll`, `Info.json`).
2. Copy them into your Rogue Trader UMM folder:
   - **Windows:** `%USERPROFILE%\AppData\LocalLow\Owlcat Games\Warhammer 40000 Rogue Trader\UnityModManager\SofiasAISuite\`
   - **Linux (Steam/Proton):** `<SteamLibrary>/steamapps/compatdata/2186680/pfx/drive_c/users/steamuser/AppData/LocalLow/Owlcat Games/Warhammer 40000 Rogue Trader/UnityModManager/SofiasAISuite/`
3. Launch Rogue Trader. **Never** copy `UnityModManager.dll` or `0Harmony.dll` into the mod folder.

---

## Project Structure & Building

- `SofiasAISuite.sln`
  - `SofiasAISuite.Core` (`netstandard2.0`): Pure C# decision engine, snapshots, JSON settings/presets, spatial/wave/space math (zero Unity/Owlcat dependencies).
  - `SofiasAISuite` (`net481`): Thin Unity/UMM/Harmony adapter, live extractors, 8-tab settings UI, floating Combat Overlay HUD, and in-game `LiveSmokeTestRunner`.
  - `SofiasAISuite.Tests` (`net8.0`, xUnit): Native unit tests covering the core logic and headless benchmark scenarios.
- `porting-kit/`: Self-contained, engine-agnostic architecture spec, adapter contract, handler catalog, and compliance checklist for porting to other RPGs.

```bash
# Build all projects
dotnet build SofiasAISuite.sln

# Run the native xUnit test suite (no Unity or game DLLs required)
dotnet test SofiasAISuite.Tests/SofiasAISuite.Tests.csproj
```

The adapter project can deploy both mod assemblies and `Info.json` after a build when `RTModDir` points to the game's `UnityModManager` directory. Existing settings are not replaced; use `-p:AutoDeploy=false` to build without deploying.

The headless arena currently includes simplified Spotlight, pull → burst, Exploit → armor shred → sniper, DoT primer → detonation, Motive Force cycle, Psychic Trail → Flare, and critical-health triage/reload scenarios, plus a one-dispatch-per-unit Mode B ordering and projected-damage scenario. Pull and burst use an open-grid approximation with single-cell units and static line-of-sight hints; psychic targeting uses explicit simulated facts. The simulated pause is checked between turns. Arena decisions and its simplified damage model do not validate the separate live-game planner or full wave execution.

See the [partial ability component catalog](docs/ability-component-catalog.md) for verified game API evidence and remaining unknowns.
