# Mechanic Handlers Catalog (Reusable RPG Archetypes)

Every specialist handler follows the same plugin contract:
- `AppliesTo(unit)` — dynamic detection via live abilities, buffs, resources, or pet links (never hardcoded character names).
- `ModifyActionScores(context, candidates)` — adjusts utility scores, enforces safety blocks, or injects combo ordering bonuses.

---

## 1. Self-Damage HP Floor
- **Origin:** Bladedancer / Blood-Magic / Berserker classes.
- **Trigger Rule:** `AppliesTo` any unit possessing abilities tagged `SelfDamage`.
- **Scoring & Safety:** Strictly **blocks** any `SelfDamage` ability when `unit.HpPercent <= SelfDamageMinHpFloorPercent` (default `35%`). Prevents AI suicide.

## 2. Risk-Meter Cap
- **Origin:** Psyker Veil Degradation → generalizes to Heat, Overcharge, Corruption, Stress, or Wild Magic meters.
- **Trigger Rule:** `AppliesTo` any unit with abilities that increase a shared/personal `RiskMeter`.
- **Scoring & Safety:**
  - When `RiskMeter >= MaxThreshold - 3`, boost meter-stabilizing/venting abilities by `+65`.
  - When `RiskMeter >= MaxThreshold` and `!AllowUnsanctionedRisk` and `!IsBossEmergency`, **block** major risk-generating abilities.

## 3. Builder-Then-Spender Resource
- **Origin:** Motive Force & Arch-Militant Versatility → generalizes to Combo Points, Rage, Focus, Chi, or Stance Rotation.
- **Trigger Rule:** `AppliesTo` units with builder/spender resource stacks or attack-category rotation passives.
- **Scoring & Safety:**
  - If `ResourceStacks <= DrainThreshold` (e.g., `2`): boost Builder/Drain skills by `+35`, penalize Spender skills by `-15`.
  - If `ResourceStacks >= EmpowerThreshold` (e.g., `4`): boost Spender/Empower skills by `+40`.
  - For rotation passives: track `LastAttackCategory` per unit and award `+35` to any *different* attack category.

## 4. Two-Step Combo Sequencer
- **Origin:** Psychic Trail → Psychic Flare & DoT Application → DoT Detonation → generalizes to Wet → Lightning, Oil → Fire, Mark → Execute.
- **Trigger Rule:** `AppliesTo` units possessing both a `Setup` ability and a `Payoff/Detonate` ability.
- **Scoring & Safety:**
  - Before `Setup` is applied to target: boost `Setup` by `+25..+45`, penalize `Payoff` by `-15..-35`.
  - Once target carries active `Setup` / DoT stacks: boost `Payoff` by `+35 * stackCount` (or `+55`).

## 5. Pet & Summon Coordinator
- **Origin:** Overseer & Cybernetic Familiars → generalizes to Rangers, Beastmasters, Necromancers, Artificers.
- **Trigger Rule:** `AppliesTo` units with `IsMaster == true` or `IsPet == true`.
- **Scoring & Safety:**
  - Familiars automatically inherit their owner's AI enablement toggle (unless overridden).
  - When master has a living pet, boost Pet Command / Protocol abilities by `+35` before standard attacks.

## 6. Large Footprint & Forced-Movement
- **Origin:** 2x2 Large Units & Navigator Forced Movement → generalizes to Large Summons, Shove/Knockback, Pull/Group spells.
- **Trigger Rule:** `AppliesTo` units with `FootprintWidth > 1 || FootprintHeight > 1` or forced-movement abilities.
- **Scoring & Safety:**
  - Reject any move/charge tile where full `Width x Height` footprint clearance fails.
  - Boost grouping/pull/push abilities by `+30..+35` when `EnemiesCount >= 2` (or when enemies can be pulled out of cover / into hazards).
