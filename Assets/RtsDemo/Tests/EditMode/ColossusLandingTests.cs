using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class ColossusLandingTests
    {
        // 西南岸的两条中心线相隔 12 米。东北岸把起终点绕地图中心转半圈。
        // 车长 13.8 米，起点车头距坡脚、终点车尾距坡顶各留 1.1 米。
        internal static float2 RoutePoint(int2 size, bool northeast, int lane, bool ashore)
        {
            float2 p = new(ashore ? 138 : 184, lane == 0 ? 108 : 120);
            return northeast ? (float2)size - p : p;
        }

        [Test]
        public void SouthwestPairDrivesFromDeepWaterOntoDryLand() => DrivePair(false);

        [Test]
        public void NortheastPairDrivesFromDeepWaterOntoDryLand() => DrivePair(true);

        static void DrivePair(bool northeast)
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            Assert.IsTrue(catalog.Value.TryGetById(122, out var def));
            var blueprint = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(blueprint, Allocator.Persistent);
            ref var map = ref blob.Value;
            var size = map.HeightField.Size;
            var pair = new NativeArray<Body>(2, Allocator.Temp);
            var grid = new SpatialGrid();
            grid.Reset(map.Size, pair.Length, map.CellSize, def.ChassisRadius);
            try
            {
                float heading = (northeast ? 1 : -1) * math.PI * .5f;
                for (int i = 0; i < pair.Length; i++)
                {
                    float2 start = RoutePoint(size, northeast, i, false);
                    var pose = new UnitPose { Position = start, HeadingRadians = heading };
                    var site = DomainMovement.Sweep(ref map, def, pose, start, heading);
                    Assert.IsTrue(site.Allowed, site.Reason.ToString());
                    pose.Elevation = site.Center.y;
                    CheckEnds(ref map, def, pose, map.Elevations.SeabedY);
                    var body = new Body { Id = (uint)i + 1, Hp = def.Combat.MaxHealth, Def = def, Pose = pose };
                    LandCombatSystem.SetCoastalDomain(ref map, ref body);
                    Assert.AreEqual(CombatDomain.Submerged, body.Def.Identity.Domain);
                    pair[i] = body;
                    grid.Add(grid.Cell(start), i);
                }

                // 只给直行目的地。逐刻走正式的速度、避让、支撑和整段足迹检查，绝不重设车位。
                float minClearance = float.PositiveInfinity;
                for (int tick = 1; tick <= 100 * MatchState.TickRate; tick++)
                {
                    bool arrived = true;
                    for (int i = 0; i < pair.Length; i++)
                    {
                        var b = pair[i];
                        b.StartPosition = b.Pose.Position;
                        b.StartHeading = b.Pose.HeadingRadians;
                        float2 goal = RoutePoint(size, northeast, i, true);
                        if (math.any(b.StartPosition != goal) &&
                            !LandMovement.Advance(ref map, ref grid, pair, i, ref b, goal))
                            Assert.Fail($"第 {tick} 刻，车道 {i} 在 {b.StartPosition} 受阻");
                        if (!MovementSupport.TryGet(ref map, def, b.Pose, out var support) || !support.Allowed ||
                            b.Pose.Position.y != goal.y ||
                            math.distance(b.StartPosition, b.Pose.Position) > def.Combat.MoveSpeed / MatchState.TickRate + .0001f ||
                            math.abs(b.BottomY - support.Height) > .0001f)
                            Assert.Fail($"第 {tick} 刻，车道 {i} 在 {b.Pose.Position} 偏离路线、超速或失去支撑");
                        grid.Relocate(i, b.StartPosition, b.Pose.Position);
                        LandCombatSystem.SetCoastalDomain(ref map, ref b);
                        pair[i] = b;
                        arrived &= math.all(b.Pose.Position == goal);
                        minClearance = math.min(minClearance, support.ClearanceRemaining);
                    }
                    if (math.abs(pair[0].Pose.Position.x - pair[1].Pose.Position.x) > .1f ||
                        new UnitOccupancy(def, pair[0].Pose).Conflicts(new UnitOccupancy(def, pair[1].Pose)))
                        Assert.Fail($"第 {tick} 刻两车未能并排前进");
                    if (!arrived) continue;
                    foreach (var b in pair)
                    {
                        CheckEnds(ref map, def, b.Pose, map.Elevations.PlainsY);
                        Assert.AreEqual(CombatDomain.Land, b.Def.Identity.Domain);
                        Assert.IsFalse(AtlasColossusFactory.IsWading(ref map, def, b.Pose));
                    }
                    TestContext.WriteLine($"两车第 {tick} 刻完整上陆，最小支撑余量 {minClearance:F4} 米。");
                    return;
                }
                Assert.Fail($"未完整上陆，停车位置 {pair[0].Pose.Position}、{pair[1].Pose.Position}");
            }
            finally
            {
                grid.Dispose();
                pair.Dispose();
            }
        }

        static void CheckEnds(ref MapBlueprintBlob map, UnitDefinitionBlob def, UnitPose pose, float elevation)
        {
            Assert.AreEqual(elevation, pose.BottomY(def.Space), .0001f);
            var axis = MovementFootprint.Axis(pose.HeadingRadians);
            foreach (int sign in new[] { -1, 1 })
            {
                float2 end = pose.Position + sign * MovementFootprint.For(def).HalfLength * axis;
                Assert.IsTrue(map.HeightField.TryHeight(end, out float y));
                Assert.AreEqual(elevation, y, .0001f);
            }
        }
    }
}
