# Sofia's AI Suite — *Warhammer 40,000: Rogue Trader*

**Sofia's AI Suite** (`SofiasAISuite`) is a modular Unity Mod Manager (UMM) mod for *Warhammer 40,000: Rogue Trader* that brings Skyrim-style follower autonomy, Full-Party Auto-Battler control, optional Voidship Space Combat AI, and optional Simultaneous Wave ("pseudo-RTwP") execution while preserving 100% of Rogue Trader's tabletop mechanics.

---

## Features

### Live-Switchable Combat Control Modes
- **Solo Protagonist (`SoloProtagonist` — Default):** You control the Lord Captain manually; AI controls all companions, mercenaries, and companion-owned familiars.
- **Full Auto-Battler (`FullAutoBattler`):** AI controls the entire party including the Lord Captain, with automatic critical-HP safety pause (`<= 25%` HP) so you can step in before a game over.
- **Custom Per-Unit (`CustomPerUnit`):** Independent AI toggles, tactical role presets, belt-consumable overrides, and per-ability rules (`Normal` | `Prioritize` | `Bosses Only` | `Blocked`) for every party member.

### Skyrim Exploration & Belt-Slot Economy
- **Solo Exploration Mode:** Keeps selection anchored on the Lord Captain so followers trail in formation, automatically yielding if you click a companion portrait or press a party hotkey.
- **Out-of-Combat Triage:** Automatically heals HP and fresh injuries post-combat and during exploration—prioritizing free/renewable healing first, then the highest-Medicae companion with an equipped belt Medkit while preserving reserve stock (`ReserveMedkitsPerUnit`).
- **Strict Belt-Only Consumables:** Followers only ever use items equipped in their personal belt/quick slots—never pulling from shared cargo or backpack.
- **Post-Combat Auto-Reload & Spotted Trap Avoidance:** Automatically reloads partially empty ranged weapons 1 second after combat ends and avoids walking through active environmental hazards during triage.

### Tactical Spatial Brain & All-DLC Specialist Handlers
- **Spatial ThreatMap & Friendly-Fire Geometry:** Evaluates directional Half/Full Cover, active ground hazards, melee AoO exposure, weapon range bands, 2x2 `SizeRect` clearance (Ulfar), and exact AoE/Burst patterns with **Step-Aside Search** (1–3 MP shift for a clean firing lane).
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
  - `SofiasAISuite.Tests` (`net8.0`, xUnit): 37 native unit tests covering Phases 1–8B and Default QoL settings.
- `porting-kit/`: Self-contained, engine-agnostic architecture spec, adapter contract, handler catalog, and compliance checklist for porting to other RPGs.

```bash
# Build all projects
dotnet build SofiasAISuite.sln

# Run the native xUnit test suite (no Unity or game DLLs required)
dotnet test SofiasAISuite.Tests/SofiasAISuite.Tests.csproj
```
