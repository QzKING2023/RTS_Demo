using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum ProjectileEvent : byte { Launch, Hit, Intercepted }
    public enum ProjectileImpact : byte { None, Body, Shield, Terrain, Expired, OutOfBounds, AntiMissile }

    // 没有直接伤害的终点单列。撞地时仍可能产生多条同弹号的范围伤害。
    [InternalBufferCapacity(0)]
    public struct ProjectileEnd : IBufferElementData
    {
        public uint Tick, Shot, Source, Target;
        public byte Seat;
        public float2 Origin, Position;
        public float3 Point;
        public ProjectileImpact Impact;
        public IntelMask Contact;

        internal static void Record(DynamicBuffer<ProjectileEnd> ends, uint tick, in Projectile shot,
            in Impact impact, Body target = default)
        {
            ends.Add(new ProjectileEnd
            {
                Tick = tick, Shot = shot.ShotId, Source = shot.SourceId, Seat = shot.SourceSeat,
                Origin = shot.Origin.xz, Point = impact.Point, Impact = impact.Collision, Target = target.Id,
                Position = target.Pose.Position, Contact = target.Intel.ForTeam(shot.Team).Mask
            });
        }
    }

    // Full-information replay only. Retained for one step when a test observer opts in.
    // The body aimed at on launch can differ from the one actually struck.
    [InternalBufferCapacity(0)]
    public struct ProjectileEvidence : IBufferElementData
    {
        public uint Tick, Shot, Source, Target;
        public byte Seat, MountIndex;
        public ProjectileEvent Kind;
        public float2 Origin, Position;
        // 目标中心留在 Position。直接命中与同一发炮弹的范围伤害共用真实交点。
        public float3 Point;
        public ProjectileImpact Impact;
        public bool Splash;
        public IntelMask Contact;
        public float Damage;
        public bool Destroyed;

        internal static void Record(DynamicBuffer<ProjectileEvidence> trace, ProjectileEvent kind,
            uint tick, in Projectile projectile, in Body target, float damage = 0, Impact impact = default,
            bool groundLaunch = false)
        {
            trace.Add(new ProjectileEvidence
            {
                Tick = tick, Shot = projectile.ShotId, Source = projectile.SourceId, Seat = projectile.SourceSeat,
                MountIndex = projectile.MountIndex,
                Target = groundLaunch ? 0 : target.Id, Kind = kind, Origin = projectile.Origin.xz,
                Position = groundLaunch ? projectile.AimPosition : target.Pose.Position,
                Point = impact.Point, Impact = impact.Collision, Splash = impact.Splash,
                Contact = groundLaunch ? IntelMask.None : target.Intel.ForTeam(projectile.Team).Mask,
                Damage = damage, Destroyed = !groundLaunch && target.Hp <= 0
            });
        }
    }
}
