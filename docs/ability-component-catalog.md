# Ability component catalog (partial)

This catalog describes the installed Rogue Trader `Code.dll` inspected with `ilspycmd`. It is not a complete catalog of base-game or DLC abilities, and component presence alone does not prove that a conditional effect will execute. The checked-in reference dump is partial.

## Targeting and delivery

- `AbilityData.CanTargetSelf`, `CanTargetFriends`, `CanTargetEnemies`, and `CanTargetPoint` expose blueprint targeting with extensions. `CanTarget` checks the current target, range, line of sight, pattern restrictions, and other validity rules. See [`AbilityData.cs`](../SofiasAISuite/refs/decompiled/AbilityData.cs).
- `AbilityTargetsAround` is an obsolete area selector with radius, target faction, optional conditions, and optional weapon-range behavior. Other selectors include `AbilityTargetsInPattern` and `AbilityTargetsInPatternTrail`.
- `AbilityDeliverChain` delivers to an initial entity and selects further targets using a count, radius, faction, and conditions; it does not accept a point as the initial target.
- `AbilityData.GetPatternSettings()` and `GetPattern()` supply oriented patterns; attack delivery also includes `AbilityProjectileAttack`, `AbilityProjectileAttackLine`, and `AbilityAoEPatternAttack`. Projectile delivery alone does not establish damage or friendly-fire safety.

## Costs and availability

- `AbilityData.CalculateActionPointCost()` returns zero for a free action and otherwise uses the action-point-cost rule. `IsAvailable` considers cast count, AP, ammunition, restrictions, cooldown and bonus usage; `CanTarget` is still needed for a specific target.
- `AbilityData.IsOnCooldown` includes individual and group cooldowns; `IsOnCooldownUntilEndOfCombat` distinguishes combat-long cooldowns. An `IsBonusUsage` can allow an otherwise cooldown-blocked use.
- `AbilityResourceLogic` declares a resource restriction and can spend a calculated cost, including a custom cost calculator and fact-dependent modifiers. Its presence does not identify a particular resource or prove a nonzero cost.
- `AbilityData.IsWeaponAttackThatRequiresAmmo` and `AmmoRequired` determine ammunition requirements. `ItemEntityWeapon.Reload()` fills to the blueprint's maximum.
- `ContextActionChangeVeilValue` applies a context-dependent value through `RuleCalculateVeilCount`; nested conditions and rule hooks prevent inferring a reliable final change from component presence alone.

## Effect evidence

- `AbilityEffectRunAction` executes an `ActionList` on delivery and can perform a saving throw. Nested conditionals, delivery, custom logic, and applied facts may alter or prevent results.
- `ContextActionDealDamage`, `ContextActionHealTarget`, `ContextActionMedicae`, `ContextActionHealWounds`, and `ContextActionHealTraumas` provide evidence of damage or distinct healing effects.
- `ContextActionApplyDOT` applies a typed DoT when its calculated damage is positive; `ContextActionDealDoTDamage` immediately triggers one or all DoT types. Neither action alone establishes the complete stacking or detonation outcome.
- `ContextActionApplyBuff` applies a fact, but the fact's components and runtime state determine whether it is a buff, debuff, mark, control effect, or other mechanic.
- `ContextActionPush` supports several directions and may have no effect when a pull target is already adjacent. `ContextActionMoveFromCasterByLine` is another movement action; a movement tag alone does not establish a safe destination.
- `ContextActionStartAdditionalTurn` can grant AP and MP or an interruption, subject to target and interruption conditions.

Armor/deflection changes, individual marks, combat zones, crowd control, Motive Force, familiar relays, HP costs, and effects implemented by custom logic or facts still require further component and runtime analysis. The current audit deliberately retains `UNCLASSIFIED` even when it finds partial evidence.
