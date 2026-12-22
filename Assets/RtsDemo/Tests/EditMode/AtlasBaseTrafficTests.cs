using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasBaseTrafficTests
    {
        static CombatTestWorld Flat(params ushort[] roster)
        {
            var owner = CombatTestWorld.Funded(0, 5, 5, roster);
            var game = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 22, 5) }, 26, 12);
            game.Manager.AddBuffer<AiControlledSeat>(game.Match).Add(new AiControlledSeat { SeatIndex = 0 });
            game.Place(game.Units[0], 6, 6);
            return game;
        }

        static DoctrineContext Context(CombatTestWorld game)
        {
            var manager = game.Manager;
            manager.AddBuffer<AiDoctrineEvent>(game.Match);
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var c = new DoctrineContext
            {
                Manager = manager, Match = game.Match, Tick = 1, Orders = new DecisionOrders(),
                Seat = manager.GetBuffer<SeatState>(game.Match)[0],
                Map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint,
                Catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog,
                Profiles = manager.GetBuffer<TraversalProfile>(game.Match, true),
                Terrain = manager.GetBuffer<TraversalCell>(game.Match, true),
                Observation = new StrategicObservation(), Movement = new(),
                AtlasOpening = AtlasOpeningVersion.Encounters
            };
            c.Commands = new DoctrineCommands(c);
            c.Routes = new TerrainRoutes(c.Map);
            foreach (var entity in game.Units)
            {
                if (manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex != 0) continue;
                var id = manager.GetComponentData<UnitIdentity>(entity);
                c.Allies.Add(new FriendlyUnit
                {
                    Entity = entity, Id = manager.GetComponentData<SimId>(entity).Value,
                    Definition = game.Catalog.GetByIndex(id.CatalogIndex),
                    Pose = manager.GetComponentData<UnitPose>(entity), Health = 1
                });
            }
            c.IndexObservation();
            return c;
        }

        [Test]
        public void FactoryRingedByGeneratorsClearsCrowdingEngineersAndDeliversContinuously()
        {
            var roster = new ushort[21];
            roster[0] = 175;
            roster[1] = 108;
            for (int i = 2; i < 18; i++) roster[i] = 109;
            for (int i = 18; i < 21; i++) roster[i] = 106;
            using var game = Flat(roster);
            var manager = game.Manager;
            var factory = game.Units[1];
            game.Place(factory, 22, 22);
            int slot = 2;
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
                if (math.max(math.abs(x), math.abs(y)) == 2)
                    game.Place(game.Units[slot++], 22 + x * (4f / 3), 22 + y * (4f / 3));
            for (int i = 18; i < 21; i++) game.Place(game.Units[i], 26, 22 + (i - 19) * 1.3f);

            float minDistance = float.PositiveInfinity;
            var tanks = new Entity[2];
            for (int n = 0; n < 2; n++)
            {
                // Keep the test about traffic. Two 120 M tanks exceed starting storage.
                var economy = game.Economy;
                var seat = economy[0];
                seat.MassStored = 210;
                economy[0] = seat;
                uint order = (uint)n + 1;
                game.Orders.Add(new WorkOrder { Id = order, ProducerId = 2, UnitId = 111,
                    Kind = WorkKind.Production, Position = new float2(38, 22 + n * 4) });
                manager.SetComponentData(factory, new WorkAssignment { OrderId = order });
                manager.SetComponentData(game.Units[19], new WorkAssignment { OrderId = order });
                for (int tick = 0; tick < 420; tick++)
                {
                    game.StepEconomy();
                    if (game.Orders[n].DeliveredSimId != 0 && tanks[n] == Entity.Null)
                        tanks[n] = game.Find(game.Orders[n].DeliveredSimId);
                    for (int j = 0; j <= n; j++)
                    {
                        if (tanks[j] == Entity.Null) continue;
                        float2 p = manager.GetComponentData<UnitPose>(tanks[j]).Position;
                        for (int i = 18; i < 21; i++)
                            minDistance = math.min(minDistance, math.distance(p, game.Pose(i).Position));
                        if (j == 1)
                            minDistance = math.min(minDistance, math.distance(p, manager.GetComponentData<UnitPose>(tanks[0]).Position));
                    }
                    if (game.Orders[n].DepartedTick != 0) break;
                }
                Assert.That(game.Orders[n].DepartedTick, Is.Positive);
                Assert.That(manager.HasComponent<FactoryEgress>(tanks[n]), Is.False);
                Assert.That(math.cmax(math.abs(manager.GetComponentData<UnitPose>(tanks[n]).Position - 22)), Is.GreaterThan(3.93f));
                Assert.That(manager.GetComponentData<AtlasBuilding>(factory).IsDeployed, Is.True);
            }
            Assert.That(minDistance, Is.GreaterThanOrEqualTo(1.1999f));
            for (int i = 18; i < 21; i++)
                Assert.That(math.distance(game.Pose(i).Position, new float2(26, 22 + (i - 19) * 1.3f)), Is.GreaterThan(.2f));
            Assert.That(math.distance(game.Pose(19).Position, new float2(22)), Is.LessThanOrEqualTo(8));
        }

        [Test]
        public void MobileColumnSlidesPastStationaryFriendlyBlockerDeterministically([Values(false, true)] bool mirrored)
        {
            var trace = new uint3[140];
            for (int run = 0; run < 2; run++)
            {
                using var game = Flat(175, 111, 111, 108, 108);
                // Two square walls constrain the pass to a five-building-cell lane.
                game.Place(game.Units[3], 30, 22 - 16f / 3);
                game.Place(game.Units[4], 30, 22 + 16f / 3);
                int sign = mirrored ? -1 : 1;
                game.Place(game.Units[1], 30, 22);
                game.Place(game.Units[2], 30 - sign * 8, 22);
                int2 goal = new int2(7 + sign * 2, 5);
                game.Manager.SetComponentData(game.Units[2], new LandOrder { HasGoal = true, GoalCell = goal });
                float minimum = float.PositiveInfinity;
                for (int i = 0; i < trace.Length; i++)
                {
                    game.Step();
                    var pose = game.Pose(2);
                    minimum = math.min(minimum, math.distance(pose.Position, new float2(30, 22)));
                    var bits = math.asuint(new float3(pose.Position, pose.HeadingRadians));
                    if (run == 0) trace[i] = bits;
                    else Assert.That(bits, Is.EqualTo(trace[i]));
                }
                Assert.That(minimum, Is.GreaterThanOrEqualTo(1.1999f));
                Assert.That(game.Pose(1).Position, Is.EqualTo(new float2(30, 22)));
                Assert.That((int2)math.floor(game.Pose(2).Position / 4), Is.EqualTo(goal));
            }
        }

        [Test]
        public void BuildingSitePrefersOrthogonalClusterOrThreeCellCorridorAndProtectsExistingFactoryExits()
        {
            using var game = Flat(175, 108, 106);
            game.Place(game.Units[1], 22, 22);
            game.Place(game.Units[2], 26, 22);
            var c = Context(game);
            var factory = BuildingGrid.At(108, new float2(22), 4);
            foreach (ushort id in new ushort[] { 109, 109, 145 })
            {
                Assert.That(game.Catalog.TryGetById(id, out var def), Is.True);
                Assert.That(DoctrinePlanning.Site(c, c.Allies[2], def, out var pos), Is.True);
                var area = BuildingGrid.At(id, pos, 4);
                if (id == 109) Assert.That(area.SharedEdges(factory), Is.Positive);
                foreach (var other in c.KnownBuildings)
                    if (area.SharedEdges(other.Box) == 0)
                        Assert.That(math.cmax(math.max(area.Min - other.Box.Max, other.Box.Min - area.Max)), Is.GreaterThanOrEqualTo(3));
                c.ReserveSite(def, pos);
            }
            using var buildings = new NativeList<AtlasFactoryExit.Obstacle>(Allocator.Temp);
            foreach (var b in c.KnownBuildings) buildings.Add(b);
            Assert.That(game.Catalog.TryGetById(118, out var heavy), Is.True);
            Assert.That(AtlasFactoryExit.HasBuildingExit(ref game.Map, buildings, 1, heavy), Is.True);

            // A detached wall has one three-tile gate. A generator in its centre
            // leaves two single-tile holes, neither of which admits the heavy.
            c.KnownBuildings.RemoveRange(2, c.KnownBuildings.Count - 2);
            Assert.That(game.Catalog.TryGetById(109, out var generator), Is.True);
            for (int y = -4; y <= 4; y++)
            for (int x = -4; x <= 4; x++)
                if (math.max(math.abs(x), math.abs(y)) == 4 && !(x == 4 && math.abs(y) <= 1))
                    c.ReserveSite(generator, new float2(22) + new float2(x, y) * (4f / 3));
            buildings.Clear();
            foreach (var b in c.KnownBuildings) buildings.Add(b);
            Assert.That(AtlasFactoryExit.HasBuildingExit(ref game.Map, buildings, 1, heavy), Is.True);
            Assert.That(DoctrinePlanning.PreservesExits(c, generator, new float2(22 + 16f / 3, 22)), Is.False);
        }

        [Test]
        public void HeavyUnitRoutesAroundTwoCellBuildingPinchViaThreeCellCorridor()
        {
            using var game = Flat(175, 118, 175, 145, 108);
            game.Place(game.Units[1], 18, 26);
            // Lower wall ends at grid line 17. The tower spans 19..21, upper wall starts at 24.
            game.Place(game.Units[2], 30, 14.5f * 4 / 3);
            game.Place(game.Units[3], 22 * 4f / 3, 20 * 4f / 3);
            game.Place(game.Units[4], 30, 34);
            var c = Context(game);
            var actor = c.Allies[1];
            int2 goal = new int2(10, 6);
            Assert.That(game.Catalog.TryGetById(102, out var medium), Is.True);
            int2 approach = new int2(6, 6), pinch = new int2(7, 6);
            Assert.That(c.CanCross(medium, approach, pinch), Is.True);
            Assert.That(c.CanCross(actor.Definition, approach, pinch), Is.False);
            Assert.That(c.CanCross(actor.Definition, new int2(6, 7), new int2(7, 7)), Is.True);
            // Exercise the same detour branch as the 15-tick stall detector.
            c.Movement[actor.Id] = new MoveProgress { Detour = true };
            bool crossed = false;
            for (int tick = 0; tick < 600; tick++)
            {
                if (tick % 15 == 0)
                {
                    c.Profiles = game.Manager.GetBuffer<TraversalProfile>(game.Match, true);
                    c.Terrain = game.Manager.GetBuffer<TraversalCell>(game.Match, true);
                    actor.Pose = game.Pose(1);
                    c.Tick = (uint)tick + 1;
                    c.Commands.Move(actor, goal, AiObjectiveKind.Assault);
                }
                game.Step();
                float2 p = game.Pose(1).Position;
                if (math.abs(p.x - 30) < .1f)
                {
                    Assert.That(p.y, Is.InRange(29.449f, 30.551f));
                    crossed = true;
                }
                if (math.all(c.Cell(p) == goal)) break;
            }
            Assert.That(crossed, Is.True);
            Assert.That(c.Cell(game.Pose(1).Position), Is.EqualTo(goal));
        }
    }
}
