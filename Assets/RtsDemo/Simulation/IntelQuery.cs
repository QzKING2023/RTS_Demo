using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Burst;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class IntelQuery
    {
        public static bool OpticalVisible(ref MapBlueprintBlob map, float3 from, float3 to, float range) =>
            range > 0 && math.distancesq(from.xz,to.xz) <= range * range &&
            !MapQuery.IsBallisticPathBlocked(ref map,from,to-from,0,1);

        internal static void Merge(BlobAssetReference<MapBlueprintBlob> map, SpatialGrid team0, SpatialGrid team1, NativeList<Body> bodies,
            NativeArray<TeamIntel> output, float maxRange)
        {
            using var intelScope = StageDiagnostics.Measure(Stage.Intelligence);
            var job = new Visibility { Map = map, Team0 = team0, Team1 = team1, Bodies = bodies.AsArray(), Output = output, Range = maxRange };
            if (bodies.Length < 64) job.Run(bodies.Length);
            else StageDiagnostics.RunParallel(job, bodies.Length, 32);
            for (int i = 0; i < bodies.Length; i++) bodies.ElementAt(i).Intel = output[i];
        }

        [BurstCompile]
        struct Visibility : IJobParallelFor
        {
            [ReadOnly] public NativeArray<Body> Bodies;
            [ReadOnly] public SpatialGrid Team0, Team1;
            public BlobAssetReference<MapBlueprintBlob> Map;
            public float Range;
            [WriteOnly] public NativeArray<TeamIntel> Output;
            public void Execute(int i)
            {
                using var jobScope = StageDiagnostics.ExecuteJob();
                var target = Bodies[i];
                TeamIntel intel = default;
                if (target.Hp > 0)
                {
                    var domain = target.Def.Identity.Domain;
                    var desiredMask = domain == CombatDomain.Submerged ? IntelMask.Optical | IntelMask.Sonar :
                        domain == CombatDomain.SeaSurface ? IntelMask.Optical | IntelMask.Radar | IntelMask.Sonar :
                        IntelMask.Optical | IntelMask.Radar;
                    var enemies = target.Owner.TeamIndex == 0 ? Team1 : Team0;
                    // Sensor ranges are measured center to center. Hull radii do not extend visibility.
                    var nearby = enemies.QueryCells(enemies.Cell(target.Pose.Position-Range),
                        enemies.Cell(target.Pose.Position+Range));
                    while (nearby.Next(out int j))
                    {
                        var observer = Bodies[j];
                        if (observer.Hp <= 0 || observer.Owner.TeamIndex == target.Owner.TeamIndex) continue;
                        var stats = observer.Def.Combat;
                        var team = observer.Owner.TeamIndex;
                        var echo = intel.ForTeam(team);
                        var distance = math.distance(observer.Pose.Position,target.Pose.Position);
                        if ((echo.Mask & IntelMask.Optical)==0 && distance <= stats.OpticalRange &&
                            (domain != CombatDomain.Submerged || observer.Def.Identity.Domain == CombatDomain.Submerged) &&
                            OpticalVisible(ref Map.Value,observer.Center,target.Center,stats.OpticalRange))
                            echo.Mask |= IntelMask.Optical;
                        if (!observer.SensorsOffline && domain != CombatDomain.Submerged && stats.RadarRange > 0 && distance <= stats.RadarRange)
                            echo.Mask |= IntelMask.Radar;
                        if (!observer.SensorsOffline && (domain == CombatDomain.Submerged || domain == CombatDomain.SeaSurface) &&
                            stats.SonarRange > 0 && distance <= stats.SonarRange) echo.Mask |= IntelMask.Sonar;
                        if (echo.Mask == 0) continue;
                        echo.Position = target.Pose.Position;
                        echo.Velocity = (echo.Position-target.StartPosition)*MatchState.TickRate;
                        if (team == 0) intel.Team0 = echo; else intel.Team1 = echo;
                        if (echo.Mask == desiredMask) break;
                    }
                }
                Output[i] = intel;
            }
        }
    }
}
