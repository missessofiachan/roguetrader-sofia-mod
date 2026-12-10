using System;
using System.Collections.Generic;
using SofiasAISuite.Concurrency;
using SofiasAISuite.Core;
using SofiasAISuite.Core.Brain;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Synergy;
using SofiasAISuite.Diagnostics;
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
using AbilityTag = SofiasAISuite.Core.Brain.AbilityTag;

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
        private static readonly SquadBlackboard Squad = new SquadBlackboard();

        public static PlannedAction? ScoreBestSurvivalAction(
            BaseUnitEntity unit,
            List<BaseUnitEntity> allies,
            HashSet<string> usedAbilityGuids)
        {
            int threshold = Main.Settings?.HealThresholdPercent ?? 65;

            PlannedAction? best = null;
            List<BeltConsumableInfo> belt = Main.Settings == null
                ? new List<BeltConsumableInfo>()
                : BeltConsumableScanner.ScanEquippedBelt(unit, respectPermissions: true);
            int totalMedkitUses = belt.Count == 0 ? 0 : BeltConsumableScanner.CountTotalMedkitUses(unit);
            foreach (BaseUnitEntity patient in allies)
            {
                if (patient == null || !patient.IsInGame || patient.LifeState.IsDead || patient.Health == null
                    || WaveReservationLedger.IsSupportLocked(patient, "Heal")) continue;
                float hpPercent = GetHpPercent(patient);
                bool needsHp = hpPercent < threshold && patient.Health.HitPointsLeft < patient.Health.MaxHitPoints;
                bool hasWounds = patient.Health.WoundFreshStacks > 0;
                if (!needsHp && !hasWounds) continue;

                if (unit.Abilities?.Enumerable != null)
                {
                    foreach (Ability ab in unit.Abilities.Enumerable)
                    {
                        AbilityData? data = ab?.Data;
                        if (!IsUsableInTurn(data, usedAbilityGuids) || data!.SourceItem != null) continue;
                        HashSet<AbilityTag> tags = LiveAbilityTagClassifier.Classify(data.Blueprint);
                        if (tags.Contains(AbilityTag.DirectDamage)) continue;
                        if (!AbilityCorrectnessGuard.HelpsPatient(tags.Contains(AbilityTag.Heal),
                            tags.Contains(AbilityTag.WoundRemoval), needsHp, hasWounds)) continue;
                        var target = new TargetWrapper(patient);
                        if (!data.CanTarget(target, out var unavailableReason))
                        {
                            MissedOpportunityTracker.RecordRejection(unit, data, $"Target: {unavailableReason}");
                            continue;
                        }
                        float score = 140f + (100f - hpPercent) + (hasWounds && tags.Contains(AbilityTag.WoundRemoval) ? 10f : 0f);
                        if (best == null || score > best.Score)
                            best = new PlannedAction
                            {
                                Kind = ActionKind.UseAbility, Ability = data, Target = target, Score = score, Stage = 1,
                                Reason = $"Stage1 Free Heal {data.Name} -> {patient.CharacterName} ({hpPercent:F0}% HP)"
                            };
                    }
                }

                if (Main.Settings == null) continue;
                bool emergency = MedkitReservePolicy.IsEmergency(hpPercent, hasWounds,
                    Main.SuiteSettings.Exploration.EmergencyMedkitBypassPercent);
                if (!MedkitReservePolicy.CanSpend(totalMedkitUses, Main.Settings.KeepReserveMedkits, emergency)) continue;
                foreach (BeltConsumableInfo item in belt)
                {
                    if (!AbilityCorrectnessGuard.HelpsPatient(item.HealsHp, item.HealsWounds, needsHp, hasWounds)
                        || !IsUsableInTurn(item.AbilityData, usedAbilityGuids)) continue;
                    var target = new TargetWrapper(patient);
                    if (!item.AbilityData.CanTarget(target)) continue;
                    float score = 120f + (100f - hpPercent) + (hasWounds && item.HealsWounds ? 10f : 0f);
                    if (best == null || score > best.Score)
                        best = new PlannedAction
                        {
                            Kind = ActionKind.UseAbility, Ability = item.AbilityData, Target = target, Score = score, Stage = 1,
                            Reason = $"Stage1 Belt Medkit {item.Item.Name} -> {patient.CharacterName} ({hpPercent:F0}% HP)"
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
                        if (data.CanTarget(selfTarget) && !LiveAbilityCorrectnessGuard.IsRedundantBuff(data, unit, unit))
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
                        BaseUnitEntity? priorityEnemy = PickHighestThreatEnemy(unit, enemies, data);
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
                        if (belt[i].AbilityData.CanTarget(selfTarget)
                            && !LiveAbilityCorrectnessGuard.IsRedundantBuff(belt[i].AbilityData, unit, unit))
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
            var threats = new List<SquadThreat>();
            for (int i = 0; i < enemies.Count; i++)
            {
                BaseUnitEntity enemy = enemies[i];
                if (!WaveOrchestrator.IsWaveActive || WaveReservationLedger.GetEffectiveHp(enemy) > 0)
                {
                    threats.Add(new SquadThreat
                    {
                        Id = enemy.UniqueId,
                        Priority = GetEnemyThreatBonus(enemy) + (100f - GetHpPercent(enemy)) * 0.1f
                    });
                }
            }
            Squad.Refresh(threats);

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
                HashSet<AbilityTag> tags = LiveAbilityTagClassifier.Classify(data.Blueprint);
                if (IsReloadAbility(data) || IsExtraTurnAbility(data))
                {
                    continue;
                }
                if (AbilityTagClassifier.HasHealingWithoutKnownDamage(tags))
                {
                    if (tags.Contains(AbilityTag.Unclassified))
                        MissedOpportunityTracker.RecordRejection(unit, data, "Unclassified: healing evidence without known direct damage");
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

                if (data.Weapon == null && !data.Blueprint.IsWeaponAbility && !data.Blueprint.IsGrenade && !tags.Contains(AbilityTag.DirectDamage) && !data.IsHeroicAct)
                {
                    if (tags.Contains(AbilityTag.Unclassified))
                        MissedOpportunityTracker.RecordRejection(unit, data, "Unclassified: no known direct offensive effect");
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

                    if (!data.CanTarget(target, out var unavailableReason))
                    {
                        MissedOpportunityTracker.RecordRejection(unit, data, $"Target: {unavailableReason}");
                        continue;
                    }

                    FriendlyFireReport ff = FriendlyFireSimulator.Evaluate(unit, data, target);
                    if (!ff.IsAllowed)
                    {
                        MissedOpportunityTracker.RecordRejection(unit, data, $"FriendlyFire: {ff.DisqualifyReason}");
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
                    float focusBonus = SquadSynergyCoordinator.FocusBonus(
                        Squad, enemy.UniqueId, Main.SuiteSettings.CombatGlobal.PartySynergyStrength);
                    score += focusBonus;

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
                            Reason = $"Stage4 {(focusBonus > 0f ? "[Synergy] Focus" : "Offense")} {data.Name} -> {enemy.CharacterName} (Hit={enemiesHit}, Kills={ff.KillCountEstimate})"
                        };
                    }
                    else
                    {
                        MissedOpportunityTracker.RecordRejection(unit, data, "Lower score than another candidate");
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
            bool useSynergy = Main.SuiteSettings.CombatGlobal.PartySynergyStrength > 0f;
            List<BaseUnitEntity> enemies = useSynergy ? ThreatMap.GetLivingEnemies(unit) : new List<BaseUnitEntity>();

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
                    if (useSynergy)
                    {
                        float damage = EstimateImmediateWeaponDamage(ally, enemies);
                        score += SquadSynergyCoordinator.ExtraTurnValue(
                            damage, ally.IsMainCharacter, soloMode, Main.SuiteSettings.CombatGlobal.LordCaptainSpotlightBonus)
                            * Math.Min(2f, Main.SuiteSettings.CombatGlobal.PartySynergyStrength);
                    }
                    else if (soloMode && ally.IsMainCharacter)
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
                            Reason = $"Stage5 {(useSynergy ? "[Synergy] " : "")}Extra-Turn {data.Name} -> {ally.CharacterName} (SoloMode={soloMode}, estimated score={score:F0})"
                        };
                    }
                }
            }

            return best;
        }

        private static float EstimateImmediateWeaponDamage(BaseUnitEntity ally, List<BaseUnitEntity> enemies)
        {
            float best = 0f;
            var hands = ally.Body?.CurrentHandsEquipmentSet;
            ItemEntityWeapon?[] weapons = { hands?.PrimaryHand?.MaybeWeapon, hands?.SecondaryHand?.MaybeWeapon };
            foreach (ItemEntityWeapon? weapon in weapons)
            {
                if (weapon?.Blueprint == null || weapon.Abilities == null
                    || (weapon.Blueprint.WarhammerMaxAmmo > 0 && weapon.CurrentAmmo <= 0))
                    continue;

                float damage = Math.Max(0, (weapon.Blueprint.WarhammerDamage + weapon.Blueprint.WarhammerMaxDamage) / 2f);
                foreach (Ability attack in weapon.Abilities)
                {
                    AbilityData? ability = attack?.Data;
                    if (ability?.Blueprint == null || !ability.Blueprint.IsWeaponAbility || IsReloadAbility(ability)
                        || ability.IsOnCooldown || !ability.HasEnoughAmmo || ability.IsRestricted)
                        continue;
                    foreach (BaseUnitEntity enemy in enemies)
                    {
                        var target = new TargetWrapper(enemy);
                        if (!ability.CanTarget(target)) continue;
                        FriendlyFireReport report = FriendlyFireSimulator.Evaluate(ally, ability, target);
                        if (!report.IsAllowed) continue;
                        float estimate = damage * Math.Max(1, report.EnemiesHit);
                        if (estimate > best) best = estimate;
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
            return LiveAbilityTagClassifier.Classify(data.Blueprint).Contains(AbilityTag.ExtraTurn)
                || name.IndexOf("BringItDown", StringComparison.OrdinalIgnoreCase) >= 0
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
            if (data == null || data.Blueprint == null)
            {
                return false;
            }

            if (!data.IsAvailable)
            {
                if (Main.SuiteSettings.Diagnostics.LogMissedOpportunities && data.Caster is BaseUnitEntity unavailableCaster)
                {
                    string reason = !data.HasEnoughActionPoint ? "Insufficient AP"
                        : !data.HasEnoughAmmo ? "Insufficient ammo"
                        : data.IsOnCooldown && !data.IsBonusUsage ? "Cooldown"
                        : "Unavailable: restriction, resource, or cast limit";
                    MissedOpportunityTracker.RecordRejection(unavailableCaster, data, reason);
                }
                return false;
            }

            if (LiveAbilityTagClassifier.Classify(data.Blueprint, inspectNestedActions: true)
                .Contains(AbilityTag.PotentialSelfDamage))
            {
                const string reason = "Possible caster damage has no verified upper bound for the HP safety floor";
                if (data.Caster is BaseUnitEntity caster)
                    MissedOpportunityTracker.RecordSafetyBlock(caster, data, reason);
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

        private static BaseUnitEntity? PickHighestThreatEnemy(BaseUnitEntity caster, List<BaseUnitEntity> enemies, AbilityData ability)
        {
            BaseUnitEntity? best = null;
            float bestScore = float.MinValue;

            for (int i = 0; i < enemies.Count; i++)
            {
                BaseUnitEntity enemy = enemies[i];
                if (!ability.CanTarget(new TargetWrapper(enemy))
                    || LiveAbilityCorrectnessGuard.IsRedundantBuff(ability, caster, enemy))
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

                if (!ability.CanTarget(new TargetWrapper(ally))
                    || LiveAbilityCorrectnessGuard.IsRedundantBuff(ability, caster, ally))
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
            if (bp == null) return false;
            HashSet<AbilityTag> tags = LiveAbilityTagClassifier.Classify(bp);
            return tags.Contains(AbilityTag.Heal) || tags.Contains(AbilityTag.InjuryRemoval);
        }

        private static bool IsDirectDamageBlueprint(BlueprintAbility bp)
        {
            return bp != null && LiveAbilityTagClassifier.Classify(bp).Contains(AbilityTag.DirectDamage);
        }
    }
}
