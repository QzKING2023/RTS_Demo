using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class DivePlacementTests
    {
        private static UnitDefinitionBlob Diver(HeightBand band) => new()
        {
            Identity = new UnitIdentity { Domain = CombatDomain.Submerged },
            ChassisRadius = .5f,
            Space = new UnitSpace { Band = band, BodyHeight = .5f, ClearanceAbove = .125f }
        };

        private static BlobAssetReference<MapBlueprintBlob> Channel(float shallowsY,
            int width, int height, Func<int, int, MapCell> terrain)
        {
            var cells = new MapCell[width * height];
            for (int i = 0; i < cells.Length; i++) cells[i] = terrain(i % width, i / width);
            return MapBlueprintBlob.Create(new MapBlueprint(new int2(width, height), 4,
                new MapElevations(0, shallowsY, 3, 4, 6), MapSymmetry.MirrorX, cells, Array.Empty<int2>()),
                Allocator.Persistent);
        }

        [TestCase(HeightBand.Shallow, .875f, 2.5f)]
        [TestCase(HeightBand.Deep, 2.25f, 1.25f)]
        public void BandDepthIncludesEqualityEvenWhenTheBodyFitsShallowerWater(
            HeightBand band, float depth, float center)
        {
            var def = Diver(band);
            foreach (float change in new[] { .01f, 0, -.01f })
            {
                using var blob = Channel(3 - depth - change, 1, 1, (_, _) => new MapCell(ElevationTier.Shallows));
                var site = UnitPlacement.At(ref blob.Value, def, new float2(2));
                Assert.That(site.Center.y, Is.EqualTo(center));
                Assert.That(site.Space.Band, Is.EqualTo(band));
                Assert.That(site.AvailableBelow, Is.GreaterThan(0));
                Assert.That(site.Allowed, Is.EqualTo(change >= 0));
                if (change < 0) Assert.That(site.Reason, Is.EqualTo(PlacementBlock.DiveDepth));
            }
        }

        [TestCase(.5f, .25f, .25f, PlacementBlock.None)]
        [TestCase(.5f, .251f, .25f, PlacementBlock.DiveSurface)]
        [TestCase(.5f, .125f, .251f, PlacementBlock.DiveBed)]
        [TestCase(.502f, .125f, .25f, PlacementBlock.DiveBed)]
        [TestCase(.498f, .125f, .25f, PlacementBlock.None)]
        [TestCase(.5f, .125f, .249f, PlacementBlock.None)]
        [TestCase(.5f, .249f, .25f, PlacementBlock.None)]
        public void BothGapsMustFitOverAnInteriorShoal(float height, float above, float below, PlacementBlock reason)
        {
            using var blob = Channel(2, 5, 1, (x, _) => x switch
            {
                1 => new MapCell(ElevationTier.Seabed, RampDirection.PositiveX),
                2 => new MapCell(ElevationTier.Shallows),
                3 => new MapCell(ElevationTier.Seabed, RampDirection.NegativeX),
                _ => new MapCell(ElevationTier.Seabed)
            });
            var def = Diver(HeightBand.Shallow);
            def.Space.BodyHeight = height;
            def.Space.ClearanceAbove = above;
            def.Space.ClearanceBelow = below;
            var start = new float2(2);
            var end = new float2(18, 2);
            foreach (var point in new[] { start, end })
                Assert.That(UnitPlacement.At(ref blob.Value, def, point).Allowed, Is.EqualTo(reason != PlacementBlock.DiveSurface));
            var site = UnitPlacement.Sweep(ref blob.Value, def, start, end);
            Assert.That(site.Reason, Is.EqualTo(reason));
            Assert.That(site.AvailableBelow, Is.EqualTo(.5f - height * .5f).Within(1e-6));
            if (reason == PlacementBlock.DiveBed)
                Assert.That(site.BlockedAt.x, Is.EqualTo(7.498f).Within(1e-5));
            if (reason == PlacementBlock.DiveSurface)
                Assert.That(site.BlockedAt, Is.EqualTo(start));
        }

        [TestCase(HeightBand.Shallow, false, 2.5f)]
        [TestCase(HeightBand.Deep, false, 1.25f)]
        [TestCase(HeightBand.Shallow, true, 2.5f)]
        [TestCase(HeightBand.Deep, true, 1.25f)]
        public void DirectChannelKeepsTheSpawnBandAndRejectsTheFirstUnsafeStep(
            HeightBand band, bool shoal, float elevation)
        {
            var def = Diver(band);
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 0, 101, 104),
                CombatTestWorld.Seat(4, 6, 0, troops: 0)
            }, 7, 1, (x, _) => x switch
            {
                0 or 6 => new MapCell(ElevationTier.Plains),
                2 when shoal => new MapCell(ElevationTier.Seabed, RampDirection.PositiveX),
                3 when shoal => new MapCell(ElevationTier.Shallows),
                4 when shoal => new MapCell(ElevationTier.Seabed, RampDirection.NegativeX),
                _ => new MapCell(ElevationTier.Seabed)
            }, unit =>
            {
                unit.Weapon.Mode = WeaponMode.None;
                unit.Combat.MoveSpeed = unit.UnitId == 104 ? 30 : 0;
                if (unit.UnitId != 104) return;
                unit.Space = def.Space;
                unit.Chassis.ChassisRadius = def.ChassisRadius;
            });
            using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            var start = new float2(6, 2);
            var end = new float2(22, 2);
            Assert.That(world.Pose(1).Center, Is.EqualTo(new float3(6, elevation, 2)));
            Assert.That(UnitPlacement.At(ref map, def, end).Allowed);
            bool blocked = band == HeightBand.Deep && shoal;
            var path = UnitPlacement.Sweep(ref map, def, start, end);
            Assert.That(path.Allowed, Is.EqualTo(!blocked));
            if (blocked)
            {
                Assert.That(path.BlockedAt, Is.EqualTo(new float2(9, 2)));
                Assert.That(UnitPlacement.Sweep(ref map, def, end, start).BlockedAt, Is.EqualTo(new float2(19, 2)));
            }
            world.Manager.SetComponentData(world.Units[1], new LandOrder
            {
                HasGoal = true, GoalCell = new int2(5, 0), HasDestination = true, Destination = end
            });
            for (int tick = 1; tick <= 16; tick++)
            {
                var segment = UnitPlacement.Sweep(ref map, def, new float2(5 + tick, 2), new float2(6 + tick, 2));
                if (blocked && tick == 4)
                {
                    Assert.That(segment.Reason, Is.EqualTo(PlacementBlock.DiveDepth));
                    Assert.That(segment.BlockedAt, Is.EqualTo(new float2(9, 2)));
                    Assert.That(segment.AvailableBelow, Is.EqualTo(-.25f));
                }
                if (!blocked || tick <= 3) Assert.That(segment.Allowed, $"Tick {tick}");
                world.Step();
                var pose = world.Pose(1);
                Assert.That(pose.Elevation, Is.EqualTo(elevation), $"Tick {tick}");
                if (blocked) Assert.That(pose.Position.x, Is.LessThanOrEqualTo(9), $"Tick {tick}");
                else Assert.That(pose.Position, Is.EqualTo(new float2(6 + tick, 2)), $"Tick {tick}");
            }
        }

        [Test]
        public void DiskEdgeTouchesTheSlopeBesideTheRouteOnlyWithinItsActualRadius()
        {
            using var blob = Channel(2, 3, 3, (x, z) => x == 1 && z == 1
                ? new MapCell(ElevationTier.Seabed, RampDirection.PositiveZ)
                : new MapCell(ElevationTier.Seabed));
            var def = Diver(HeightBand.Deep);
            // At x=3.6 the radius .5 reaches .3 into +Z at the ramp's side, to z=5.6.
            var site = UnitPlacement.At(ref blob.Value, def, new float2(3.6f, 5.3f));
            Assert.That(site.TerrainY, Is.Zero);
            Assert.That(site.Reason, Is.EqualTo(PlacementBlock.DiveDepth));
            Assert.That(site.AvailableBelow, Is.EqualTo(.2f).Within(1e-5));
            Assert.That(UnitPlacement.At(ref blob.Value, def, new float2(3.6f, 5.1f)).Allowed);
            Assert.That(UnitPlacement.At(ref blob.Value, def, new float2(3.5f, 6)).Allowed, Is.False);
            Assert.That(UnitPlacement.At(ref blob.Value, def, new float2(3.49f, 6)).Allowed);
        }

        [TestCase(7.25f, true)]
        [TestCase(7.30f, false)]
        public void DiagonalCornerContactDependsOnPerpendicularDistance(float intercept, bool allowed)
        {
            using var blob = Channel(2, 3, 3, (x, z) =>
                new MapCell(x == 1 && z == 1 ? ElevationTier.Shallows : ElevationTier.Seabed));
            var def = Diver(HeightBand.Deep);
            // x+z=intercept passes (4,4) at distance (8-intercept)/sqrt(2).
            var a = new float2(1, intercept - 1);
            var b = a.yx;
            Assert.That(UnitPlacement.At(ref blob.Value, def, a).Allowed);
            Assert.That(UnitPlacement.At(ref blob.Value, def, b).Allowed);
            Assert.That(UnitPlacement.Sweep(ref blob.Value, def, a, b).Allowed, Is.EqualTo(allowed));
            Assert.That(UnitPlacement.Sweep(ref blob.Value, def, b, a).Allowed, Is.EqualTo(allowed));
        }

        [Test]
        public void DiagonalSideReachesHighestPointPartwayAlongTheRampEdge()
        {
            using var blob = Channel(2, 3, 3, (x, z) => x == 1 && z == 1
                ? new MapCell(ElevationTier.Seabed, RampDirection.PositiveX)
                : new MapCell(ElevationTier.Seabed));
            var def = Diver(HeightBand.Shallow);
            // The outer tangent to x+z=11 meets z=4 at x=7.707107. Bed Y there is 1.853553.
            var a = new float2(1, 10);
            def.Space.ClearanceBelow = .39f;
            var site = UnitPlacement.Sweep(ref blob.Value, def, a, a.yx);
            Assert.That(site.AvailableBelow, Is.EqualTo(.396447f).Within(1e-5));
            Assert.That(site.Allowed);
            def.Space.ClearanceBelow = .4f;
            Assert.That(UnitPlacement.Sweep(ref blob.Value, def, a, a.yx).Reason, Is.EqualTo(PlacementBlock.DiveBed));
        }
    }
}
