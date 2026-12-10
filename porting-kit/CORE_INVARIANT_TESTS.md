# Core Invariant Tests (Language-Neutral Compliance Checklist)

Any port of this AI architecture should implement and pass every **Given / When / Then** invariant below to guarantee 100% behavioral parity.

---

## 1. Control Modes, Watchdog & Anti-Loop
- **Solo Protagonist:** *Given* `SoloProtagonist` mode, *When* evaluating party units, *Then* companions, mercenaries, and familiars return `true` and the protagonist strictly returns `false`.
- **Full Auto-Battler:** *Given* `FullAutoBattler` mode, *When* evaluating party units, *Then* both the protagonist and all companions return `true`.
- **Custom Per-Unit:** *Given* `CustomPerUnit` mode with per-unit overrides, *Then* each unit honors its persistent ID override including toggling the protagonist individually.
- **Global Pause & Alternate Combat Guard:** *Given* `IsPaused == true` OR `IsAlternateCombatMode == true`, *Then* ground AI strictly returns `false` across all modes.
- **Watchdog & Action Cap:** *Given* a turn exceeding `TurnWatchdogSeconds` or `MaxActionsPerTurn`, *Then* further actions are rejected and the turn ends cleanly without throwing.
- **Loop Deduplication:** *Given* `(UnitId, ActionId, TargetKey)` already recorded this turn, *When* attempted a second time, *Then* it is rejected.

## 2. Exploration, Triage & Consumable Economy
- **Solo Selection:** *Given* exploration mode outside combat/dialogue/menus, *Then* protagonist is auto-focused; *When* player manually selects a companion, *Then* auto-focus yields until combat ends or protagonist is re-selected.
- **Triage Priority:** *Given* a wounded ally, *Then* free/renewable healing abilities are chosen before equipped consumables; if no free heal exists, the companion with the highest `HealingSkill` and an equipped healing item is chosen.
- **Reserve Stock Policy:** *Given* `ReserveMedkits = 1`, *When* an ally is at 65% HP (non-emergency), *Then* a companion's last medkit is NOT spent; *When* an ally has a fresh injury or HP < 35%, *Then* the last medkit IS spent.
- **Equipped-Only & Permissions:** *Given* items in shared cargo vs. equipped belt slots, *Then* cargo items are strictly ignored and per-category permissions (`Medkits`, `Stimms`, `Grenades`, `ProtagonistAutoConsumables`) are enforced.

## 3. Spatial Scoring & Friendly Fire
- **Cover & Hazards:** *Given* Full Cover, Half Cover, Exposed, and Hazard tiles, *Then* `Full > Half > Exposed > Hazard`, and any tile failing multi-tile `FootprintClear` returns `-Infinity`.
- **Role Engagement:** *Given* an enemy-adjacent tile, *Then* ranged units receive a negative score penalty while melee tanks receive a positive lockdown bonus.
- **Friendly Fire & Step-Aside:** *Given* an AoE/burst hitting an ally with `MaxAlliesInAoE == 0`, *Then* the shot is rejected; *When* a reachable tile within 1–3 movement clears the ally while keeping enemies in pattern, *Then* `FindStepAsideTile` returns that tile.

## 4. Utility Brain & Auto-Battler
- **Role Inference & Override:** *Given* varied loadouts/archetypes, *Then* `RoleInference` accurately classifies Tank, Striker, Burst, Sniper, Support, and Caster roles, while manual overrides take precedence.
- **Weapon Swapping:** *Given* a ranged unit engaged in melee (with melee backup) or out of ammo with insufficient reload resource (with loaded ranged backup), *Then* weapon swap is recommended.
- **Stage Ordering:** *Given* a wounded ally, pre-buff, and lethal target, *Then* Stage 1 (Heal) beats Stage 2 (Buff) beats Stage 4 (Lethal Kill), and Ultimates are withheld against a single weak non-boss enemy.
- **Extra-Turn Delegation:** *Given* an Extra-Turn ability, *Then* `SoloProtagonist` targets the Protagonist while `FullAutoBattler` targets the highest-DPS ally.

## 5. Mechanic Handlers
- **Risk-Meter Cap:** Blocks major risk abilities above threshold (unless boss emergency) and sequences Setup before Payoff.
- **Self-Damage Floor:** Blocks HP-spending abilities below `SelfDamageMinHpFloorPercent` and boosts DoT detonation when target carries DoT stacks.
- **Builder/Spender & Rotation:** Boosts Builder when resource low, Spender when high, and awards bonus to switching attack category.
- **Pet Coordinator:** Inherits owner AI enablement onto familiars and boosts Pet Protocols.

## 6. Settings, Profiles & HUD
- **JSON Round-Trip & Migration:** Serializing and deserializing preserves all sub-configs and `Blocked`/`Prioritize` ability rules; loading partial/older JSON fills missing fields with safe defaults.
- **Party-Only Persistence Guard:** Rejects transient enemies, neutral NPCs, and temporary summons from being saved into `UnitProfiles`.
- **Out-of-the-Box QoL Defaults:** All safe QoL toggles default to `true`, while finite/risky/balance-altering opt-ins (`Grenades`, `Stimms`, `UnsanctionedRisk`, `FriendlyFire`, `VerboseLogging`) default to `false`/`0`.
- **HUD Visibility:** Hides automatically during cutscenes, loading screens, and dialogue.

## 7. Simultaneous Waves & Circuit-Breakers
- **Mode A Clustering:** Clusters consecutive AI allies and stops immediately before a manual protagonist.
- **Mode B Side-Based:** Groups factions contiguously while respecting initiative winners and protagonist-first ordering.
- **Reservation Ledger:** Tile Locks block all cells of a 2x2 footprint; Overkill Damage subtracts projected damage so allies split fire; Support Locks prevent double-healing; Hot Firing Lanes expire cleanly after 1.5s TTL.
- **Enemy Swarm Filter:** Clusters non-boss fodder up to `MaxEnemySwarmSize` while strictly excluding Bosses and Mini-Bosses.
- **4 Circuit-Breakers:** Cutscenes halt dispatches; Extra Turns pause/resume the wave; incapacitated units are isolated and dropped; early target death grants up to 2 instant re-plans.
