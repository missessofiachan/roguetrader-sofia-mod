using System;
using System.Collections.Generic;
using SofiasAISuite.Concurrency;
using SofiasAISuite.Core;
using SofiasAISuite.Items;
using SofiasAISuite.Spatial;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Experience;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Enums;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using UnityEngine;

namespace SofiasAISuite.Brain
{
    public enum ActionKind
    {
        EndTurn = 0,
        UseAbility,
        Move,
        SwapWeaponSet
    }

    public sealed class PlannedAction
    {
        public ActionKind Kind { get; set; } = ActionKind.EndTurn;
        public AbilityData? Ability { get; set; }
        public TargetWrapper? Target { get; set; }
        public TileScore? MoveTile { get; set; }
        public int SwapSetIndex { get; set; } = -1;
        public float Score { get; set; }
        public int Stage { get; set; }
        public string Reason { get; set; } = string.Empty;

        public static PlannedAction End(string reason) => new PlannedAction
        {
            Kind = ActionKind.EndTurn,
            Score = 0f,
            Stage = 6,
            Reason = reason
        };
    }

    public static class UtilityScorer
    {
        public static PlannedAction? ScoreBestSurvivalAction(
            BaseUnitEntity unit,
            List<BaseUnitEntity> allies,
            HashSet<string> usedAbilityGuids)
        {
            int threshold = Main.Settings?.HealThresholdPercent ?? 65;

            // Find lowest HP ally (or self) below HealThresholdPercent
            BaseUnitEntity? urgentTarget = null;
            float lowestHpPct = 100f;

            for (int i = 0; i < allies.Count; i++)
            {
                BaseUnitEntity ally = allies[i];
                if (ally == null || !ally.IsInGame || ally.LifeState.IsDead || ally.Health == null)
                {
                    continue;
                }

                float hpPct = GetHpPercent(ally);
                if (hpPct < threshold && hpPct < lowestHpPct && !WaveReservationLedger.IsSupportLocked(ally, "Heal"))
                {
                    lowestHpPct = hpPct;
                    urgentTarget = ally;
                }
            }

            if (urgentTarget == null)
            {
                return null;
            }

            PlannedAction? best = null;

            // Check free healing abilities first
            if (unit.Abilities?.Enumerable != null)
            {
                foreach (Ability ab in unit.Abilities.Enumerable)
                {
                    AbilityData? data = ab?.Data;
                    if (!IsUsableInTurn(data, usedAbilityGuids) || data!.SourceItem != null)
                    {
                        continue;
                    }

                    if (!IsHealBlueprint(data.Blueprint))
                    {
                        continue;
                    }

                    var target = new TargetWrapper(urgentTarget);
                    if (!data.CanTarget(target))
                    {
                        continue;
                    }

                    float score = 140f + (100f - lowestHpPct);
                    if (best == null || score > best.Score)
                    {
                        best = new PlannedAction
                        {
                            Kind = ActionKind.UseAbility,
                            Ability = data,
                            Target = target,
                            Score = score,
                            Stage = 1,
                            Reason = $"Stage1 Free Heal {data.Name} -> {urgentTarget.CharacterName} ({lowestHpPct:F0}% HP)"
                        };
                    }
                }
            }

            // Check equipped belt Medkits if permitted
            List<BeltConsumableInfo> belt = BeltConsumableScanner.ScanEquippedBelt(unit, respectPermissions: true);
            for (int i = 0; i < belt.Count; i++)
            {
                BeltConsumableInfo item = belt[i];
                if (!item.HealsHp && !item.RemovesInjuries)
                {
                    continue;
                }

                if (!IsUsableInTurn(item.AbilityData, usedAbilityGuids))
                {
                    continue;
                }

                var target = new TargetWrapper(urgentTarget);
                if (!item.AbilityData.CanTarget(target))
                {
                    continue;
                }

                float score = 120f + (100f - lowestHpPct);
                if (best == null || score > best.Score)
                {
                    best = new PlannedAction
                    {
                        Kind = ActionKind.UseAbility,
                        Ability = item.AbilityData,
                        Target = target,
                        Score = score,
                        Stage = 1,
                        Reason = $"Stage1 Belt Medkit {item.Item.Name} -> {urgentTarget.CharacterName} ({lowestHpPct:F0}% HP)"
                    };
                }
            }

            return best;
        }

        public static PlannedAction? ScoreBestPreOffenseSetup(
            BaseUnitEntity unit,
            CombatRole role,
            List<BaseUnitEntity> enemies,
            List<BaseUnitEntity> allies,
            HashSet<string> usedAbilityGuids)
        {
            PlannedAction? best = null;
            int ap = unit.CombatState?.ActionPointsYellow ?? 0;

            if (unit.Abilities?.Enumerable != null)
            {
                foreach (Ability ab in unit.Abilities.Enumerable)
                {
                    AbilityData? data = ab?.Data;
                    if (!IsUsableInTurn(data, usedAbilityGuids) || data!.SourceItem != null)
                    {
                        continue;
                    }

                    if (data.IsHeroicAct || data.IsDesperateMeasure || IsReloadAbility(data) || IsExtraTurnAbility(data))
                    {
                        continue;
                    }

                    int cost = data.CalculateActionPointCost();
                    if (cost > ap || cost > 1)
                    {
                        continue;
                    }

                    if (data.Blueprint.IsWeaponAbility)
                    {
                        continue;
                    }

                    // Self 0-AP or 1-AP stances/buffs (e.g., Run and Gun, Endure, Press the Advantage, Reckless Strike)
                    if (data.CanTargetSelf && data.Blueprint.EffectOnAlly == AbilityEffectOnUnit.Helpful && !IsHealBlueprint(data.Blueprint))
                    {
                        var selfTarget = new TargetWrapper(unit);
                        if (data.CanTarget(selfTarget))
                        {
                            float score = (cost == 0 ? 75f : 45f);
                            if (best == null || score > best.Score)
                            {
                                best = new PlannedAction
                                {
                                    Kind = ActionKind.UseAbility,
                                    Ability = data,
                                    Target = selfTarget,
                                    Score = score,
                                    Stage = 2,
                                    Reason = $"Stage2 Self Buff {data.Name} ({cost}AP)"
                                };
                            }
                        }
                    }

                    // Enemy debuffs / Exploits / Prey / Marks (0-1 AP non-weapon harmful/debuff abilities)
                    if (data.CanTargetEnemies && !data.Blueprint.IsWeaponAbility && !IsDirectDamageBlueprint(data.Blueprint))
                    {
                        BaseUnitEntity? priorityEnemy = PickHighestThreatEnemy(enemies, data);
                        if (priorityEnemy != null)
                        {
                            var enemyTarget = new TargetWrapper(priorityEnemy);
                            float score = (cost == 0 ? 70f : 50f) + GetEnemyThreatBonus(priorityEnemy) * 0.5f;
                            if (best == null || score > best.Score)
                            {
                                best = new PlannedAction
                                {
                                    Kind = ActionKind.UseAbility,
                                    Ability = data,
                                    Target = enemyTarget,
                                    Score = score,
                                    Stage = 2,
                                    Reason = $"Stage2 Debuff/Exploit {data.Name} -> {priorityEnemy.CharacterName}"
                                };
                            }
                        }
                    }

                    // Support/Officer ally buffs
                    if (role == CombatRole.SupportOfficer && data.CanTargetFriends && data.Blueprint.EffectOnAlly == AbilityEffectOnUnit.Helpful && !IsHealBlueprint(data.Blueprint))
                    {
                        BaseUnitEntity? buffAlly = PickBestAllyToBuff(unit, allies, data);
                        if (buffAlly != null)
                        {
                            var allyTarget = new TargetWrapper(buffAlly);
                            float score = (cost == 0 ? 72f : 55f);
                            if (best == null || score > best.Score)
                            {
                                best = new PlannedAction
                                {
                                    Kind = ActionKind.UseAbility,
                                    Ability = data,
                                    Target = allyTarget,
                                    Score = score,
                                    Stage = 2,
                                    Reason = $"Stage2 Ally Buff {data.Name} -> {buffAlly.CharacterName}"
                                };
                            }
                        }
                    }
                }
            }

            // Combat Stimms from belt if enabled and fight threat is meaningful (>= 3 enemies or boss)
            if (enemies.Count >= 3 || HasBossEnemy(enemies))
            {
                List<BeltConsumableInfo> belt = BeltConsumableScanner.ScanEquippedBelt(unit, respectPermissions: true);
                for (int i = 0; i < belt.Count; i++)
                {
                    if (belt[i].Category == BeltConsumableCategory.CombatStimm && IsUsableInTurn(belt[i].AbilityData, usedAbilityGuids))
                    {
                        var selfTarget = new TargetWrapper(unit);
                        if (belt[i].AbilityData.CanTarget(selfTarget))
                        {
                            float score = 62f;
                            if (best == null || score > best.Score)
                            {
                                best = new PlannedAction
                                {
                                    Kind = ActionKind.UseAbility,
                                    Ability = belt[i].AbilityData,
                                    Target = selfTarget,
                                    Score = score,
                                    Stage = 2,
                                    Reason = $"Stage2 Belt Stimm {belt[i].Item.Name}"
                                };
                            }
                        }
                    }
                }
            }

            return best;
        }

        public static PlannedAction? ScoreBestOffensiveAction(
            BaseUnitEntity unit,
            List<BaseUnitEntity> enemies,
            ThreatMap threatMap,
            HashSet<string> usedAbilityGuids)
        {
            if (enemies.Count == 0)
            {
                return null;
            }

            PlannedAction? best = null;
            int minHeroicEnemies = Main.Settings?.HeroicActMinEnemies ?? 3;
            bool heroicAllowed = enemies.Count >= minHeroicEnemies || HasBossEnemy(enemies);

            var candidates = new List<AbilityData>();
            var seenGuids = new HashSet<string>();

            // 1. Equipped active weapon set abilities (Primary & Secondary hand attacks)
            var activeSet = unit.Body?.CurrentHandsEquipmentSet;
            AddWeaponAbilities(activeSet?.PrimaryHand?.MaybeWeapon, candidates, seenGuids, usedAbilityGuids);
            AddWeaponAbilities(activeSet?.SecondaryHand?.MaybeWeapon, candidates, seenGuids, usedAbilityGuids);

            // 2. Character abilities (Psyker powers, Heroic Acts, melee/ranged skills, etc. — excluding non-weapon items)
            if (unit.Abilities?.Enumerable != null)
            {
                foreach (Ability ab in unit.Abilities.Enumerable)
                {
                    AbilityData? data = ab?.Data;
                    if (IsUsableInTurn(data, usedAbilityGuids)
                        && (data!.SourceItem == null || data.SourceItem is ItemEntityWeapon)
                        && data.Blueprint != null
                        && seenGuids.Add(data.Blueprint.AssetGuid))
                    {
                        candidates.Add(data);
                    }
                }
            }

            // Add permitted belt grenades
            List<BeltConsumableInfo> belt = BeltConsumableScanner.ScanEquippedBelt(unit, respectPermissions: true);
            for (int i = 0; i < belt.Count; i++)
            {
                if (belt[i].Category == BeltConsumableCategory.OffensiveGrenade && IsUsableInTurn(belt[i].AbilityData, usedAbilityGuids))
                {
                    candidates.Add(belt[i].AbilityData);
                }
            }

            for (int a = 0; a < candidates.Count; a++)
            {
                AbilityData data = candidates[a];
                if (IsReloadAbility(data) || IsExtraTurnAbility(data) || IsHealBlueprint(data.Blueprint))
                {
                    continue;
                }

                if ((data.IsHeroicAct || data.IsDesperateMeasure) && !heroicAllowed)
                {
                    continue;
                }

                if (!data.CanTargetEnemies && !data.CanTargetPoint)
                {
                    continue;
                }

                if (data.Weapon == null && !data.Blueprint.IsWeaponAbility && !data.Blueprint.IsGrenade && !IsDirectDamageBlueprint(data.Blueprint) && !data.IsHeroicAct)
                {
                    continue;
                }

                for (int e = 0; e < enemies.Count; e++)
                {
                    BaseUnitEntity enemy = enemies[e];
                    if (WaveOrchestrator.IsWaveActive && WaveReservationLedger.GetEffectiveHp(enemy) <= 0)
                    {
                        continue; // Overkill prevention: already marked dead by in-flight wave attacks
                    }

                    var target = new TargetWrapper(enemy);

                    if (!data.CanTarget(target))
                    {
                        continue;
                    }

                    FriendlyFireReport ff = FriendlyFireSimulator.Evaluate(unit, data, target);
                    if (!ff.IsAllowed)
                    {
                        // Step-aside search: if moving 1-3 MP opens a clean firing lane, suggest the move!
                        TileScore? stepTile = FriendlyFireSimulator.FindStepAsideTile(unit, data, target, threatMap, maxStepMp: 3f);
                        if (stepTile != null)
                        {
                            float stepScore = 85f + stepTile.TotalScore * 0.25f;
                            if (best == null || stepScore > best.Score)
                            {
                                best = new PlannedAction
                                {
                                    Kind = ActionKind.Move,
                                    MoveTile = stepTile,
                                    Score = stepScore,
                                    Stage = 4,
                                    Reason = $"Stage4 Step-Aside ({stepTile.MpCost:F1}MP) for clean {data.Name} -> {enemy.CharacterName}"
                                };
                            }
                        }
                        continue;
                    }

                    int enemiesHit = Math.Max(1, ff.EnemiesHit);
                    float score = 50f + (enemiesHit * 30f) + (ff.KillCountEstimate * 60f) + GetEnemyThreatBonus(enemy);

                    if (data.IsHeroicAct)
                    {
                        score += 80f;
                    }

                    if (data.Blueprint.IsGrenade && enemiesHit < 2 && ff.KillCountEstimate == 0)
                    {
                        score -= 40f; // Don't waste grenades on a single non-kill target
                    }

                    if (best == null || score > best.Score)
                    {
                        best = new PlannedAction
                        {
                            Kind = ActionKind.UseAbility,
                            Ability = data,
                            Target = target,
                            Score = score,
                            Stage = 4,
                            Reason = $"Stage4 Offense {data.Name} -> {enemy.CharacterName} (Hit={enemiesHit}, Kills={ff.KillCountEstimate})"
                        };
                    }
                }
            }

            return best;
        }

        public static PlannedAction? ScoreExtraTurnDelegation(
            BaseUnitEntity unit,
            List<BaseUnitEntity> allies,
            HashSet<string> usedAbilityGuids)
        {
            if (unit.Abilities?.Enumerable == null)
            {
                return null;
            }

            PlannedAction? best = null;
            bool soloMode = Main.Settings?.ActiveControlMode == ControlMode.SoloProtagonist;

            foreach (Ability ab in unit.Abilities.Enumerable)
            {
                AbilityData? data = ab?.Data;
                if (!IsUsableInTurn(data, usedAbilityGuids) || !IsExtraTurnAbility(data!))
                {
                    continue;
                }

                for (int i = 0; i < allies.Count; i++)
                {
                    BaseUnitEntity ally = allies[i];
                    if (ally == null || ally == unit || !ally.IsInGame || ally.LifeState.IsDead)
                    {
                        continue;
                    }

                    var target = new TargetWrapper(ally);
                    if (!data!.CanTarget(target))
                    {
                        continue;
                    }

                    float score = 80f;
                    if (soloMode && ally.IsMainCharacter)
                    {
                        // Spotlight the Lord Captain in SoloProtagonist mode!
                        score += 120f;
                    }
                    else
                    {
                        // In FullAutoBattler, favor high-damage strikers/shooters with high HP
                        score += GetHpPercent(ally) * 0.3f;
                        CombatRole allyRole = RoleDetector.DetectRole(ally);
                        if (allyRole == CombatRole.RangedBurst || allyRole == CombatRole.MeleeStriker || allyRole == CombatRole.RangedSniper)
                        {
                            score += 35f;
                        }
                    }

                    if (best == null || score > best.Score)
                    {
                        best = new PlannedAction
                        {
                            Kind = ActionKind.UseAbility,
                            Ability = data,
                            Target = target,
                            Score = score,
                            Stage = 5,
                            Reason = $"Stage5 Extra-Turn {data.Name} -> {ally.CharacterName} (SoloMode={soloMode})"
                        };
                    }
                }
            }

            return best;
        }

        private static void AddWeaponAbilities(
            ItemEntityWeapon? weapon,
            List<AbilityData> candidates,
            HashSet<string> seenGuids,
            HashSet<string> usedAbilityGuids)
        {
            if (weapon?.Abilities == null)
            {
                return;
            }

            for (int i = 0; i < weapon.Abilities.Count; i++)
            {
                AbilityData? data = weapon.Abilities[i]?.Data;
                if (IsUsableInTurn(data, usedAbilityGuids) && data!.Blueprint != null && seenGuids.Add(data.Blueprint.AssetGuid))
                {
                    candidates.Add(data);
                }
            }
        }

        public static AbilityData? FindReloadAbility(BaseUnitEntity unit)
        {
            var activeSet = unit.Body?.CurrentHandsEquipmentSet;
            var primary = activeSet?.PrimaryHand?.MaybeWeapon;
            if (primary?.Abilities != null)
            {
                for (int i = 0; i < primary.Abilities.Count; i++)
                {
                    AbilityData? d = primary.Abilities[i]?.Data;
                    if (d != null && d.IsAvailable && IsReloadAbility(d))
                    {
                        return d;
                    }
                }
            }

            if (unit.Abilities?.Enumerable == null)
            {
                return null;
            }

            foreach (Ability ab in unit.Abilities.Enumerable)
            {
                if (ab?.Data != null && ab.Data.IsAvailable && IsReloadAbility(ab.Data))
                {
                    return ab.Data;
                }
            }

            return null;
        }

        public static bool IsReloadAbility(AbilityData data)
        {
            if (data?.Blueprint == null)
            {
                return false;
            }

            string name = data.Blueprint.name ?? string.Empty;
            return name.IndexOf("Reload", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsExtraTurnAbility(AbilityData data)
        {
            if (data?.Blueprint == null || !data.CanTargetFriends)
            {
                return false;
            }

            string name = data.Blueprint.name ?? string.Empty;
            return name.IndexOf("BringItDown", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("FinestHour", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("ExtraTurn", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static float GetHpPercent(BaseUnitEntity unit)
        {
            if (unit?.Health == null || unit.Health.MaxHitPoints <= 0)
            {
                return 100f;
            }
            return (unit.Health.HitPointsLeft * 100f) / unit.Health.MaxHitPoints;
        }

        private static bool IsUsableInTurn(AbilityData? data, HashSet<string> usedAbilityGuids)
        {
            if (data == null || data.Blueprint == null || !data.IsAvailable)
            {
                return false;
            }

            // Prevent infinite loops on 0-AP toggles/buffs
            if (data.CalculateActionPointCost() == 0 && usedAbilityGuids.Contains(data.Blueprint.AssetGuid))
            {
                return false;
            }

            return true;
        }

        private static bool HasBossEnemy(List<BaseUnitEntity> enemies)
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].Blueprint != null && enemies[i].Blueprint.DifficultyType >= UnitDifficultyType.MiniBoss)
                {
                    return true;
                }
            }
            return false;
        }

        private static float GetEnemyThreatBonus(BaseUnitEntity enemy)
        {
            float bonus = 0f;
            if (enemy.Blueprint != null)
            {
                if (enemy.Blueprint.DifficultyType >= UnitDifficultyType.Boss) bonus += 40f;
                else if (enemy.Blueprint.DifficultyType >= UnitDifficultyType.MiniBoss) bonus += 25f;
                else if (enemy.Blueprint.DifficultyType >= UnitDifficultyType.Elite) bonus += 15f;
            }

            ItemEntityWeapon? weapon = enemy.GetFirstWeapon();
            if (weapon?.Blueprint != null && !weapon.Blueprint.IsMelee && weapon.Blueprint.WarhammerMaxDistance >= 12)
            {
                bonus += 15f; // Enemy sniper
            }

            return bonus;
        }

        private static BaseUnitEntity? PickHighestThreatEnemy(List<BaseUnitEntity> enemies, AbilityData ability)
        {
            BaseUnitEntity? best = null;
            float bestScore = float.MinValue;

            for (int i = 0; i < enemies.Count; i++)
            {
                BaseUnitEntity enemy = enemies[i];
                if (!ability.CanTarget(new TargetWrapper(enemy)))
                {
                    continue;
                }

                float score = (enemy.Health?.HitPointsLeft ?? 0) * 0.25f + GetEnemyThreatBonus(enemy);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = enemy;
                }
            }

            return best;
        }

        private static BaseUnitEntity? PickBestAllyToBuff(BaseUnitEntity caster, List<BaseUnitEntity> allies, AbilityData ability)
        {
            BaseUnitEntity? best = null;
            float bestScore = float.MinValue;

            for (int i = 0; i < allies.Count; i++)
            {
                BaseUnitEntity ally = allies[i];
                if (ally == null || ally == caster || !ally.IsInGame || ally.LifeState.IsDead)
                {
                    continue;
                }

                if (!ability.CanTarget(new TargetWrapper(ally)))
                {
                    continue;
                }

                float score = ally.IsMainCharacter ? 100f : 50f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = ally;
                }
            }

            return best;
        }

        private static bool IsHealBlueprint(BlueprintAbility bp)
        {
            if (bp?.ComponentsArray == null) return false;
            for (int i = 0; i < bp.ComponentsArray.Length; i++)
            {
                if (bp.ComponentsArray[i] is AbilityEffectRunAction run && run.Actions?.Actions != null)
                {
                    for (int j = 0; j < run.Actions.Actions.Length; j++)
                    {
                        GameAction act = run.Actions.Actions[j];
                        if (act is ContextActionHealTarget) return true;
                    }
                }
            }
            return false;
        }

        private static bool IsDirectDamageBlueprint(BlueprintAbility bp)
        {
            if (bp?.ComponentsArray == null) return false;
            for (int i = 0; i < bp.ComponentsArray.Length; i++)
            {
                if (bp.ComponentsArray[i] is AbilityEffectRunAction run && run.Actions?.Actions != null)
                {
                    for (int j = 0; j < run.Actions.Actions.Length; j++)
                    {
                        if (run.Actions.Actions[j] is ContextActionDealDamage) return true;
                    }
                }
            }
            return false;
        }
    }
}
