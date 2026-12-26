using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSquadTests
    {
        static CombatTestWorld Tanks(int riverStart = 16) => new(new[]
        {
            CombatTestWorld.Funded(0, 2, 3, 175, 111, 111, 111),
            CombatTestWorld.Funded(4, 21, 3, 175)
        }, 24, 16, (x, y) => new MapCell(x == 10 && y >= riverStart
            ? ElevationTier.Seabed : ElevationTier.Plains));

        static DoctrineContext Context(CombatTestWorld world)
        {
            var manager = world.Manager;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var c = new DoctrineContext
            {
                Manager = manager, Match = world.Match,
                Seat = manager.GetBuffer<SeatState>(world.Match)[0],
                Map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint,
                Catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog,
                Profiles = manager.GetBuffer<TraversalProfile>(world.Match, true),
                Terrain = manager.GetBuffer<TraversalCell>(world.Match, true),
                Observation = new StrategicObservation()
            };
            c.Routes = new TerrainRoutes(c.Map);
            foreach (var entity in world.Units)
            {
                var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                if (owner.TeamIndex != c.Seat.TeamIndex) continue;
                var id = manager.GetComponentData<UnitIdentity>(entity);
                c.Allies.Add(new FriendlyUnit
                {
                    Entity = entity, Id = manager.GetComponentData<SimId>(entity).Value,
                    Seat = owner.SeatIndex, Definition = world.Catalog.GetByIndex(id.CatalogIndex),
                    Pose = manager.GetComponentData<UnitPose>(entity),
                    Health = manager.GetComponentData<Health>(entity).Current
                });
            }
            c.IndexObservation();
            return c;
        }

        static AtlasSquadSnapshot Build(DoctrineContext c, float diameter, float seconds,
            AtlasSquadSnapshot previous = null) =>
            AtlasSquadBuilder.Build(new AtlasSquadInput(c, diameter, seconds), previous);

        static uint[] Members(AtlasSquadSnapshot snapshot) => snapshot.Squads.Concat(snapshot.Independent)
            .SelectMany(s => s.Members).Select(m => m.Id).ToArray();

        [TestCase(0, 100, 2)] // 河流贯穿整张地图。
        [TestCase(2, 3, 2)]   // 能绕行，但赶不上。
        [TestCase(2, 100, 1)]
        public void RiverAndDetourUseTheSameRallyPoint(int riverStart, float seconds, int expected)
        {
            using var world = Tanks(riverStart);
            world.Place(world.Units[1], 38, 26);
            world.Place(world.Units[2], 46, 26);
            world.Place(world.Units[3], 34, 26);
            var c = Context(world);
            var result = Build(c, 12, seconds);
            Assert.AreEqual(expected, result.Squads.Count);
            Assert.AreEqual(new float2(38, 26), result.Squads[0].Anchor);
            Assert.AreEqual(3, Members(result).Length);
            if (expected == 2)
            {
                Assert.AreEqual(1, result.Squads[1].Members.Count);
                Assert.AreEqual(c.Allies[2].Id, result.Squads[1].Key.Leader);
            }
            else Assert.Greater(result.Squads[0].SupportSeconds, 3);
        }

        [TestCase(131, 1)]
        [TestCase(111, 2)]
        public void FightersFlyOverCoreWhileTanksMustDetour(int unitId, int expectedSquads)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 10, 8, 175, (ushort)unitId, (ushort)unitId),
                CombatTestWorld.Funded(4, 21, 3, 175)
            }, 24, 16);
            world.Place(world.Units[1], 34, 34);
            world.Place(world.Units[2], 50, 34);
            var c = Context(world);
            Assert.IsTrue(c.Structures.Contains(new int2(10, 8)));
            // 两端相距四格，按各自速度只给直达时间，绕行至少多走两格。
            float direct = 16f / c.Allies[1].Definition.Combat.MoveSpeed;
            var result = Build(c, 16, direct);
            Assert.AreEqual(expectedSquads, result.Squads.Count);
            Assert.AreEqual(2, Members(result).Length);
            if (expectedSquads == 1)
                Assert.AreEqual(direct, result.Squads.Single().SupportSeconds, .0001f);
            else
                Assert.Greater(Build(c, 16, 30).Squads.Single().SupportSeconds, direct);
        }

        [Test]
        public void DiameterLimitsChainsEvenWhenLeaderIsInTheMiddle()
        {
            using var world = Tanks();
            world.Place(world.Units[1], 38, 26);
            world.Place(world.Units[2], 30, 26);
            world.Place(world.Units[3], 46, 26);
            var c = Context(world);
            var first = Build(c, 8, 10);
            Assert.AreEqual(2, first.Squads.Count);
            Assert.AreEqual(2, first.Squads[0].Members.Count);
            c.Allies.Reverse();
            var second = Build(c, 8, 10, first);
            CollectionAssert.AreEqual(Members(first), Members(second));
            Assert.AreEqual(first.Squads[0].Key, second.Squads[0].Key);
            Assert.IsEmpty(second.Changes);
        }

        [Test]
        public void SplitAndReunionConserveEachMemberWithoutRevivingOrders()
        {
            using var world = Tanks();
            world.Place(world.Units[1], 30, 26);
            world.Place(world.Units[2], 34, 26);
            world.Place(world.Units[3], 38, 26);
            var c = Context(world);
            var initial = Build(c, 8, 10);
            var key = initial.Squads.Single().Key;
            var ids = c.Allies.Skip(1).Select(u => u.Id).ToArray();
            world.Place(world.Units[3], 50, 26);
            var split = Build(Context(world), 8, 10, initial);
            Assert.AreEqual(2, split.Squads.Count);
            world.Place(world.Units[3], 38, 26);
            var reunion = Build(Context(world), 8, 10, split);
            var current = reunion.Squads.Single().Key;
            foreach (var result in new[] { split, reunion })
            {
                CollectionAssert.AreEquivalent(ids, Members(result));
                CollectionAssert.AreEquivalent(ids, result.Changes.Select(change => change.Id));
                foreach (var change in result.Changes)
                {
                    Assert.IsTrue(change.Before.HasValue && change.After.HasValue);
                    Assert.IsFalse(result.CanReceive(key, change.Id, true));
                }
            }
            Assert.IsTrue(reunion.CanReceive(current, ids[2], true));
            Assert.IsFalse(reunion.CanReceive(current, ids[2], false));
        }

        [Test]
        public void AuxiliaryAirWeaponDoesNotDuplicateDestroyerAndColossusStaysIndependent()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 114, 122),
                CombatTestWorld.Funded(4, 20, 3, 175)
            }, 24, 16, (x, y) => new MapCell(x >= 6 && x <= 13
                ? ElevationTier.Seabed : ElevationTier.Plains));
            var c = Context(world);
            var result = Build(c, 50, 30);
            var ship = result.Squads.Single();
            Assert.AreEqual(114, ship.Members.Single().UnitId);
            Assert.AreEqual(1, ship.SecondaryAirDefense);
            Assert.AreEqual(122, result.Independent.Single().Members.Single().UnitId);
            CollectionAssert.AreEquivalent(new[] { c.Allies[1].Id, c.Allies[2].Id }, Members(result));
        }

        [Test]
        public void IneligibleMembersLeaveOnceAndCannotReceiveTheOldOrder()
        {
            using var world = Tanks();
            world.Place(world.Units[1], 30, 26);
            world.Place(world.Units[2], 34, 26);
            world.Place(world.Units[3], 38, 26);
            var first = Build(Context(world), 100, 100);
            var key = first.Squads.Single().Key;
            world.Kill(1);
            world.Manager.AddComponentData(world.Units[2], new EmbarkedState { HostSimId = 9 });
            var c = Context(world);
            var site = c.Allies[3];
            site.IsSite = true;
            c.Allies[3] = site;
            var result = Build(c, 100, 100, first);
            Assert.IsEmpty(Members(result));
            CollectionAssert.AreEquivalent(Members(first), result.Changes.Select(change => change.Id));
            foreach (var change in result.Changes)
            {
                Assert.IsNull(change.After);
                Assert.IsFalse(result.CanReceive(key, change.Id, true));
            }
            CollectionAssert.AreEquivalent(new[]
            {
                AtlasSquadExclusion.Core, AtlasSquadExclusion.Destroyed,
                AtlasSquadExclusion.Embarked, AtlasSquadExclusion.Construction
            }, result.Excluded.Select(item => item.Reason));
        }

        [Test]
        public void OrdersSeparateMissionsAndProductionNeverAddsActiveMembers()
        {
            using var world = Tanks();
            world.Place(world.Units[1], 30, 26);
            world.Place(world.Units[2], 34, 26);
            var order = new LandOrder { HasGoal = true, GoalCell = new int2(12, 8) };
            world.Manager.SetComponentData(world.Units[1], order);
            world.Manager.AddComponentData(world.Units[3], new FactoryEgress { OrderId = 7 });
            world.Orders.Add(new WorkOrder
            {
                Id = 8, UnitId = 111, Kind = WorkKind.Production, Status = WorkStatus.Active, ExitBlocked = true
            });
            var c = Context(world);
            var ally = c.Allies[2];
            ally.Seat = 1;
            ally.Id = 1000;
            c.Allies.Add(ally);
            var result = Build(c, 8, 10);
            Assert.AreEqual(2, result.Squads.Count);
            Assert.AreEqual(2, Members(result).Length);
            Assert.AreEqual(AtlasSquadExclusion.LeavingFactory,
                result.Excluded.Single(item => item.Id == c.Allies[3].Id).Reason);
            Assert.AreEqual(8u, result.Production.Single().OrderId);
            Assert.AreEqual(order, world.Manager.GetComponentData<LandOrder>(world.Units[1]));
        }
    }
}
