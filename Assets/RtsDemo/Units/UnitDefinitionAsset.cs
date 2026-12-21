using System;
using RtsDemo.Core;
using UnityEngine;

namespace RtsDemo.Units
{
    public enum HeightBand : byte { Unspecified, Ground, SeaSurface, LowAir, HighAir, Shallow, Deep }

    [Flags]
    public enum HeightBandMask : byte
    {
        None = 0,
        Ground = 1 << ((int)HeightBand.Ground - 1),
        SeaSurface = 1 << ((int)HeightBand.SeaSurface - 1),
        LowAir = 1 << ((int)HeightBand.LowAir - 1),
        HighAir = 1 << ((int)HeightBand.HighAir - 1),
        Shallow = 1 << ((int)HeightBand.Shallow - 1),
        Deep = 1 << ((int)HeightBand.Deep - 1),
        All = Ground | SeaSurface | LowAir | HighAir | Shallow | Deep
    }

    [Serializable]
    public struct UnitSpace
    {
        public HeightBand Band;
        [Tooltip("Target bands excluded after the combat domain check. None preserves all domain combinations.")]
        public HeightBandMask ExcludedTargetBands;
        public readonly bool AllowsTarget(HeightBand band) =>
            ((int)ExcludedTargetBands & (1 << ((int)band - 1))) == 0;
        [Tooltip("Simulation height is the body center. Top and bottom are half a body height away.")]
        public float BodyHeight;
        [Tooltip("Free space required above the top of the body.")]
        public float ClearanceAbove;
        [Tooltip("Free space required below the bottom of the body.")]
        public float ClearanceBelow;
        public readonly float HalfHeight => BodyHeight * .5f;

        // Zero is an explicit, valid clearance. Leave omitted fields invalid until authored.
        public static UnitSpace Unauthored => new UnitSpace { ClearanceAbove = -1, ClearanceBelow = -1 };
    }

    [Serializable]
    public struct UnitChassisConfig
    {
        public float ChassisRadius;
        public bool IsCommandCore;
        public bool IsStructure;
        public bool IsUniversalFactory;
        public bool Hover, IsColonizerPod;
        public bool IsAmphibious, IsSiphonCyst;
        public LatticeNodeKind NodeKind;
    }

    [Serializable]
    public struct UnitTurretConfig
    {
        public bool HasTurret;
        public Vector3 TurretOffset;
    }

    [Serializable]
    public struct UnitCombatStats
    {
        public float MoveSpeed;
        public float MaxHealth;
        public float MassCost;
        public float EnergyCost;
        public float BuildTime;
        public float OpticalRange;
        public float RadarRange;
        public float SonarRange;
        public float DetonationDamage, DetonationRadius;
    }

    public enum WeaponMode : byte { None, Direct, Indirect, Beam }

    [Serializable]
    public struct WeaponProfile
    {
        public RtsDemo.Core.CombatDomainMask TargetDomains;
        public bool Waterborne;
        public WeaponMode Mode;
        public float EnergyPerShot;
        public float Range, Speed, Gravity, Damage, SplashRadius, TurnRate, MuzzleHeight;
        public int ReloadTicks;
        // 零值表示没有近距盲区、全向、无需停稳和单发。射界以车体或机头为准。
        public float MinRange, HalfArcDegrees;
        public int SettleTicks, Salvo;
        public bool HorizontalSpeed, RequiresPass, GroundSplashOnly;
        // 30 Hz 下的半步间隔由长短两次装填交替实现。
        public bool ShortenEvenReload;
    }

    [Serializable]
    public struct EconomyProfile
    {
        public float BuildPower, WorkRange, ReclaimRate, ExtractionRate;
        public float EnergyGeneration, MassStorage, EnergyStorage, EnergyUpkeep;
        public float ShieldRadius, ShieldHealth, ShieldRecharge;
        public int ShieldCooldownTicks;
    }

    [CreateAssetMenu(menuName = "RTS Demo/Unit Definition")]
    public sealed class UnitDefinitionAsset : ScriptableObject
    {
        public ushort UnitId;
        public string DisplayName;
        public Faction Faction;
        public CombatDomain Domain;
        public TacticalRole Role;
        public TechTier Tier = TechTier.T1;
        public UnitChassisConfig Chassis;
        public UnitSpace Space = UnitSpace.Unauthored;
        public UnitTurretConfig Turret;
        public UnitCombatStats Combat;
        public WeaponProfile Weapon;
        [Tooltip("副炮位从 1 开始连续排列。按阶配置时，依次填写 T1、T2、T3 三组相同数量的炮位。")]
        public WeaponProfile[] AdditionalWeapons = Array.Empty<WeaponProfile>();
        public bool AdditionalWeaponsByTier;
        public EconomyProfile Economy;
        public float WreckageFraction = .5f;
    }
}
