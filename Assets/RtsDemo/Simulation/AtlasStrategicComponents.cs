using System;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum StrategicMissileTier : byte
    {
        None = 0,
        Tactical = 1,
        Strategic = 2
    }

    public enum AtlasStrategicCommandKind : byte
    {
        None = 0,
        ProduceMissile = 1,
        CancelProduction = 2,
        LaunchMissile = 3,
        StartSubRefit = 4,
        CancelSubRefit = 5,
        PauseStrategicWork = 6
    }

    [InternalBufferCapacity(0)]
    public struct AtlasStrategicCommand : IBufferElementData, IComparable<AtlasStrategicCommand>
    {
        public byte SeatIndex;
        public uint ActorSimId;
        public AtlasStrategicCommandKind Kind;
        public float2 TargetPosition;
        public bool ResumeRequested;
        public int Sequence;

        public readonly int CompareTo(AtlasStrategicCommand other)
        {
            if (ActorSimId != other.ActorSimId) return ActorSimId.CompareTo(other.ActorSimId);
            if (Sequence != other.Sequence) return Sequence.CompareTo(other.Sequence);
            return ((byte)Kind).CompareTo((byte)other.Kind);
        }
    }

    public struct AtlasMissileDefenseState : IComponentData
    {
        public float CooldownRemaining;
        public uint LastInterceptTick;
        public uint InterceptCount;
    }

    // 战略发射井（162 / 163）、反导设施（164 / 165）与核潜艇（120）对外可观测的开盖/拦截机械触发状态；
    // 严禁包含备弹数、装填进度、整备状态、目标坐标或反导冷却时长。
    public struct AtlasStrategicApertureState : IComponentData
    {
        public uint LastLaunchTick;
        public uint LastInterceptTick;
    }

    public static class AtlasStrategicRules
    {
        public const ushort TacticalMissileSiloId = 162;
        public const ushort StrategicNuclearSiloId = 163;
        public const ushort TacticalMissileDefenseId = 164;
        public const ushort StrategicMissileDefenseId = 165;
        public const ushort NuclearSubmarineId = 120;

        public const float TacticalMissileMassCost = 600f;
        public const float TacticalMissileEnergyCost = 2160f;
        public const float TacticalMissileBuildSeconds = 45f;
        public const float TacticalMissileRange = 120f;
        public const float TacticalMissileDamage = 3600f;
        public const float TacticalMissileSplashRadius = 5f;
        public const float TacticalMissileFlightSeconds = 6f;
        public const float TacticalMissileArcGravity = 12f;

        public const float StrategicMissileMassCost = 10800f;
        public const float StrategicMissileEnergyCost = 36000f;
        public const float StrategicMissileBuildSeconds = 150f;
        public const float StrategicSiloRange = 320f;
        public const float SubmarineStrategicRange = 144f;
        public const float StrategicMissileDamage = 21600f;
        public const float StrategicMissileSplashRadius = 14f;
        public const float StrategicMissileFlightSeconds = 12f;
        public const float StrategicMissileArcGravity = 10f;

        public const float SubmarineRefitMassCost = 12420f;
        public const float SubmarineRefitEnergyCost = 41400f;
        public const float SubmarineRefitSeconds = 135f;

        public const float TacticalDefenseRadius = 32f;
        public const float TacticalDefenseCooldownSeconds = 18f;
        public const float StrategicDefenseRadius = 56f;
        public const float StrategicDefenseCooldownSeconds = 36f;

        public static bool IsMissileSilo(ushort unitId) =>
            unitId is TacticalMissileSiloId or StrategicNuclearSiloId;

        public static bool IsMissileDefense(ushort unitId) =>
            unitId is TacticalMissileDefenseId or StrategicMissileDefenseId;

        public static bool IsNuclearSubmarine(ushort unitId) =>
            unitId == NuclearSubmarineId;

        public static bool HasStrategicAperture(ushort unitId) =>
            IsMissileSilo(unitId) || IsMissileDefense(unitId) || IsNuclearSubmarine(unitId);

        public static StrategicMissileTier MissileTierOf(ushort launcherId) => launcherId switch
        {
            TacticalMissileSiloId => StrategicMissileTier.Tactical,
            StrategicNuclearSiloId or NuclearSubmarineId => StrategicMissileTier.Strategic,
            _ => StrategicMissileTier.None
        };

        public static bool TryGetMissileProduction(ushort launcherId, out float mass, out float energy, out float seconds)
        {
            switch (launcherId)
            {
                case TacticalMissileSiloId:
                    mass = TacticalMissileMassCost;
                    energy = TacticalMissileEnergyCost;
                    seconds = TacticalMissileBuildSeconds;
                    return true;
                case StrategicNuclearSiloId:
                case NuclearSubmarineId:
                    mass = StrategicMissileMassCost;
                    energy = StrategicMissileEnergyCost;
                    seconds = StrategicMissileBuildSeconds;
                    return true;
                default:
                    mass = energy = seconds = 0f;
                    return false;
            }
        }

        public static bool TryGetLaunchProfile(ushort launcherId, out StrategicMissileTier tier, out float range,
            out float damage, out float splashRadius, out float flightSeconds, out float gravity)
        {
            switch (launcherId)
            {
                case TacticalMissileSiloId:
                    tier = StrategicMissileTier.Tactical;
                    range = TacticalMissileRange;
                    damage = TacticalMissileDamage;
                    splashRadius = TacticalMissileSplashRadius;
                    flightSeconds = TacticalMissileFlightSeconds;
                    gravity = TacticalMissileArcGravity;
                    return true;
                case StrategicNuclearSiloId:
                    tier = StrategicMissileTier.Strategic;
                    range = StrategicSiloRange;
                    damage = StrategicMissileDamage;
                    splashRadius = StrategicMissileSplashRadius;
                    flightSeconds = StrategicMissileFlightSeconds;
                    gravity = StrategicMissileArcGravity;
                    return true;
                case NuclearSubmarineId:
                    tier = StrategicMissileTier.Strategic;
                    range = SubmarineStrategicRange;
                    damage = StrategicMissileDamage;
                    splashRadius = StrategicMissileSplashRadius;
                    flightSeconds = StrategicMissileFlightSeconds;
                    gravity = StrategicMissileArcGravity;
                    return true;
                default:
                    tier = StrategicMissileTier.None;
                    range = damage = splashRadius = flightSeconds = gravity = 0f;
                    return false;
            }
        }

        public static bool CanIntercept(ushort defenderId, StrategicMissileTier missileTier) => defenderId switch
        {
            TacticalMissileDefenseId => missileTier == StrategicMissileTier.Tactical,
            StrategicMissileDefenseId => missileTier is StrategicMissileTier.Tactical or StrategicMissileTier.Strategic,
            _ => false
        };

        public static float DefenseRadiusOf(ushort defenderId) => defenderId switch
        {
            TacticalMissileDefenseId => TacticalDefenseRadius,
            StrategicMissileDefenseId => StrategicDefenseRadius,
            _ => 0f
        };

        public static float DefenseCooldownOf(ushort defenderId) => defenderId switch
        {
            TacticalMissileDefenseId => TacticalDefenseCooldownSeconds,
            StrategicMissileDefenseId => StrategicDefenseCooldownSeconds,
            _ => 0f
        };
    }
}
