using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Presentation
{
    public static class SpectatorMotion
    {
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

    // Attached only by the spectator. A fixed step can run several times before
    // presentation, so sample at commit and use the ECS clock's scaled remainder.
    internal struct UnitPoseSamples : IComponentData
    {
        private UnitPose previous, current;
        private UnitTurretYaw previousYaw, currentYaw;
        private double committedAt;
        private uint tick;
        private bool known;
        private int observer;
        public uint Continuity;

        public void Observe(uint now, double time, int team, bool identified, UnitPose pose, UnitTurretYaw yaw)
        {
            if (!identified)
            {
                if (known) this = new UnitPoseSamples { Continuity = Continuity + 1 };
                return;
            }
            if (known && observer == team && tick == now) return;
            bool adjacent = known && observer == team && tick + 1 == now;
            observer = team;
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
