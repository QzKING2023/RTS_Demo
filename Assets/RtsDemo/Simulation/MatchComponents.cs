using System;
using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    [Serializable] public struct StartingUnit { public ushort UnitId; public int Count; }
    [Serializable] public struct SeatSetup
    {
        public byte SeatIndex, TeamIndex;
        public bool OverrideTeam;
        public Faction Faction;
        public int2 Anchor;
        public float MassStorageCap, EnergyStorageCap, StartingMass, StartingEnergy;
        public StartingUnit[] Loadout;
    }
    [Serializable] public class MatchSetup { public SeatSetup[] Seats; public uint Seed; }
    public struct MatchState : IComponentData
    {
        public const int TickRate = 30;
        public uint Tick, NextShotId, NextSimId, Seed;
        public bool Finished;
        public int WinningTeam;
        public readonly double MatchElapsedSeconds => Tick / (double)TickRate;
    }
    public struct SeatState : IBufferElementData
    {
        public byte SeatIndex, TeamIndex;
        public Faction Faction;
        public int LiveCores;
        public uint EliminationTick;
        // 仅供内部战报定位出局时被毁的核心，不向参战队伍公开。
        public uint LastCoreId;
    }
    public struct AiControlledSeat : IBufferElementData { public byte SeatIndex; }
    public struct SimId : IComponentData { public uint Value; }
    public struct Health : IComponentData { public float Current; }
    public struct Wreckage : IComponentData { public float MassValue; }
    // Opt-in, one tick of regional loss evidence. The authoritative SeatLedger
    // still counts the entire defeated army when a seat is eliminated.
    [InternalBufferCapacity(0)]
    public struct BattlefieldLoss : IBufferElementData
    {
        public uint SimId;
        public byte Seat;
        public float2 Position;
        public float Mass;
    }
    public struct LandOrder : IComponentData
    {
        public bool HasGoal;
        public int2 GoalCell;
        public bool HasDestination;
        public float2 Destination;
        // 仅在这个位置仍能目视到核心时优先射击。没有可用于跨迷雾追踪的实体编号。
        public bool FocusVisibleCore;
        public float2 CorePosition;
        // 只有具备地点攻击能力的曲射武器读取此坐标。它不指向任何隐藏实体。
        public bool AttackGround;
        public float2 GroundPosition;
    }
    public struct WeaponMount
    {
        public uint TargetId, NextFireTick, LastFireTick, ShotCount;
        public float WorldYawRadians;
    }

    // 主武器的朝向仍由 UnitTurretYaw 发布。副武器按固定炮位顺序独立瞄准和装填。
    public struct WeaponState : IComponentData
    {
        public uint TargetId, NextFireTick, LastFireTick, ShotCount;
        public FixedList128Bytes<WeaponMount> Additional;
        public int StillTicks;
        public uint MissileCount;
        public bool LastMissile, HasPreviousPose, BreakingAway;
        public float PreviousHeading;
        public float2 PreviousPosition, PassOrigin;
    }
    public struct Projectile : IBufferElementData
    {
        public uint ShotId, SourceId, LaunchTick;
        public byte Team, SourceSeat, MountIndex;
        public bool GroundSplashOnly;
        public float DropSeconds, LaunchHeight;
        public RtsDemo.Core.CombatDomainMask TargetDomains;
        public StrategicMissileTier StrategicTier;
        public bool Waterborne;
        // For the firing team's tracer. Never recover an anonymous target's height from Velocity.
        public bool AnonymousAim;
        public float2 AimPosition;
        public float3 Origin, Velocity;
        public float Gravity, Lifetime, Damage, SplashRadius;

        // The physical round can keep flying past the intended point. Only an
        // optically identified shot may use this time for a team-view tracer.
        static float Overrun(float gravity) => gravity > 0 ? 1f : 1f / MatchState.TickRate;
        public static float FlightLifetime(float aimDuration, float gravity) => aimDuration + Overrun(gravity);
        public readonly float AimDuration => Lifetime - Overrun(Gravity);

        // 航空鱼雷的 Origin 是入水点。下落段和水下航行共用同一条时间线。
        public readonly float3 PositionAt(float age)
        {
            if (age >= DropSeconds)
                return Ballistics.Position(Origin, Velocity, Gravity, age - DropSeconds);
            var point = Origin;
            point.y = math.lerp(LaunchHeight, Origin.y, age / DropSeconds);
            return point;
        }
    }
}
