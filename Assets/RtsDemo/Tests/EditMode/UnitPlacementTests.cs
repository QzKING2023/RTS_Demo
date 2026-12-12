using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Transforms;

namespace RtsDemo.Tests
{
    public class UnitPlacementTests
    {
        [Test]
        public void SpawnCommitsBodyCenterIndependentOfFootprint()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 2, 3, troops: 0),
                CombatTestWorld.Seat(4, 12, 3, troops: 0)
            }, configure: unit =>
            {
                if (unit.UnitId != 101) return;
                unit.Space.BodyHeight = 1.5f;
                unit.Chassis.ChassisRadius = .4f;
            });
            Assert.That(world.Pose(0).Elevation, Is.EqualTo(4.75f));
        }

        [Test]
        public void CommittedCenterFollowsTheRampOnEveryTick()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 1, 0, troops: 0),
                CombatTestWorld.Seat(4, 7, 0, 201, troops: 0)
            }, 8, 1, (x, z) => x == 3 ? new MapCell(ElevationTier.Plains, RampDirection.PositiveX) :
                new MapCell(x < 3 ? ElevationTier.Plains : ElevationTier.Plateau), unit =>
            {
                unit.Weapon.Mode = WeaponMode.None;
                if (unit.UnitId != 101) return;
                unit.Space.BodyHeight = 1.5f;
                unit.Chassis.ChassisRadius = .4f;
                unit.Combat.MoveSpeed = 30;
            });
            world.Manager.SetComponentData(world.Units[0], new LandOrder { HasGoal = true, GoalCell = new int2(5, 0) });
            using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = world.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            Assert.That(catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.TryGetById(101, out var def));
            for (int tick = 1; tick <= 12; tick++)
            {
                world.Step();
                var pose = world.Pose(0);
                float ground = 4 + .5f * math.clamp(tick - 6, 0, 4);
                var site = UnitPlacement.At(ref map, def, pose.Position);
                Assert.That(site.Allowed, Is.True);
                Assert.That(site.Radius, Is.EqualTo(.4f));
                Assert.That(site.TerrainY, Is.EqualTo(ground));
                Assert.That(site.Center, Is.EqualTo(pose.Center));
                Assert.That(site.BottomY, Is.EqualTo(ground));
                Assert.That(site.TopY, Is.EqualTo(ground + 1.5f));
                Assert.That(pose.Center, Is.EqualTo(new float3(6 + tick, ground + .75f, 2)), $"Tick {tick}");
            }
        }

        [Test]
        public void SpectatorCameraAndScaleOnlyMovePresentationLayers()
        {
            using var game = new SpectatorEntryFixture(MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42));
            using var visuals = new UnitVisualTestWorld();
            var manager = game.Manager;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            using var roots = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose));
            using var entities = roots.ToEntityArray(Allocator.Temp);
            var unit = entities[0];
            var def = catalog.Value.GetByIndex(manager.GetComponentData<UnitIdentity>(unit).CatalogIndex);
            game.Step();
            var digest = TickDigest.Capture(manager, game.Match);
            var pose = manager.GetComponentData<UnitPose>(unit);
            var site = UnitPlacement.At(ref map, def, pose.Position);
            Assert.That(site.Center, Is.EqualTo(pose.Center));
            UnitPresentationSpawner.Attach(manager, unit, def, visuals.MeshLibrary, -1);
            var layers = manager.GetComponentData<UnitLayerLinks>(unit);
            var camera = manager.CreateEntity(typeof(StrategicZoomSingleton));
            var system = manager.World.CreateSystem(typeof(UnitVisualSystem));
            float3 firstIcon = default;
            for (int scale = 1; scale <= 2; scale++)
            {
                manager.SetComponentData(camera, new StrategicZoomSingleton
                {
                    World25DAlpha = 1, TacticalIconAlpha = 1, IconWorldScale = 1,
                    CameraRight = new float3(1,0,0),
                    CameraForward = scale == 1 ? new float3(0,-1,0) : new float3(0,0,1),
                    CameraUp = scale == 1 ? new float3(0,0,1) : new float3(0,1,0)
                });
                manager.SetComponentData(unit, new UnitVisualState { VisualScale = scale });
                system.Update(manager.World.Unmanaged);
                var body = manager.GetComponentData<LocalTransform>(layers.ChassisEntity);
                var shadow = manager.GetComponentData<LocalTransform>(layers.ShadowEntity);
                var icon = manager.GetComponentData<LocalTransform>(layers.IconEntity);
                Assert.That(body.Position.y, Is.EqualTo(site.Center.y + .06f).Within(1e-5f));
                Assert.That(shadow.Position.y, Is.EqualTo(site.BottomY + .025f).Within(1e-5f));
                if (scale == 1) firstIcon = icon.Position;
                else Assert.That(icon.Position, Is.Not.EqualTo(firstIcon));
                Assert.That(TickDigest.FirstDifference(new[] {digest}, new[] {TickDigest.Capture(manager, game.Match)}), Is.Null);
            }
        }

        [Test]
        public void ShorelineDistinguishesTheFootprintFromTheCenterCell()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 1, 2, troops: 0),
                CombatTestWorld.Seat(4, 12, 2, troops: 0)
            }, terrain: (x, z) => new MapCell(x < 4 || x > 9 ? ElevationTier.Plains : ElevationTier.Seabed));
            using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = world.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            var edge = new float2(15.75f, 10);
            Assert.That(catalog.Value.TryGetById(101, out var land));
            var blocked = UnitPlacement.At(ref map, land, edge);
            Assert.That(blocked.Reason, Is.EqualTo(PlacementBlock.Terrain));
            Assert.That(blocked.BlockedAt.x, Is.InRange(16f, 17.05f));
            Assert.That(blocked.BlockedAt.y, Is.EqualTo(10));
            Assert.That(UnitPlacement.At(ref map, land, new float2(14, 10)).Allowed);
            Assert.That(DomainMovement.SharesMovementPlane(CombatDomain.Land, CombatDomain.SeaSurface));
            foreach (ushort id in new ushort[] { 202, 301, 108 })
            {
                Assert.That(catalog.Value.TryGetById(id, out var special));
                Assert.That(UnitPlacement.At(ref map, special, edge).Allowed, $"Unit {id}");
                var afloat = UnitPlacement.At(ref map, special, new float2(16.25f, 10));
                Assert.That(afloat.Allowed);
                Assert.That(afloat.BottomY, Is.EqualTo(3f).Within(1e-5));
            }
            Assert.That(catalog.Value.TryGetById(103, out var ship));
            Assert.That(UnitPlacement.At(ref map, ship, new float2(16.25f, 10)).Allowed, Is.False);
            Assert.That(UnitPlacement.At(ref map, ship, new float2(18, 10)).BottomY, Is.EqualTo(3f).Within(1e-5));
        }

        [Test]
        public void AirAndDiveBoundsUseCommittedCentersOverTheSameDeepWater()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 5, 3, 101, 104, 105),
                CombatTestWorld.Seat(4, 12, 3, troops: 0)
            }, terrain: (x, z) => new MapCell(x <= 1 || x > 9 ? ElevationTier.Plains : ElevationTier.Seabed));
            using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = world.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            var point = new float2(22, 14);
            for (int i = 1; i <= 2; i++)
            {
                Assert.That(catalog.Value.TryGetById((ushort)(103 + i), out var def));
                var pose = world.Pose(i);
                Assert.That(pose.Position, Is.EqualTo(point));
                var site = UnitPlacement.At(ref map, def, point);
                Assert.That(site.Allowed);
                Assert.That(site.Center, Is.EqualTo(pose.Center));
                Assert.That(site.TopY - site.BottomY, Is.EqualTo(def.Space.BodyHeight).Within(1e-5));
                Assert.That(site.AvailableBelow, Is.EqualTo(site.BottomY - (i == 1 ? 0 : 3)).Within(1e-5));
                if (i == 1) Assert.That(site.AvailableAbove, Is.EqualTo(3 - site.TopY).Within(1e-5));
                else Assert.That(site.AvailableAbove, Is.EqualTo(float.PositiveInfinity));
            }
        }

        [TestCase(5.5f, true)]
        [TestCase(5.51f, false)]
        public void VerticalContactIncludesTheBodyTopIndependentlyOfRadius(float y, bool touches)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 2, 3, troops: 0),
                CombatTestWorld.Seat(4, 12, 3, troops: 0)
            }, configure: unit =>
            {
                unit.Weapon.Mode = WeaponMode.None;
                unit.Combat.MoveSpeed = 0;
                unit.Space.BodyHeight = 1.5f;
                unit.Chassis.ChassisRadius = .4f;
            });
            var target = world.Units[1];
            var hp = world.Manager.GetComponentData<Health>(target).Current;
            world.Manager.GetBuffer<Projectile>(world.Match).Add(new Projectile
            {
                Team = 0, ShotId = 1, LaunchTick = 1, Origin = new float3(50, y, 14), Lifetime = 1, Damage = 7
            });
            world.Step();
            Assert.That(world.Manager.GetComponentData<Health>(target).Current, Is.EqualTo(touches ? hp - 7 : hp));
        }
    }
}
