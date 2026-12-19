using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum ProjectileEvent : byte { Launch, Hit, Intercepted }

    // Full-information replay only. Retained for one step when a test observer opts in.
    // The body aimed at on launch can differ from the one actually struck.
    [InternalBufferCapacity(0)]
    public struct ProjectileEvidence : IBufferElementData
    {
        public uint Tick, Shot, Source, Target;
        public byte Seat;
        public ProjectileEvent Kind;
        public float2 Origin, Position;
        public IntelMask Contact;
        public float Damage;
        public bool Destroyed;

        internal static void Record(DynamicBuffer<ProjectileEvidence> trace, ProjectileEvent kind,
            uint tick, in Projectile projectile, in Body target, float damage = 0)
        {
            trace.Add(new ProjectileEvidence
            {
                Tick = tick, Shot = projectile.ShotId, Source = projectile.SourceId, Seat = projectile.SourceSeat,
                Target = target.Id, Kind = kind, Origin = projectile.Origin.xz, Position = target.Pose.Position,
                Contact = target.Intel.ForTeam(projectile.Team).Mask, Damage = damage, Destroyed = target.Hp <= 0
            });
        }
    }
}
