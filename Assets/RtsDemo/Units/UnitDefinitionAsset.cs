using System;
using RtsDemo.Core;
using UnityEngine;

namespace RtsDemo.Units
{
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
        public UnitTurretConfig Turret;
        public UnitCombatStats Combat;
        public WeaponProfile Weapon;
        public EconomyProfile Economy;
        public float WreckageFraction = .5f;
    }
}
