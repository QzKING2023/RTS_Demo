using System.Collections.Generic;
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
        public static void CollectDeposits(ref MapBlueprintBlob map, List<int2> result)
        {
            result.Clear();
            for (int i = 0; i < map.MassDeposits.Length; i++)
                result.Add(map.MassDeposits[i]);
        }

        public static bool OpticalVisible(ref MapBlueprintBlob map, float3 from, float3 to, float range) =>
            range > 0 && math.distancesq(from.xz,to.xz) <= range * range &&
            !MapQuery.IsBallisticPathBlocked(ref map,from,to-from,0,1);

        // 回收只考虑目视可见的残骸。残骸与同格中心可能分处视野边界两侧。
        public static void CollectVisibleWrecks(ref MapBlueprintBlob map, List<SurfaceSight> observers,
            NativeArray<SimId> ids, NativeArray<UnitPose> poses, NativeArray<Wreckage> wrecks,
            List<(uint id, int2 cell, float2 position)> result)
        {
            for (int i = 0; i < wrecks.Length; i++)
            {
                if (wrecks[i].MassValue <= 0) continue;
                var position = poses[i].Position;
                foreach (var sight in observers)
                {
                    if (!sight.Sees(ref map, position)) continue;
                    result.Add((ids[i].Value, (int2)math.floor(position / map.CellSize), position));
                    break;
                }
            }
        }

        // 完工建筑和阿特拉斯机动单位的基础光学不依赖供电。工地没有视野。
        public readonly struct SurfaceSight
        {
            public readonly float3 Origin;
            public readonly float Range;
            public readonly bool WaterOnly;
            readonly float underwaterRange, shallowRange, observationOffset;

            public float3 Observation(ref MapBlueprintBlob map) =>
                map.HeightField.IsCreated ? Origin + new float3(0, observationOffset, 0) : Origin;

            public SurfaceSight(in UnitDefinitionBlob unit, float3 origin, bool site, bool offline)
            {
                Origin = origin;
                observationOffset = UnitGeometryCatalog.TryGet(unit, out var geometry)
                    ? geometry.ObservationY - unit.Space.HalfHeight : 0;
                WaterOnly = unit.Identity.Domain == CombatDomain.Submerged;
                bool needsPower = !unit.Identity.IsStructure && unit.Identity.Faction != Faction.Atlas;
                float range = site || offline && needsPower ? 0 : unit.Combat.OpticalRange;
                underwaterRange = WaterOnly ? range : 0;
                shallowRange = unit.Identity.Domain is CombatDomain.SeaSurface or CombatDomain.Air
                    ? range * .5f : underwaterRange;
                Range = !WaterOnly ? range : unit.Space.Band == HeightBand.Shallow ? range * .5f : 0;
            }

            public float RangeFor(CombatDomain target, HeightBand band) => target switch
            {
                CombatDomain.Submerged => band == HeightBand.Shallow ? shallowRange : underwaterRange,
                CombatDomain.Land when WaterOnly => 0,
                _ => Range
            };

            public bool SeesUnit(ref MapBlueprintBlob map, in UnitDefinitionBlob unit, in UnitPose pose)
            {
                float range = RangeFor(unit.Identity.Domain, unit.Space.Band);
                if (!map.HeightField.IsCreated) return OpticalVisible(ref map, Origin, pose.Center, range);
                if (range <= 0 || math.distancesq(Origin.xz, pose.Position) > range * range) return false;

                // 射程仍从中心量起。连续地形使用离线烘焙的观测高度。
                var eye = Observation(ref map);
                var point = pose.Center;
                for (int i = 0; i < LandCombatSystem.StructurePointCount; i++)
                {
                    point.y = LandCombatSystem.StructureHeight(unit, pose, i);
                    if (!MapQuery.IsBallisticPathBlocked(ref map, eye, point - eye, 0, 1)) return true;
                }
                return false;
            }

            public bool Sees(ref MapBlueprintBlob map, float2 position)
            {
                if (Range <= 0 || math.distancesq(Origin.xz, position) > Range * Range ||
                    !MapQuery.TryGetSurfaceHeight(ref map, position, out float height) ||
                    WaterOnly && height >= map.WaterY) return false;
                var target = new float3(position.x, math.max(height, map.WaterY) + .5f, position.y);
                return OpticalVisible(ref map, Observation(ref map), target, Range);
            }
        }

        // 声呐按海平面的水平线段逐格查干地。深水鱼雷撞到浅滩海床时，声呐仍可穿过。
        static bool ContinuousWater(ref MapBlueprintBlob map, float2 from, float2 to)
        {
            float3 origin = new(from.x, map.WaterY, from.y);
            float3 segment = new(to.x - from.x, 0, to.y - from.y);
            return !MapQuery.TryGetBallisticTerrainHit(ref map, origin, segment, 0, 1, true, out _);
        }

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
                        if ((echo.Mask & IntelMask.Optical) == 0 && distance <= stats.OpticalRange)
                        {
                            var sight = new SurfaceSight(observer.Def, observer.Center,
                                observer.Building.IsSite, observer.SensorsOffline);
                            if (sight.SeesUnit(ref Map.Value, target.Def, target.Pose))
                                echo.Mask |= IntelMask.Optical;
                        }
                        if (!observer.SensorsOffline && domain != CombatDomain.Submerged && stats.RadarRange > 0 && distance <= stats.RadarRange)
                            echo.Mask |= IntelMask.Radar;
                        if (!observer.SensorsOffline && (domain == CombatDomain.Submerged || domain == CombatDomain.SeaSurface) &&
                            (echo.Mask & IntelMask.Sonar) == 0 && stats.SonarRange > 0 && distance <= stats.SonarRange &&
                            ContinuousWater(ref Map.Value, observer.Pose.Position, target.Pose.Position))
                            echo.Mask |= IntelMask.Sonar;
                        if (echo.Mask == 0) continue;
                        echo.Domain = domain;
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
