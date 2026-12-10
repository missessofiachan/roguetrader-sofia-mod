using System;
using System.Collections.Generic;

namespace SofiasAISuite.Core.Snapshots
{
    public enum ControlMode { SoloProtagonist = 0, FullAutoBattler = 1, CustomPerUnit = 2 }
    public enum CombatRole { Auto = 0, MeleeTank, MeleeStriker, RangedBurst, RangedSniper, SupportOfficer, PsykerHybrid, AdaptiveHybrid }
    public enum CoverLevel { None = 0, Half = 1, Full = 2, Invisible = 3 }
    public enum BeltCategory { Unknown = 0, HealSelf, HealAlly, InjuryRemoval, CombatStimm, OffensiveGrenade, UtilityDeployable }
    public enum AttackCategory { None = 0, SingleRanged, BurstOrAoeRanged, SingleMelee, AoeMelee }
    public enum ShieldQuadrant { Fore = 0, Port = 1, Starboard = 2, Aft = 3 }
    public enum SpaceWeaponArc { Prow, Port, Starboard, Dorsal }
    public enum SpaceStance { Balanced = 0, BroadsideBrawler, LongRangeSniper, CarrierKiter }
    public enum WaveMode { Off = 0, ModeA_Opportunistic = 1, ModeB_SideBasedAllParty = 2, ModeB_LordCaptainThenSquad = 3 }
    public enum HudDisplayMode { Hidden = 0, GroundBar = 1, VoidshipBar = 2 }

    public interface ITimeProvider
    {
        float NowSeconds { get; }
    }

    public sealed class FakeTimeProvider : ITimeProvider
    {
        public float NowSeconds { get; set; }
        public void Advance(float seconds) => NowSeconds += seconds;
    }

    public interface IActionDispatcher
    {
        bool Dispatch(string unitId, string actionKey, string targetKey);
    }

    public sealed class BeltItemSnapshot
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public BeltCategory Category { get; set; }
        public int ApCost { get; set; } = 1;
        public int RemainingUses { get; set; } = 1;
        public bool IsEquippedInBelt { get; set; } = true;
        public bool RemovesInjuries { get; set; }
        public bool HealsHp { get; set; }
    }

    public sealed class AbilitySnapshot
    {
        public string Guid { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int ApCost { get; set; } = 1;
        public bool IsAvailable { get; set; } = true;
        public bool IsWeaponAbility { get; set; }
        public bool IsMelee { get; set; }
        public bool IsBurstOrAoe { get; set; }
        public int AreaRadius { get; set; } = -1;
        public bool IsPull { get; set; }
        public int PullDistance { get; set; }
        public bool IsPsyker { get; set; }
        public int VeilChange { get; set; }
        public bool IsVeilStabilizer { get; set; }
        public bool IsPsychicTrail { get; set; }
        public bool IsPsychicFlare { get; set; }
        public bool FriendlyFireChecked { get; set; }
        public List<string> AffectedPartyIds { get; set; } = new List<string>();
        public bool IsHeroicAct { get; set; }
        public bool IsHeal { get; set; }
        public bool RemovesInjuries { get; set; }
        public bool IsBuffOrExploit { get; set; }
        public bool IsExploitPrimer { get; set; }
        public bool IsArmorShred { get; set; }
        public int RangeTiles { get; set; }
        public bool TargetsAllies { get; set; }
        public bool TargetsSelf { get; set; }
        public bool TargetsEnemies { get; set; }
        public bool IsExtraTurn { get; set; }
        public bool IsSelfDamage { get; set; }
        public int? SelfDamageCost { get; set; }
        public bool IsDotApplicator { get; set; }
        public int DotStacksApplied { get; set; }
        public bool IsDotDetonator { get; set; }
        public int DotDamagePerStack { get; set; }
        public bool IsFamiliarProtocol { get; set; }
        public bool IsMotiveDrain { get; set; }
        public bool IsMotiveEmpower { get; set; }
        public int MotiveForceDelta { get; set; }
        public bool IsAugmentAbility { get; set; }
        public int EstimatedDamage { get; set; } = 15;
        public List<string> AffectedEnemyIds { get; set; } = new List<string>();
    }

    public sealed class WeaponAmmoSnapshot
    {
        public bool IsMelee { get; set; }
        public int CurrentAmmo { get; set; }
        public int MaxAmmo { get; set; }
    }

    public sealed class UnitSnapshot
    {
        public string UniqueId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsMainCharacter { get; set; }
        public bool IsInPlayerParty { get; set; } = true;
        public bool IsPet { get; set; }
        public string? MasterUnitId { get; set; }
        public bool IsMaster { get; set; }
        public bool IsAlive { get; set; } = true;
        public bool IsIncapacitated { get; set; }
        public bool IsBossOrMiniBoss { get; set; }
        public bool IsGrandStrategist { get; set; }
        public bool HasGridPosition { get; set; }
        public int GridX { get; set; }
        public int GridY { get; set; }
        public int SizeWidth { get; set; } = 1;
        public int SizeHeight { get; set; } = 1;
        public int Hp { get; set; } = 100;
        public int MaxHp { get; set; } = 100;
        public int FreshInjuries { get; set; }
        public int MedicaeSkill { get; set; } = 30;
        public int Ap { get; set; } = 4;
        public float Mp { get; set; } = 8f;
        public int PrimaryAmmo { get; set; } = 10;
        public int PrimaryMaxAmmo { get; set; } = 10;
        public int ActiveWeaponIndex { get; set; } = -1;
        public int ReloadApCost { get; set; } = 2;
        public bool PrimaryIsMelee { get; set; }
        public bool HasMeleeBackupSet { get; set; }
        public bool HasLoadedRangedBackupSet { get; set; }
        public bool EngagedInMelee { get; set; }
        public int WeaponRange { get; set; } = 8;
        public int WeaponRateOfFire { get; set; } = 1;
        public int MotiveForceStacks { get; set; }
        public int ActiveDotStacks { get; set; }
        public int Armor { get; set; }
        public int ExploitStacks { get; set; }
        public bool PsychicTrailPrimed { get; set; }
        public int AttackDamageBonus { get; set; }
        public Dictionary<string, int> DistanceToEnemies { get; set; } = new Dictionary<string, int>();
        public HashSet<string> EnemiesOutOfSight { get; set; } = new HashSet<string>();
        public HashSet<string> ActiveAugments { get; set; } = new HashSet<string>();
        public double InitiativePriority { get; set; } = 10.0;
        public List<string> Archetypes { get; set; } = new List<string>();
        public List<AbilitySnapshot> Abilities { get; set; } = new List<AbilitySnapshot>();
        public List<BeltItemSnapshot> Items { get; set; } = new List<BeltItemSnapshot>();
        public List<WeaponAmmoSnapshot> EquippedWeapons { get; set; } = new List<WeaponAmmoSnapshot>();

        public float HpPercent => MaxHp > 0 ? (Hp * 100f / MaxHp) : 0f;
    }

    public sealed class TileSnapshot
    {
        public int X { get; set; }
        public int Y { get; set; }
        public float MpCost { get; set; }
        public CoverLevel CoverVsRanged { get; set; }
        public bool InHazard { get; set; }
        public bool AdjacentToEnemy { get; set; }
        public bool HasLosToEnemy { get; set; } = true;
        public bool FootprintClear { get; set; } = true;
    }

    public sealed class SpaceWeaponSnapshot
    {
        public string Name { get; set; } = string.Empty;
        public SpaceWeaponArc Arc { get; set; }
        public bool IsTorpedo { get; set; }
        public bool IsBroadside => Arc == SpaceWeaponArc.Port || Arc == SpaceWeaponArc.Starboard;
        public bool IsShieldStripper { get; set; }
        public bool IsAvailable { get; set; } = true;
    }

    public sealed class BridgePostAbilitySnapshot
    {
        public string Name { get; set; } = string.Empty;
        public bool IsRepair { get; set; }
        public bool IsHelmsmanBoost { get; set; }
        public bool IsAvailable { get; set; } = true;
    }

    public sealed class ShipSnapshot
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public float X { get; set; }
        public float Z { get; set; }
        public float HeadingDegrees { get; set; }
        public int HullHp { get; set; } = 100;
        public int HullMaxHp { get; set; } = 100;
        public Dictionary<ShieldQuadrant, int> Shields { get; set; } = new Dictionary<ShieldQuadrant, int>
        {
            { ShieldQuadrant.Fore, 100 },
            { ShieldQuadrant.Port, 100 },
            { ShieldQuadrant.Starboard, 100 },
            { ShieldQuadrant.Aft, 100 }
        };
        public List<SpaceWeaponSnapshot> Weapons { get; set; } = new List<SpaceWeaponSnapshot>();
        public List<BridgePostAbilitySnapshot> BridgeAbilities { get; set; } = new List<BridgePostAbilitySnapshot>();
        public float HullPercent => HullMaxHp > 0 ? (HullHp * 100f / HullMaxHp) : 0f;
    }
}
