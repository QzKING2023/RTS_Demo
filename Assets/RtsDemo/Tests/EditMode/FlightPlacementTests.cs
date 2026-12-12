using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using Unity.Transforms;

namespace RtsDemo.Tests
{
    public class FlightPlacementTests
    {
        static CombatTestWorld Route(ushort id, FlightProfile? flight = null)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, id),
                CombatTestWorld.Seat(4, 15, 1, 201, troops: 0)
            }, 16, 3, (x, z) => x switch
            {
                < 2 => new MapCell(ElevationTier.Seabed),
                2 => new MapCell(ElevationTier.Shallows),
                6 => new MapCell(ElevationTier.Plains, RampDirection.PositiveX),
                7 or 8 or 12 => new MapCell(ElevationTier.Plateau),
                9 => new MapCell(ElevationTier.Plains, RampDirection.NegativeX),
                _ => new MapCell(ElevationTier.Plains)
            }, unit =>
            {
                unit.Weapon.Mode = WeaponMode.None;
                if (unit.UnitId == id) unit.Combat.MoveSpeed = 7.5f;
            }, flight: flight);
            world.Manager.SetComponentData(world.Units[1], new LandOrder { HasGoal = true, GoalCell = new int2(14, 1) });
            return world;
        }

        [TestCase((ushort)105, 4.5f)]
        [TestCase((ushort)121, 9f)]
        public void SpawnAndFirstStepShareTheSameAltitude(ushort id, float expected)
        {
            using var world = Route(id);
            Assert.That(world.Pose(1).Center, Is.EqualTo(new float3(6, expected, 6)));
            world.Step();
            Assert.That(world.Pose(1).Center, Is.EqualTo(new float3(6.25f, expected, 6)));
        }

        [Test]
        public void ChangingOneFlightParameterDoesNotRegradeTheMapOrAffectTheOtherBand()
        {
            var profile = FlightProfile.Default;
            profile.LowOffset = 2;
            Check(profile, 7, 9);
            profile = FlightProfile.Default;
            profile.HighY = 10;
            Check(profile, 6.5f, 10);
            profile = FlightProfile.Default;
            profile.MaxSlope = .25f;
            Check(profile, 7, 9);
            Check(null, 6.5f, 9);

            static void Check(FlightProfile? profile, float low, float high)
            {
                using var world = Route(105, profile);
                using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
                using var catalogs = world.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
                ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
                ref var catalog = ref catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value;
                Assert.That(catalog.TryGetById(105, out var a));
                Assert.That(catalog.TryGetById(121, out var b));
                var point = new float2(46, 6);
                Assert.That(UnitPlacement.At(ref map, a, point).Center.y, Is.EqualTo(low));
                Assert.That(UnitPlacement.At(ref map, b, point).Center.y, Is.EqualTo(high));
                Assert.That(map.Elevations, Is.EqualTo(MapElevations.Default));
            }
        }

        [Test]
        public void InvalidSlopeIsRejectedBeforeTheCatalogCanBeUsed()
        {
            var profile = FlightProfile.Default;
            profile.MaxSlope = float.NaN;
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                Assert.Throws<System.ArgumentException>(() =>
                {
                    using var catalog = UnitCatalogBlob.Create(asset, Unity.Collections.Allocator.Persistent, profile);
                });
            }
            finally { UnitVisualTestWorld.DestroyCatalog(asset); }
        }

        [Test]
        public void InsufficientHighAltitudeStopsAtTheRampAndCannotSkipThePlateau()
        {
            var profile = FlightProfile.Default;
            profile.HighY = 6.25f;
            using var world = Route(121, profile);
            world.Step(82);
            var last = new float3(26.5f, 6.25f, 6);
            Assert.That(world.Pose(1).Center, Is.EqualTo(last));
            world.Step(20);
            Assert.That(world.Pose(1).Center, Is.EqualTo(last));
            using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = world.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            Assert.That(catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.TryGetById(121, out var def));
            var end = new float2(42, 6);
            Assert.That(UnitPlacement.At(ref map, def, end).Allowed);
            Assert.That(UnitPlacement.Sweep(ref map, def, last.xz, end).Reason, Is.EqualTo(PlacementBlock.FlightClearance));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HighFlightPlanAndArrivalAgreeAcrossAPlateau(bool bypass)
        {
            var profile = FlightProfile.Default;
            profile.HighY = 6.25f;
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, 121),
                CombatTestWorld.Seat(4, 8, 1, troops: 0)
            }, 9, 5, (x, z) => new MapCell(x == 4 && (!bypass || z != 4)
                ? ElevationTier.Plateau : ElevationTier.Plains), unit =>
            {
                unit.Weapon = default;
                unit.Combat.MoveSpeed = unit.UnitId == 121 ? 30 : 0;
            }, flight: profile);
            var goal = new int2(7, 1);
            world.EnableAi(42, 0);
            world.Ai.Registry.Register(new StrategicIntelTests.PlanOverride(Faction.Atlas, new AtlasFactionDoctrine(),
                plan => plan.ObjectiveCell = goal));
            world.Ai.Update();
            var order = world.Manager.GetComponentData<LandOrder>(world.Units[1]);
            Assert.That(world.Catalog.TryGetById(121, out var def));
            var report = MapReachability.Check(ref world.Map, def, world.Pose(1).Position, goal);
            Assert.That(report.Reachable, Is.EqualTo(bypass));
            var expected = bypass ? goal : new int2(3, 1);
            Assert.That(order.GoalCell, Is.EqualTo(expected));
            world.Step(60);
            Assert.That(world.Pose(1).Position, Is.EqualTo(((float2)expected + .5f) * 4));
        }

        [Test]
        public void IdentifiedChassisTracksBothBandsWithoutChangingTheRoute()
        {
            using var visuals = new UnitVisualTestWorld();
            foreach (ushort id in new ushort[] { 105, 121 })
            {
                using var bare = Route(id);
                using var shown = Route(id);
                var manager = shown.Manager;
                using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
                Assert.That(catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.TryGetById(id, out var def));
                var unit = shown.Units[1];
                UnitPresentationSpawner.Attach(manager, unit, def, visuals.MeshLibrary, 0);
                var layers = manager.GetComponentData<UnitLayerLinks>(unit);
                var system = manager.World.CreateSystem(typeof(UnitVisualSystem));
                for (int tick = 0; tick <= 208; tick++)
                {
                    if (tick > 0)
                    {
                        bare.Step();
                        shown.Step();
                    }
                    if (tick == 80) manager.SetComponentData(unit, new UnitVisualState { VisualScale = 2 });
                    system.Update(manager.World.Unmanaged);
                    var displayed = manager.GetComponentData<LocalToWorld>(layers.ChassisEntity).Position;
                    Assert.That(displayed.y, Is.EqualTo(bare.Pose(1).Elevation + .06f).Within(1e-5f), $"Tick {tick}");
                    Assert.That(shown.Pose(1).Center, Is.EqualTo(bare.Pose(1).Center), $"Tick {tick}");
                }
            }
        }

        [Test]
        public void ExtraClearanceStopsTheLeadingEdgeAtTheCliffWithoutChangingBand()
        {
            using var world = Route(105);
            using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = world.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            Assert.That(catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.TryGetById(105, out var def));
            def.Space.ClearanceBelow = 1.1f;
            var start = new float2(47, 6);
            var end = new float2(47.75f, 6);
            Assert.That(UnitPlacement.At(ref map, def, start).Allowed);
            var blocked = UnitPlacement.Sweep(ref map, def, start, end);
            Assert.That(blocked.Reason, Is.EqualTo(PlacementBlock.FlightClearance));
            Assert.That(blocked.BlockedAt.x, Is.EqualTo(48).Within(.001));
            Assert.That(blocked.Space.Band, Is.EqualTo(HeightBand.LowAir));
        }

        [TestCase((ushort)105, HeightBand.LowAir)]
        [TestCase((ushort)121, HeightBand.HighAir)]
        public void SameRouteAcrossCoastRampAndCliffStaysInBand(ushort id, HeightBand band)
        {
            using var world = Route(id);
            using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = world.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            Assert.That(catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.TryGetById(id, out var def));
            float previous = world.Pose(1).Elevation, maxStep = 0, minGap = float.PositiveInfinity;
            var trace = new System.Text.StringBuilder("tick,x,y,step,gap\n");
            for (int tick = 0; tick <= 208; tick++)
            {
                if (tick > 0) world.Step();
                var pose = world.Pose(1);
                var site = UnitPlacement.At(ref map, def, pose.Position);
                Assert.That(pose.Position, Is.EqualTo(new float2(6 + tick * .25f, 6)), $"Tick {tick}");
                Assert.That(site.Space.Band, Is.EqualTo(band));
                Assert.That(site.Center, Is.EqualTo(pose.Center));
                float step = math.abs(previous - pose.Elevation);
                maxStep = math.max(maxStep, step);
                minGap = math.min(minGap, site.AvailableBelow);
                trace.AppendLine(System.FormattableString.Invariant($"{tick},{pose.Position.x},{pose.Elevation},{step},{site.AvailableBelow:F3}"));
                if (band == HeightBand.HighAir) Assert.That(pose.Elevation, Is.EqualTo(9));
                else
                {
                    Assert.That(step, Is.LessThanOrEqualTo(.125f), $"Tick {tick}");
                    if (tick is 32 or 72 or 144 or 208) Assert.That(pose.Elevation, Is.EqualTo(5.5f));
                    if (tick is 80 or 128 or 160 or 192) Assert.That(pose.Elevation, Is.EqualTo(6.5f));
                    if (tick is 100 or 176) Assert.That(pose.Elevation, Is.EqualTo(7.5f));
                }
                previous = pose.Elevation;
            }
            Assert.That(minGap, Is.EqualTo(band == HeightBand.LowAir ? .9f : 2.7f).Within(1e-5));
            Assert.That(minGap, Is.GreaterThanOrEqualTo(def.Space.ClearanceBelow));
            TestContext.WriteLine($"{id} max step {maxStep}, min gap {minGap}");
            System.IO.File.WriteAllText($"Logs/flight-{id}.csv", trace.ToString());
        }
    }
}
