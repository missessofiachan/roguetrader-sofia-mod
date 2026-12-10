# AI Brain Specification (Language-Agnostic Blueprint)

This specification describes the complete decision engine in engine-neutral terms so it can be implemented in C#, Lua (e.g., BG3 Script Extender), Python, or GDScript.

---

## 1. Control Modes, Hotkeys & Turn State Machine

### Control Modes
1. **`SoloProtagonist`:** Player controls the main protagonist manually; AI controls all companions, mercenaries, and companion-owned familiars.
2. **`FullAutoBattler`:** AI controls every party member including the protagonist.
3. **`CustomPerUnit`:** Per-unit `AiEnabled` boolean keyed by persistent character ID (with a dedicated key `"MAIN_CHARACTER"` for the protagonist).
4. **Global Pause Override (`IsPaused`):** Live runtime flag toggled by `F8` (or equivalent). Immediately halts AI across all modes and yields control to the player.

### Turn State Machine
```text
Idle -> Thinking -> ExecutingAction -> WaitingForAnimation -> Thinking (loop) -> Complete
```
- **Guardrails:** Only enter `Thinking` during valid ground tactical turns for an AI-enabled unit. Ignore cutscenes, dialogue, loading screens, preparation phases, and alternate combat modes (e.g., ship/vehicle combat).
- **Re-evaluation:** After every completed action (`WaitingForAnimation -> Thinking`), re-snapshot live world state before planning the next action.

---

## 2. Anti-Softlock Invariants
1. **Wall-Clock Watchdog:** Record `turnStartTime`. If `now - turnStartTime >= TurnWatchdogSeconds` (default `8.0s`; `14.0s` for concurrent waves), immediately force-end the turn cleanly.
2. **Action Cap:** Increment `actionsTaken` on every dispatch. If `actionsTaken >= MaxActionsPerTurn` (default `15`), transition to `Complete`.
3. **Loop Deduplication:** Maintain a per-turn set of `(UnitId, ActionId, TargetKey)`. Never dispatch the same tuple twice in a single turn.
4. **Exception Isolation:** Wrap every tick, planner call, and mechanic handler in error handling that logs the error and cleanly ends the turn on failure.

---

## 3. Six-Stage Turn Pipeline (Pseudocode)
```text
function PlanNextAction(unit, allies, enemies, reachableTiles, settings, ctx):
  if enemies is empty: return EndTurn

  // STAGE 1: Survival & Emergency Triage
  wounded = lowest HP% ally where HpPercent < settings.HealThresholdPercent
  if wounded exists and unit has usable Heal (free ability or permitted InventoryConsumable):
      return UseAbility(bestHeal, wounded)
  if unit is standing in damaging Hazard and not ctx.HasMoved:
      return Move(bestSafeTile)

  // STAGE 2: Pre-Offense Setup & Buffs (before attacking)
  if not ctx.HasAttackedThisTurn:
      buff = best 0-cost or low-cost stance / self-buff / enemy debuff / combat stimm
      if buff exists: return UseAbility(buff, target)

  // STAGE 3: Weapon Swap, Reload & Tactical Positioning
  if ranged unit is engaged in melee and has melee backup set:
      return SwapWeaponSet(meleeSet)
  if primary ammo == 0:
      if reloadCost > remainingResource and has loaded backup ranged set:
          return SwapWeaponSet(backupRangedSet)
      else if reload ability available:
          return UseAbility(reload, self)
  offense = ScoreBestOffensiveAction(unit, enemies, reachableTiles)
  if offense is null and not ctx.HasMoved and bestTile improves range/LoS:
      return Move(bestTile)

  // STAGE 4: Primary Offense, AoE & Ultimates
  if offense is valid and offense.Score > 0:
      return offense // includes Step-Aside move if AoE is blocked by an ally

  // STAGE 5: Extra-Turn Delegation (Support / Officer)
  if unit has ExtraTurn ability:
      if SoloProtagonist: heavily weight Protagonist (+120)
      else (FullAutoBattler): pick ally with highest immediate kill/damage potential
      return UseAbility(extraTurn, bestAlly)

  // STAGE 6: Post-Attack Cover Retreat
  if remainingMovement >= 1.5 and bestTile.Score - currentTile.Score >= 12:
      return Move(bestTile)

  return EndTurn
```

---

## 4. Numerical Scoring Weight Table

| Factor | Weight / Rule | Notes |
|---|---|---|
| **Full Cover vs. Ranged** | `+30` (ranged) / `+12` (melee) | Averaged across living enemy ranged units |
| **Half Cover vs. Ranged** | `+15` (ranged) / `+6` (melee) | |
| **Damaging Ground Hazard** | `-120` | Strong avoidance |
| **Active Hot Firing Lane** | `-90` | Concurrent wave allied burst corridor (1.5s TTL) |
| **Melee Engagement (AoO)** | `-40` (ranged) / `+25` (melee tank) | Locks down enemy shooters if melee |
| **Line of Sight + Optimal Range** | `+25` LoS + `+18..22` range band | `-15` if no LoS |
| **Guaranteed Kill Bonus** | `+60` to `+80` | Denies enemy their upcoming turn |
| **High-Threat Target (Boss/Elite/Sniper)** | `+15` to `+40` | Focuses dangerous targets first |
| **Friendly Fire (`AlliesHit > 0`)** | **Disqualified** when `MaxAlliesInAoE == 0` | Triggers 1–3 tile Step-Aside search |
| **Ultimate / Heroic Act Gate** | Blocked if `livingEnemies < MinEnemies` and no Boss | Prevents wasting ultimates on 1 weak mob |
| **Solo vs. Auto-Battler Extra-Turn** | `+120` to Protagonist in Solo; DPS-ranked in Auto-Battler | Gives player the spotlight in Solo mode |

---

## 5. Inventory Consumable Economy & Out-of-Combat Triage
- **Equipped-Only Rule:** AI may ONLY use consumables in a unit's personal equipped quick-slots (`IsEquippedInBelt == true`), never shared party storage.
- **Category Permissions:** Independent toggles for `Healing`, `Buff/Stimm`, `Offensive/Grenade`, `Deployable`, plus a separate toggle for whether the protagonist may spend consumables in `FullAutoBattler`.
- **Out-of-Combat Triage:** Runs 1.5s after combat ends and every 2.0s during exploration.
  1. Prioritize free/renewable healing abilities first.
  2. Otherwise pick the party member with the highest `HealingSkill` holding an equipped healing consumable.
  3. **Reserve Rule:** Never spend a unit's last `ReserveMedkitsPerUnit` (default `1`) unless the patient has a removable injury or HP `< 35%`.

---

## 6. Simultaneous Wave Engine & 4 Circuit-Breakers
- **Mode A (Opportunistic):** Cluster 2+ consecutive AI-controlled allies in initiative order (stops immediately before manual protagonist).
- **Mode B (Side-Based):** Group player faction and enemy faction into contiguous blocks, deciding first side by highest (or average) rolled initiative.
- **Serialized Intent, Concurrent Playback:** Resolve rule/action dispatch sequentially with a `150–350ms` randomized stagger while movement paths and animations overlap concurrently.
- **`WaveReservationLedger` (cleared at wave end):**
  1. **Tile Locks:** Reserve destination tile + full multi-tile footprint (`Width x Height`) so allies never claim the same cover square.
  2. **Overkill / Projected Damage:** Subtract in-flight expected damage from target HP so allies split fire instead of overkilling dying enemies.
  3. **Support Locks:** Prevent two allies from simultaneously healing or buffing the same target.
  4. **Hot Firing Lanes:** Mark AoE/burst cells hazardous for `1.5s` TTL so melee allies path around live gunfire.
- **4 Mandatory Circuit-Breakers:**
  1. *Cutscene / Dialogue / Boss Phase:* Immediately halt pending wave dispatches.
  2. *Extra-Turn Interrupt:* Pause wave queue, resolve Extra Turn sequentially, then resume.
  3. *AoO & Downed-Unit Isolation:* Drop only incapacitated/downed units from the wave without aborting sibling units.
  4. *Early Target-Death Re-Plan:* Grant up to 2 instant re-plan ticks if a command aborts early with unused resources because another wave member killed the target mid-flight.
