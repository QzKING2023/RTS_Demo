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
    public class AtlasApplyEquivalenceTests
    {
        static DoctrineContext Context(CombatTestWorld game)
        {
            var manager = game.Manager;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            return new DoctrineContext
            {
                Manager = manager, Match = game.Match, Tick = 1, Orders = new DecisionOrders(),
                Seat = manager.GetBuffer<SeatState>(game.Match)[0],
                Map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint,
                Catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog,
                AtlasOpening = AtlasOpeningVersion.Encounters,
                Observation = new StrategicObservation { Influence = new StrategicInfluenceMap(game.Map.Size) }
            };
        }

        [Test]
        public void PreservesDecisions()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 5, 5, 175, 108, 106),
                CombatTestWorld.Funded(4, 22, 5)
            }, 26, 12);
            var c = Context(game);
            Assert.IsTrue(game.Catalog.TryGetById(108, out var factory));
            Assert.IsTrue(game.Catalog.TryGetById(109, out var generator));
            Assert.IsTrue(game.Catalog.TryGetById(118, out var heavy));
            var center = new float2(22);
            float step = game.Map.CellSize / 3;
            c.ReserveSite(factory, center);
            // 发电机围墙与通用母厂分离，东边只留一个三格宽的出口。
            for (int y = -4; y <= 4; y++)
            for (int x = -4; x <= 4; x++)
                if (math.max(math.abs(x), math.abs(y)) == 4 && !(x == 4 && math.abs(y) <= 1))
                    c.ReserveSite(generator, center + new float2(x, y) * step);

            var gate = center + new float2(4, 0) * step;
            var outside = center - new float2(8, 0) * step;
            using var snapshot = new NativeList<AtlasFactoryExit.Obstacle>(Allocator.Temp);
            foreach (var building in c.KnownBuildings) snapshot.Add(building);
            Assert.IsTrue(AtlasFactoryExit.HasBuildingExit(ref game.Map, snapshot, 0, heavy));

            void Compare(DoctrineContext current, float2 site, bool expected)
            {
                var fresh = Context(game);
                fresh.KnownBuildings.AddRange(current.KnownBuildings);
                Assert.AreEqual(expected, DoctrinePlanning.PreservesExits(fresh, generator, site));
                Assert.AreEqual(expected, DoctrinePlanning.PreservesExits(current, generator, site));
            }

            Compare(c, outside, true);
            Compare(c, gate, false);
            Compare(c, outside, true);

            var other = Context(game);
            other.KnownBuildings.AddRange(c.KnownBuildings);
            other.ReserveSite(generator, outside);
            Compare(other, gate, false);
            // 另一笔订单占住出口后，不能再要求新位置保留已经消失的重型单位通道。
            c.ReserveSite(generator, gate);
            snapshot.Add(c.KnownBuildings[c.KnownBuildings.Count - 1]);
            Assert.IsFalse(AtlasFactoryExit.HasBuildingExit(ref game.Map, snapshot, 0, heavy));
            Compare(c, outside, true);
            Compare(other, gate, false);
            // 两份列表等长，直接移动最后一座建筑也必须使原结果失效。
            int last = other.KnownBuildings.Count - 1;
            other.KnownBuildings[last] = c.KnownBuildings[last];
            Compare(other, outside, true);
            CompareCoastalSites();
        }

        static void CompareCoastalSites()
        {
            var cells = new MapCell[20 * 16];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i / 20 < 8 ? ElevationTier.Plains :
                    i / 20 == 8 ? ElevationTier.Shallows : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(20, 16), 4, new MapElevations(-11, -3, 3, 4, 6),
                MapSymmetry.MirrorX, cells, System.Array.Empty<int2>(), bakeCliffs: true);
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 106), CombatTestWorld.Funded(4, 17, 2)
            } });
            game.EnableAi(73, 0);
            game.Place(game.Units[1], 30, 26);
            Assert.IsTrue(game.Map.HeightField.IsCreated);
            Assert.IsTrue(game.Catalog.TryGetById(106, out var engineer));
            Assert.IsTrue(game.Catalog.TryGetById(108, out var factory));
            Assert.IsTrue(game.Catalog.TryGetById(175, out var core));
            Assert.IsTrue(game.Catalog.TryGetById(109, out var generator));
            var worker = new FriendlyUnit { Entity = game.Units[1], Id = 2, Definition = engineer, Pose = game.Pose(1) };

            DoctrineContext Search()
            {
                var c = Context(game);
                c.Profiles = game.Manager.GetBuffer<TraversalProfile>(game.Match, true);
                c.Terrain = game.Manager.GetBuffer<TraversalCell>(game.Match, true);
                c.Routes = new TerrainRoutes(c.Map);
                c.Allies.Add(worker);
                c.IndexObservation();
                c.ReserveSite(factory, new float2(18, 22));
                c.ReserveSite(core, new float2(18, 10));
                Assert.AreEqual(2, c.KnownBuildings.Count);
                return c;
            }

            // 同一决策先选发电机位置再找海岸，与两个独立决策逐坐标对照。
            var shared = Search();
            Assert.IsTrue(DoctrinePlanning.Site(Search(), worker, generator, out var expected));
            Assert.IsTrue(DoctrinePlanning.Site(shared, worker, generator, out var actual));
            Assert.AreEqual(expected, actual);
            Assert.IsTrue(AtlasFactoryPolicy.TryFindCoastalFactorySite(Search(), worker, factory,
                out var coast, out var stance));
            Assert.IsTrue(AtlasFactoryPolicy.TryFindCoastalFactorySite(shared, worker, factory,
                out var site, out var approach));
            Assert.AreEqual(coast, site);
            Assert.AreEqual(stance, approach);
            Assert.IsTrue(DoctrinePlanning.Site(shared, worker, generator, out var repeated));
            Assert.AreEqual(expected, repeated);
        }
    }
}
