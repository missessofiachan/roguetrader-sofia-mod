# Game Adapter Contract

To port this AI brain to any tactical RPG engine (Unity/C#, BG3 Lua, Unreal, Godot), implement the minimal three-part adapter below.

---

## 1. Read Hooks (State Extractor)
The engine adapter must provide read-only snapshots of:
- **Combat & Turn State:** `IsInCombat`, `IsPlayerTurn`, `IsAlternateCombatMode` (e.g., ship/vehicle/minigame), `CurrentRound`, `ActiveUnitId`, `CurrentRoundInitiativeOrder[]`.
- **Party & Roster:** `PartyUnits[]` (protagonist, recruited companions, custom mercenaries, persistent familiars/pets) and `EnemyUnits[]`, plus `IsUnitBusy(unitId)` (mid-animation or executing command).
- **Unit State:** `Hp`, `MaxHp`, `InjuriesCount`, `HealingSkill`, `ResourcePools` (e.g., Action Points, Movement, Spell Slots, Momentum), `Position`, `FootprintSize (Width, Height)`, `EquippedWeaponSets[]`, `EquippedConsumables[]`, `UsableActions[]`.
- **Spatial Queries:**
  - `GetReachableTiles(unitId, maxMovement)` → list of standable tiles with movement cost and footprint clearance.
  - `GetCoverAndLos(fromTile, toTile)` → `None | Half | Full | Blocked`.
  - `IsInDamagingHazard(tile)` → `bool`.
  - `ProjectActionPattern(actionId, fromPos, targetPos)` → list of affected tiles/units.

---

## 2. Write Hooks (Action Dispatcher)
The engine adapter must expose 5 atomic commands:
1. `MoveUnit(unitId, destinationTile)`
2. `UseAction(unitId, actionId, targetUnitOrTile)` (covers attacks, spells, buffs, and equipped consumables)
3. `SwapWeaponSet(unitId, setIndex)`
4. `EndTurn(unitId)` (safe normal end + hard watchdog fallback)
5. `SelectUnitOutOfCombat(unitId)` (for solo exploration auto-focus)

---

## 3. Event Hooks (Interrupt Bus)
- `OnCombatStarted` / `OnCombatEnded` (triggers post-combat auto-reload & out-of-combat triage)
- `OnCutsceneOrDialogueStarted` / `Ended` (Circuit-Breaker 1 + HUD hide)
- `OnExtraTurnTriggered` (Circuit-Breaker 2)
- `OnUnitDownedOrIncapacitated` (Circuit-Breaker 3)
- `OnManualPortraitSelected` (suspends solo exploration auto-focus)

---

## 4. Language-Neutral Snapshot JSON Schemas

### `UnitSnapshot`
```json
{
  "uniqueId": "string",
  "name": "string",
  "isMainCharacter": false,
  "isInPlayerParty": true,
  "isPet": false,
  "masterUnitId": "string | null",
  "isAlive": true,
  "isIncapacitated": false,
  "isBossOrMiniBoss": false,
  "footprint": { "width": 1, "height": 1 },
  "hp": 80,
  "maxHp": 100,
  "injuries": 0,
  "healingSkill": 45,
  "resources": { "actionPoints": 4, "movement": 8.0, "riskMeter": 5 },
  "archetypes": ["Soldier", "ArchMilitant"],
  "actions": ["ActionSnapshot"],
  "equippedConsumables": ["ConsumableSnapshot"]
}
```

### `ActionSnapshot`
```json
{
  "id": "string",
  "name": "string",
  "resourceCosts": { "actionPoints": 1 },
  "isAvailable": true,
  "category": "Attack | Buff | Debuff | Heal | ExtraTurn | Ultimate | Reload",
  "isMelee": false,
  "isAoEOrBurst": false,
  "estimatedDamage": 25,
  "tags": ["SelfDamage", "DotDetonator", "Builder", "Spender"]
}
```

### `ConsumableSnapshot`
```json
{
  "id": "string",
  "name": "string",
  "category": "HealSelf | HealAlly | InjuryRemoval | CombatStimm | OffensiveGrenade | UtilityDeployable",
  "remainingUses": 2,
  "isEquippedInBelt": true
}
```

### `TileSnapshot`
```json
{
  "x": 12,
  "y": 7,
  "movementCost": 3.0,
  "coverVsRanged": "None | Half | Full | Invisible",
  "inHazard": false,
  "adjacentToEnemy": false,
  "hasLosToEnemy": true,
  "footprintClear": true
}
```
