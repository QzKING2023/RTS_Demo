using System;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class ContinuousDiveTests
    {
        static MapBlueprint Channel(float depth = 6, bool bypass = false, bool ramp = false, bool bake = true)
        {
            var cells = new MapCell[16 * 8];
            for (int i = 0; i < cells.Length; i++)
            {
                int x = i % 16, z = i / 16;
                int edge = math.min(x, 15 - x);
                cells[i] = edge < 3 ? new MapCell(ElevationTier.Plains) :
                    ramp && edge == 6 ? new MapCell(ElevationTier.Shallows,
                        x == 6 ? RampDirection.PositiveX : RampDirection.NegativeX) :
                    ramp && edge == 7 ? new MapCell(ElevationTier.Plains) :
                    edge == 7 && (!bypass || z < 5) ? new MapCell(ElevationTier.Shallows) :
                    new MapCell(ElevationTier.Seabed);
            }
            return new MapBlueprint(new int2(16, 8), 4, new MapElevations(-11, 3 - depth, 3, 4, 6),
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: bake);
        }

        internal static CombatTestWorld World(float depth = 6, bool bypass = false, ushort id = 120,
            bool armedBoat = false)
        {
            var world = new CombatTestWorld(Channel(depth, bypass), new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, id), CombatTestWorld.Funded(4, 14, 3, 175, 114)
            } }, unit =>
            {
                if (!armedBoat || unit.UnitId != id) unit.Weapon.Mode = WeaponMode.None;
                if (unit.UnitId == 114) unit.Combat.RadarRange = unit.Combat.OpticalRange = 16;
            });
            world.Place(world.Units[1], 18, 14);
            world.Place(world.Units[3], 46, 26);
            return world;
        }

        [Test]
        public void BothDigestReadersPreserveLegacyPoseOrderAndHashSurfacingOnlyOnNewMaps()
        {
            int column = Array.IndexOf(TickDigest.CsvHeader.Split(','), "Movement");
            foreach (bool continuous in new[] { false, true })
            {
                using var world = new CombatTestWorld(Channel(bake: continuous), new MatchSetup { Seats = new[]
                {
                    CombatTestWorld.Funded(0, 1, 3, 175), CombatTestWorld.Funded(4, 14, 3, 175)
                } });
                var manager = world.Manager;
                var history = new TickDigest.BattleHistory();
                foreach (var entity in world.Units) manager.RemoveComponent<LandOrder>(entity);
                string Snapshot()
                {
                    string row = TickDigest.Capture(manager, world.Match).CsvRow();
                    Assert.AreEqual(row, TickDigest.Capture(manager, world.Match, history).CsvRow());
                    return row.Split(',')[column];
                }
                string first = Snapshot();
                if (!continuous)
                {
                    ulong hash = 14695981039346656037UL;
                    void Mix(ulong value) => hash = unchecked((hash ^ value) * 1099511628211UL);
                    void Float(float value) => Mix(unchecked((ulong)BitConverter.SingleToInt32Bits(value)));
                    for (int i = 0; i < world.Units.Length; i++)
                    {
                        var current = world.Pose(i);
                        Mix(manager.GetComponentData<SimId>(world.Units[i]).Value);
                        Mix(1);
                        Float(current.Position.x);
                        Float(current.Position.y);
                        Float(current.Elevation);
                        Float(current.HeadingRadians);
                        Mix(0);
                        Mix(0);
                        Mix(0);
                    }
                    Assert.AreEqual(hash.ToString("X16"), first);
                }
                var pose = world.Pose(0);
                pose.Surfaced = true;
                manager.SetComponentData(world.Units[0], pose);
                Assert.AreEqual(continuous, first != Snapshot());
            }
        }

        internal static CombatTestWorld Strait(bool basin, bool armedBoat = false)
        {
            var cells = new MapCell[15 * 12];
            for (int i = 0; i < cells.Length; i++)
            {
                int x = i % 15, z = i / 15;
                bool water = x == 7 || basin && z >= 7 && math.abs(x - 7) <= 2;
                cells[i] = new MapCell(water ? ElevationTier.Seabed : ElevationTier.Plains);
            }
            var map = new MapBlueprint(new int2(15, 12), 4, MapElevations.Default,
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: true);
            var world = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 1, 5, 175, 120), CombatTestWorld.Funded(4, 13, 5, 175)
            } }, unit => { if (!armedBoat || unit.UnitId != 120) unit.Weapon.Mode = WeaponMode.None; });
            world.Place(world.Units[1], 30, 22);
            return world;
        }

        [Test]
        public void FourMetreStraitRejectsBothReverseOrdersAndKeepsThePreviousGoal()
        {
            using var world = Strait(false);
            var boat = world.Units[1];
            bool Move(float z) => DiveOrders.TryMove(world.Manager, world.Match, boat, 0, new float2(30, z));
            Assert.AreEqual(0, world.Pose(1).HeadingRadians);
            Assert.IsTrue(Move(26));
            foreach (float z in new[] { 18f, 10f })
            {
                Assert.IsFalse(Move(z));
                Assert.AreEqual(new float2(30, 26), world.Manager.GetComponentData<LandOrder>(boat).Destination);
            }
        }

        [Test]
        public void BasinAllowsSameCellAndNeighbourDetoursBeforeTurningBack()
        {
            using var world = Strait(true);
            foreach (float z in new[] { 21f, 18f })
                Assert.IsTrue(DiveOrders.TryMove(world.Manager, world.Match, world.Units[1], 0, new float2(30, z)));
            world.Step(5);
            Assert.Greater(world.Pose(1).Position.y, 22);
        }

        [Test]
        public void ActiveStrategicWorkPreventsChangingDepth()
        {
            using var world = World();
            var boat = world.Units[1];
            foreach (bool refit in new[] { true, false })
            {
                var work = new AtlasSubmarineStrategicState { Refitting = refit, ProducingMissile = !refit };
                world.Manager.SetComponentData(boat, work);
                Assert.IsFalse(DiveOrders.TryChange(world.Manager, boat, 0, DiveAction.Surface));
                Assert.IsFalse(world.Pose(1).Surfaced);
                work.RefitPaused = work.ProductionPaused = true;
                world.Manager.SetComponentData(boat, work);
                Assert.IsTrue(DiveOrders.TryChange(world.Manager, boat, 0, DiveAction.Surface));
                Assert.IsTrue(DiveOrders.TryChange(world.Manager, boat, 0, DiveAction.Dive));
            }
        }

        [Test]
        public void FactoryDoesNotAssignAnIsolatedRally()
        {
            using var world = World(.875f);
            var boat = world.Units[1];
            var rally = new float2(46, 14);
            world.Manager.AddComponentData(boat, new FactoryEgress { ProducerId = 1, Rally = rally });
            world.Step();
            Assert.IsFalse(world.Manager.HasComponent<FactoryEgress>(boat));
            var order = world.Manager.GetComponentData<LandOrder>(boat);
            Assert.AreNotEqual(rally, order.Destination);
            Assert.IsFalse(world.Pose(1).Surfaced);
        }

        sealed class InspectBoat : IFactionDoctrine
        {
            public Faction Faction => Faction.Atlas;
            public UnitDefinitionBlob Observed;
            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                foreach (var ally in context.Allies)
                    if (ally.Definition.Identity.UnitId == 120) Observed = ally.Definition;
            }
        }

        [Test]
        public void StrategicObservationRestoresBothSurfacePermissions()
        {
            using var world = World();
            var observer = new InspectBoat();
            world.Ai.Registry.Register(observer);
            world.EnableAi(8, 0);
            Assert.IsTrue(DiveOrders.TryChange(world.Manager, world.Units[1], 0, DiveAction.Surface));
            world.Ai.Update();
            Assert.AreEqual(CombatDomain.SeaSurface, observer.Observed.Identity.Domain);
            Assert.AreEqual(HeightBand.SeaSurface, observer.Observed.Space.Band);
        }

        [Test]
        public void CatalogBoatsFitSixMetresAndKeepTheirOpticalBands()
        {
            using var world = World();
            using var legacy = MapBlueprintBlob.Create(Channel(bake: false), Allocator.Persistent);
            using var canal = MapBlueprintBlob.Create(
                CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint(), Allocator.Persistent);
            var observer = new UnitDefinitionBlob { Identity = new UnitIdentity { Domain = CombatDomain.SeaSurface } };
            observer.Combat.OpticalRange = 16;
            var sight = new IntelQuery.SurfaceSight(observer, default, false, false);
            foreach (ushort id in new ushort[] { 104, 120 })
            {
                Assert.IsTrue(world.Catalog.TryGetById(id, out var def));
                bool deep = id == 120;
                Assert.AreEqual(!deep, UnitPlacement.At(ref legacy.Value, def, new float2(32, 14)).Allowed);
                bool found = false;
                for (int i = 0; i < canal.Value.Cells.Length; i++)
                {
                    var macro = canal.Value.HeightField.Macros[i];
                    if (!macro.IsFlat || macro.MaxY != canal.Value.WaterY - 6) continue;
                    int width = canal.Value.Size.x;
                    var center = new float2(i % width, i / width) * 4 + 2;
                    var site = UnitPlacement.At(ref canal.Value, def, center);
                    if (!site.Allowed || math.abs(site.BottomY - site.AvailableBelow - macro.MaxY) > .001f) continue;
                    Assert.AreEqual(deep ? -2.4f : .5f, site.Center.y, .0001f);
                    Assert.AreEqual(def.Space.Band, site.Space.Band);
                    Assert.AreEqual(deep ? 0f : 8f, sight.RangeFor(def.Identity.Domain, site.Space.Band));
                    found = true;
                    break;
                }
                Assert.IsTrue(found, def.DisplayName.ToString());
            }
        }

        [Test]
        public void BowStopsAtFirstInsufficientContourInEitherDirection()
        {
            using var world = World();
            using var blob = MapBlueprintBlob.Create(Channel(ramp: true), Allocator.Persistent);
            Assert.IsTrue(world.Catalog.TryGetById(120, out var def));
            foreach (bool east in new[] { true, false })
            {
                var start = new float2(east ? 18 : 46, 14);
                var end = new float2(64 - start.x, 14);
                var site = UnitPlacement.Sweep(ref blob.Value, def, start, end);
                Assert.AreEqual(PlacementBlock.DiveDepth, site.Reason);
                // 坡脚 X=24，坡面每米升高 1.75 米。核潜艇按较长的舰尾向外取整至 3.5 米。
                float contact = 24 + (6 - 1.1f) / 1.75f - 3.5f;
                Assert.AreEqual(east ? contact : 64 - contact, site.BlockedAt.x, .001f);
            }
            var pose = new UnitPose { Position = new float2(25, 14) };
            Assert.IsTrue(DomainMovement.Sweep(ref blob.Value, def, pose, pose.Position, 0).Allowed);
            Assert.IsFalse(DomainMovement.Sweep(ref blob.Value, def, pose, pose.Position, math.PI).Allowed);
        }

        [Test]
        public void CruiseDepthReturnsAfterCrossingTheShoal()
        {
            using var world = World();
            Assert.IsTrue(world.Catalog.TryGetById(120, out var def));
            var start = new float2(18, 14);
            var previous = UnitPlacement.At(ref world.Map, def, start);
            for (int i = 1; i <= 56; i++)
            {
                var next = UnitPlacement.Sweep(ref world.Map, def, start, start + new float2(i * .25f, 0));
                Assert.IsTrue(next.Allowed);
                Assert.That(next.Center.y - previous.Center.y, Is.InRange(-.0001f, 1.001f));
                Assert.GreaterOrEqual(next.AvailableBelow, def.Space.ClearanceBelow - .0001f);
                previous = next;
            }
            Assert.AreEqual(-2.4f, previous.Center.y, .0001f);
            var end = UnitPlacement.Sweep(ref world.Map, def, start, new float2(46, 14));
            Assert.IsTrue(end.Allowed);
            Assert.AreEqual(-6, end.Center.y, .0001f);
        }

        [Test]
        public void ClosedChannelRejectsOrderUntilExplicitSurface()
        {
            using var world = World(.875f);
            var boat = world.Units[1];
            bool Move(float x) => DiveOrders.TryMove(world.Manager, world.Match, boat, 0, new float2(x, 14));
            Assert.IsTrue(Move(22));
            Assert.IsFalse(Move(46));
            Assert.AreEqual(new float2(22, 14), world.Manager.GetComponentData<LandOrder>(boat).Destination);
            Assert.IsFalse(world.Pose(1).Surfaced);
            Assert.IsFalse(DiveOrders.TryChange(world.Manager, boat, 4, DiveAction.Surface));
            Assert.IsTrue(DiveOrders.TryChange(world.Manager, boat, 0, DiveAction.Surface));
            Assert.IsTrue(Move(46));
            world.Place(boat, 32, 14);
            var pose = world.Pose(1);
            pose.Elevation = world.Map.WaterY;
            world.Manager.SetComponentData(boat, pose);
            Assert.IsFalse(DiveOrders.TryChange(world.Manager, boat, 0, DiveAction.Dive));
            Assert.IsTrue(world.Pose(1).Surfaced);
            Assert.IsTrue(world.Manager.GetComponentData<LandOrder>(boat).HasGoal);
        }

        [Test]
        public void SubmergedRouteUsesOpenBypass()
        {
            using var world = World(.875f, true);
            var boat = world.Units[1];
            Assert.IsTrue(world.Catalog.TryGetById(120, out var def));
            world.Place(boat, 26, 14);
            var goal = new float2(46, 14);
            Assert.IsFalse(UnitPlacement.Sweep(ref world.Map, def, world.Pose(1).Position, goal).Allowed);
            Assert.IsTrue(DiveOrders.TryMove(world.Manager, world.Match, boat, 0, goal));
            world.Step(15);
            Assert.Greater(world.Pose(1).Position.y, 14);
            Assert.IsFalse(world.Pose(1).Surfaced);
        }

        [Test]
        public void SurfaceAndDiveChangeRadarAndOpticsOnlyOnExplicitOrders()
        {
            foreach (ushort id in new ushort[] { 104, 120 })
            {
                using var world = World(id: id);
                var boat = world.Units[1];
                world.Place(boat, 32, 14);
                world.Place(world.Units[3], 38, 14);
                IntelMask Visible()
                {
                    world.Step();
                    return world.Manager.GetComponentData<TeamIntel>(boat).Team1.Mask &
                        (IntelMask.Radar | IntelMask.Optical);
                }
                var submerged = id == 104 ? IntelMask.Optical : IntelMask.None;
                Assert.AreEqual(submerged, Visible());
                Assert.IsTrue(DiveOrders.TryChange(world.Manager, boat, 0, DiveAction.Surface));
                Assert.IsTrue(DiveOrders.TryMove(world.Manager, world.Match, boat, 0, new float2(32, 18)));
                Assert.AreEqual(IntelMask.Radar | IntelMask.Optical, Visible());
                Assert.AreEqual(world.Map.WaterY, world.Pose(1).Elevation);
                Assert.IsTrue(DiveOrders.TryChange(world.Manager, boat, 0, DiveAction.Dive));
                Assert.AreEqual(submerged, Visible());
            }
        }

        [Test]
        public void SameShoalAllowsOnlyTheSmallerSubmergedHull()
        {
            using var world = World(.875f);
            Assert.IsTrue(world.Catalog.TryGetById(104, out var small));
            Assert.IsTrue(world.Catalog.TryGetById(120, out var large));
            var point = new float2(32, 14);
            var site = UnitPlacement.At(ref world.Map, small, point);
            Assert.IsTrue(site.Allowed);
            Assert.AreEqual(HeightBand.Shallow, site.Space.Band);
            Assert.GreaterOrEqual(site.AvailableAbove, small.Space.ClearanceAbove - .0001f);
            Assert.GreaterOrEqual(site.AvailableBelow, small.Space.ClearanceBelow - .0001f);
            Assert.IsFalse(UnitPlacement.At(ref world.Map, large, point).Allowed);
            small.Space.ClearanceAbove = .175f;
            Assert.IsTrue(UnitPlacement.At(ref world.Map, small, point).Allowed);
            small.Space.ClearanceBelow += .01f;
            Assert.IsFalse(UnitPlacement.At(ref world.Map, small, point).Allowed);
        }

        [Test]
        public void OccupancyIncludesIntermediateRiseBetweenDeepEndpoints()
        {
            using var world = World(1.25f);
            Assert.IsTrue(world.Catalog.TryGetById(120, out var boat));
            Assert.IsTrue(world.Catalog.TryGetById(114, out var ship));
            var start = world.Pose(1);
            var surface = new UnitOccupancy(ship, UnitPlacement.At(ref world.Map, ship, new float2(32, 14)));
            var mover = new UnitOccupancy(boat, start);
            Assert.IsTrue(mover.VerticallySeparated(surface));
            Assert.IsTrue(mover.Sweep(ref world.Map, new float2(46, 14), surface, out _));
        }

        [Test]
        public void StationaryBlockUsesBoatCenterAndTurningRiseReservesTheColumn()
        {
            using var world = World(1.25f);
            using var closed = MapBlueprintBlob.Create(Channel(.875f), Allocator.Persistent);
            Assert.IsTrue(world.Catalog.TryGetById(120, out var boat));
            Assert.IsTrue(world.Catalog.TryGetById(114, out var ship));
            var point = new float2(32, 14);
            var blocked = UnitPlacement.At(ref closed.Value, boat, point);
            Assert.IsFalse(blocked.Allowed);
            Assert.AreEqual(point, blocked.BlockedAt);

            point = new float2(26.8f, 14);
            var before = new UnitOccupancy(boat, UnitPlacement.At(ref world.Map, boat, point));
            var above = new UnitOccupancy(ship, UnitPlacement.At(ref world.Map, ship, point));
            Assert.IsFalse(before.Conflicts(above));
            var turn = DivePlacement.Sweep(ref world.Map, boat, before.Pose, point, math.PI * .5f, out float peak);
            Assert.IsTrue(turn.Allowed);
            Assert.Greater(peak, before.Pose.Elevation);
            Assert.IsTrue(UnitOccupancy.VerticalSweep(boat, before.Pose, turn.Center.y, peak).Conflicts(above));
        }

        [Test]
        public void VerticalTransitionCannotCrossAnOccupiedLayer()
        {
            using var world = World();
            var boat = world.Units[1];
            world.Place(world.Units[3], 18, 14);
            Assert.IsFalse(DiveOrders.TryChange(world.Manager, boat, 0, DiveAction.Surface));
            Assert.IsFalse(world.Pose(1).Surfaced);
            Assert.AreEqual(CombatDomain.Submerged, world.Manager.GetComponentData<UnitIdentity>(boat).Domain);
        }
    }
}
