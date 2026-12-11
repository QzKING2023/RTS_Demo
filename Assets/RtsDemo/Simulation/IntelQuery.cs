using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class IntelQuery
    {
        public static bool OpticalVisible(ref MapBlueprintBlob map, float3 from, float3 to, float range) =>
            range > 0 && math.distancesq(from.xz,to.xz) <= range * range &&
            !MapQuery.IsBallisticPathBlocked(ref map,from,to-from,0,1);

        internal static void Merge(ref MapBlueprintBlob map, SpatialGrid grid, NativeList<Body> bodies)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                var target = bodies[i];
                target.Intel = default;
                bodies[i] = target;
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                var observer = bodies[i];
                if (observer.Hp <= 0) continue;
                var stats = observer.Def.Combat;
                float range = math.max(stats.OpticalRange,math.max(stats.RadarRange,stats.SonarRange));
                var nearby = grid.Query(observer.Pose.Position-range,observer.Pose.Position+range);
                while (nearby.Next(out int j))
                {
                    var target = bodies[j];
                    if (target.Owner.TeamIndex == observer.Owner.TeamIndex || target.Hp <= 0) continue;
                    float distance = math.distance(observer.Pose.Position,target.Pose.Position);
                    var domain = target.Def.Identity.Domain;
                    IntelMask mask = IntelMask.None;
                    if (stats.OpticalRange > 0 && distance <= stats.OpticalRange &&
                        (domain != CombatDomain.Submerged || observer.Def.Identity.Domain == CombatDomain.Submerged) &&
                        OpticalVisible(ref map,observer.Center,target.Center,stats.OpticalRange))
                        mask |= IntelMask.Optical;
                    if (!observer.SensorsOffline && domain != CombatDomain.Submerged &&
                        stats.RadarRange > 0 && distance <= stats.RadarRange) mask |= IntelMask.Radar;
                    if (!observer.SensorsOffline && (domain == CombatDomain.Submerged || domain == CombatDomain.SeaSurface) &&
                        stats.SonarRange > 0 && distance <= stats.SonarRange) mask |= IntelMask.Sonar;
                    if (mask == 0) continue;
                    int team = observer.Owner.TeamIndex;
                    var echo = target.Intel.ForTeam(team);
                    echo.Mask |= mask;
                    echo.Position = target.Pose.Position;
                    echo.Velocity = (echo.Position-target.StartPosition)*MatchState.TickRate;
                    if (team == 0) target.Intel.Team0 = echo;
                    else target.Intel.Team1 = echo;
                    bodies[j] = target;
                }
            }
        }
    }
}
