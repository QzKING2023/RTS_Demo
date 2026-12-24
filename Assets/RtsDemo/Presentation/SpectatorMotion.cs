using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Presentation
{
    public static class SpectatorMotion
    {
        public static ObserverContact ContactAt(EntityManager manager, Entity unit, uint tick, int team) =>
            manager.HasComponent<UnitPoseSamples>(unit)
                ? manager.GetComponentData<UnitPoseSamples>(unit).Sight.At(tick, team)
                : ObserverContact.Hidden;

        // Retain a target only while this succeeds for the same Entity and
        // continuity value. Neither zoom nor an uninterrupted team switch breaks it.
        public static bool TryGetPose(EntityManager manager, Entity unit, out UnitPose pose, out uint continuity)
        {
            pose = default;
            continuity = 0;
            if (!manager.HasComponent<UnitLayerLinks>(unit) || !manager.HasComponent<UnitPoseSamples>(unit) ||
                !manager.HasComponent<Health>(unit)) return false;
            var system = manager.World.GetExistingSystemManaged<UnitMotionSystem>();
            if (system == null || !system.CanIdentify(unit)) return false;
            var samples = manager.GetComponentData<UnitPoseSamples>(unit);
            continuity = samples.Continuity;
            pose = manager.GetComponentData<UnitPose>(unit);
            var yaw = manager.GetComponentData<UnitTurretYaw>(unit);
            samples.Interpolate(manager.World.Time.ElapsedTime, ref pose, ref yaw);
            return true;
        }
    }

    public enum ObserverContact : byte { Hidden, Anonymous, Identified }

    // The published contact contains no hidden pose, owner or identity.
    internal readonly struct ObserverSight
    {
        private readonly uint tick;
        private readonly int observer;
        private readonly ObserverContact contact;
        public readonly bool Published;

        public ObserverSight(uint tick, int observer, int teams, TeamIntel intel)
        {
            this.tick = tick;
            this.observer = observer;
            Published = true;
            contact = Observation.Allows(teams, observer) ? ObserverContact.Identified :
                (intel.ForTeam(observer).Mask & (IntelMask.Radar | IntelMask.Sonar)) != 0
                    ? ObserverContact.Anonymous : ObserverContact.Hidden;
        }

        public ObserverContact At(uint now, int team) =>
            now == tick && team == observer ? contact : ObserverContact.Hidden;
    }

    // Each bit identifies a team that could see this sample. Intersect over a
    // history before carrying it to a different observer, even on a paused tick.
    internal static class Observation
    {
        public static int Teams(int owner, TeamIntel intel) => (1 << owner) |
            ((intel.Team0.Mask & IntelMask.Optical) != 0 ? 1 : 0) |
            ((intel.Team1.Mask & IntelMask.Optical) != 0 ? 2 : 0);

        public static int Teams(EntityManager manager, Entity unit) =>
            Teams(manager.GetComponentData<UnitSeatTeam>(unit).TeamIndex,
                manager.HasComponent<TeamIntel>(unit) ? manager.GetComponentData<TeamIntel>(unit) : default);

        public static bool Allows(int teams, int observer) => observer < 0 || (teams & (1 << observer)) != 0;
    }

    // Attached only by the spectator. A fixed step can run several times before
    // presentation, so sample at commit and use the ECS clock's scaled remainder.
    internal struct UnitPoseSamples : IComponentData
    {
        private UnitPose previous, current;
        private UnitTurretYaw previousYaw, currentYaw;
        private double committedAt;
        private uint tick;
        private bool known;
        private int previousTeams, currentTeams;
        public uint Continuity;
        public UnitDetail Detail;
        public bool CastShadow;
        public float2 Outline;
        public float3 IconPose;
        public ObserverSight Sight;

        public void Observe(uint now, double time, int team, int teams, UnitPose pose, UnitTurretYaw yaw)
        {
            if (!Observation.Allows(teams, team))
            {
                if (known) this = new UnitPoseSamples { Continuity = Continuity + 1 };
                return;
            }
            if (known && tick == now)
            {
                currentTeams &= teams;
                if (Observation.Allows(previousTeams & currentTeams, team)) return;
            }
            bool adjacent = known && tick + 1 == now && Observation.Allows(currentTeams, team);
            previousTeams = adjacent ? currentTeams : teams;
            currentTeams = teams;
            previous = adjacent ? current : pose;
            previousYaw = adjacent ? currentYaw : yaw;
            current = pose;
            currentYaw = yaw;
            committedAt = time;
            tick = now;
            known = true;
        }

        public readonly float Phase(double time) => math.saturate((float)((time - committedAt) * MatchState.TickRate));

        public readonly void Interpolate(double time, ref UnitPose pose, ref UnitTurretYaw yaw)
        {
            float t = Phase(time);
            if (!known || t >= 1) return;
            pose.Position = math.lerp(previous.Position, current.Position, t);
            pose.Elevation = math.lerp(previous.Elevation, current.Elevation, t);
            pose.HeadingRadians = Angle(previous.HeadingRadians, current.HeadingRadians, t);
            yaw.WorldYawRadians = Angle(previousYaw.WorldYawRadians, currentYaw.WorldYawRadians, t);
        }

        private static float Angle(float a, float b, float t)
        {
            float delta = b - a;
            return a + t * math.atan2(math.sin(delta), math.cos(delta));
        }
    }
}
