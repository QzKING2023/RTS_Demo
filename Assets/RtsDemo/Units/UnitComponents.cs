using RtsDemo.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public enum LatticeNodeKind : byte { None, Prime, SubCore, Relay, Facility, WarGate }

    public struct UnitIdentity : IComponentData
    {
        public const byte CommandCoreFlag = 1 << 0;
        public const byte TurretFlag = 1 << 1;
        public const byte AmphibiousFlag = 1 << 6;
        public const byte SiphonCystFlag = 1 << 7;
        public readonly bool IsAmphibious => (Flags & AmphibiousFlag) != 0;
        public readonly bool WalksOnSeabed => !IsStructure && UnitId is 118 or 122;
        public readonly bool NeedsDryLand => Faction == Core.Faction.Atlas && Domain == CombatDomain.Land &&
            !IsStructure && !IsAmphibious && !Hover && !WalksOnSeabed;
        public readonly bool IsSiphonCyst => (Flags & SiphonCystFlag) != 0;

        public LatticeNodeKind NodeKind;
        public readonly bool Hover => (Flags & 16) != 0;
        public readonly bool IsColonizerPod => (Flags & 32) != 0;
        public ushort UnitId;
        public int CatalogIndex;
        public Faction Faction;
        public CombatDomain Domain;
        public TacticalRole Role;
        public TechTier Tier;
        public byte Flags;

        public readonly bool IsMotherMass => Faction == Core.Faction.Amalgam && IsCommandCore;
        public readonly bool IsCommandCore => (Flags & CommandCoreFlag) != 0;
        public const byte StructureFlag = 4;
        public const byte UniversalFactoryFlag = 1 << 3;
        public readonly bool IsUniversalFactory => (Flags & UniversalFactoryFlag) != 0;
        public readonly bool IsStructure => (Flags & StructureFlag) != 0;
        public readonly bool HasTurret => (Flags & TurretFlag) != 0;
    }

    public struct UnitSeatTeam : IComponentData
    {
        public byte SeatIndex;
        public byte TeamIndex;
    }

    public struct UnitPose : IComponentData
    {
        public float2 Position;
        // Committed world-space body center. Presentation offsets never enter this value.
        public float Elevation;
        public readonly float3 Center => new(Position.x, Elevation, Position.y);
        public readonly float BottomY(UnitSpace space) => Elevation - space.HalfHeight;
        public readonly float TopY(UnitSpace space) => Elevation + space.HalfHeight;
        public float HeadingRadians;
        // 仅显式上浮指令置位。不能从随海床改变的几何高度推断识潜权限。
        public bool Surfaced;
    }

    public struct UnitTurretYaw : IComponentData
    {
        public float WorldYawRadians;
    }

    public struct UnitVisualState : IComponentData
    {
        public float VisualScale;
        public float PulsePhase;
        public byte Flags;
    }

    public struct UnitLayerLinks : IComponentData
    {
        public Entity ShadowEntity;
        public Entity ChassisEntity;
        public Entity TurretEntity;
        public Entity IconEntity;
        public Entity RadarSquare, RadarHeading, SonarRings, SonarDiamond;
    }

    public enum UnitLayerKind : byte { Shadow, Chassis, Turret, TacticalIcon, RadarSquare, RadarHeading, SonarRings, SonarDiamond }

    public struct UnitLayerTag : IComponentData
    {
        public Entity OwnerUnit;
        public UnitLayerKind Kind;
    }

    public struct StrategicZoomSingleton : IComponentData
    {
        public float ZoomPercent;
        public float World25DAlpha;
        public float WaterImmersion;
        public Entity SelectedUnit;
        public uint SelectionContinuity;
        public float TacticalIconAlpha;
        public byte DiegeticBadgesVisible;
        public float IconWorldScale;
        public float3 CameraFocus;
        public float ProjectionSlope;
        public float BillboardDepth;
        public float OrthographicSize;
        public float3 CameraRight;
        public float3 CameraUp;
        public float3 CameraForward;
    }
}
