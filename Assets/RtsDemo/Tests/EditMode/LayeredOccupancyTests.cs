using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class LayeredOccupancyTests
    {
        static MapCell Strait(int x, int z) =>
            new(x is 0 or 15 ? ElevationTier.Plains : ElevationTier.Seabed);

        static CombatTestWorld Pair(bool air, bool same, bool tight, float speed = 0)
        {
            ushort first = air ? (ushort)105 : (ushort)104;
            ushort second = same ? first : air ? (ushort)121 : (ushort)120;
            return new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 6, 3, 101, first, second, 108),
                CombatTestWorld.Seat(4, 15, 3, troops: 0)
            }, terrain: Strait, configure: unit =>
            {
                StreamingEconomyTests.Quiet(unit);
                if (unit.UnitId == first)
                {
                    unit.Combat.MoveSpeed = speed;
                    unit.Combat.MassCost = 8;
                    unit.Combat.EnergyCost = 12;
                    unit.Combat.BuildTime = .01f;
                }
                if (tight && unit.UnitId == 121) unit.Space.ClearanceBelow = 4;
                if (tight && unit.UnitId == 104) unit.Space.ClearanceBelow = .7f;
            });
        }

        [TestCase(true, true, false, false)]
        [TestCase(true, false, false, true)]
        [TestCase(true, false, true, false)]
        [TestCase(false, true, false, false)]
        [TestCase(false, false, false, true)]
        [TestCase(false, false, true, false)]
        public void OpeningSharesAnchorOnlyWithVerticalSpace(bool air, bool same, bool tight, bool share)
        {
            using var world = Pair(air, same, tight);
            Assert.That(world.Pose(1).Position, Is.EqualTo(new float2(26, 14)));
            Assert.That(world.Pose(2).Position, Is.EqualTo(share ? new float2(26, 14) : new float2(26, 10)));
        }

        [TestCase(true, true, false, false)]
        [TestCase(true, false, false, true)]
        [TestCase(true, false, true, false)]
        [TestCase(false, true, false, false)]
        [TestCase(false, false, false, true)]
        [TestCase(false, false, true, false)]
        public void FactoryWaitsAtBlockedExitWithoutChargingTwice(bool air, bool same, bool tight, bool share)
        {
            using var world = Pair(air, same, tight);
            world.Place(world.Units[1], 18, 14);
            var exit = world.Pose(2).Position;
            world.Manager.SetComponentData(world.Units[3], new UniversalFactoryState { BaseTier = TechTier.T2 });
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 4, NewOrderId = 1, ExitPosition = exit,
                TargetUnitId = air ? (ushort)105 : (ushort)104
            });
            world.StepEconomy(3);
            Assert.That(world.Orders[0].Progress, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(share ? WorkStatus.Complete : WorkStatus.Active));
            Assert.That(world.State.NextSimId, Is.EqualTo(share ? 6 : 5));
            world.Place(world.Units[2], 34, 14);
            world.StepEconomy(3);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.State.NextSimId, Is.EqualTo(6));
            Assert.That(world.Manager.GetComponentData<UnitPose>(world.Find(6)).Position, Is.EqualTo(exit));
            Assert.That(world.Economy[0].MassStored, Is.EqualTo(202));
            Assert.That(world.Economy[0].EnergyStored, Is.EqualTo(708));
        }

        [TestCase(true, true, false, false)]
        [TestCase(true, false, false, true)]
        [TestCase(true, false, true, false)]
        [TestCase(false, true, false, false)]
        [TestCase(false, false, false, true)]
        [TestCase(false, false, true, false)]
        public void MovementCrossesOnlyWithVerticalSpace(bool air, bool same, bool tight, bool share)
        {
            using var world = Pair(air, same, tight, 120);
            world.Place(world.Units[1], 22, 14);
            world.Place(world.Units[2], 24, 14);
            world.Manager.SetComponentData(world.Units[1], new LandOrder { HasGoal = true, GoalCell = new int2(6, 3) });
            world.Step();
            if (share) Assert.That(world.Pose(1).Position, Is.EqualTo(new float2(26, 14)));
            else Assert.That(world.Pose(1).Position.x, Is.LessThan(24));
        }

        [Test]
        public void LowFlightStopsAtTheInteriorClearanceLimitEvenWhenBothEndsFit()
        {
            var profile = FlightProfile.Default;
            profile.LowOffset = 2;
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 101, 105, 121),
                CombatTestWorld.Seat(4, 15, 3, troops: 0)
            }, terrain: (x, z) => x switch
            {
                6 => new MapCell(ElevationTier.Plains, RampDirection.PositiveX),
                7 => new MapCell(ElevationTier.Plateau),
                8 => new MapCell(ElevationTier.Plains, RampDirection.NegativeX),
                _ => new MapCell(ElevationTier.Plains)
            }, configure: unit =>
            {
                StreamingEconomyTests.Quiet(unit);
                if (unit.UnitId == 105) unit.Combat.MoveSpeed = 240;
                if (unit.UnitId == 121) unit.Space.ClearanceBelow = .5f;
            }, flight: profile);
            world.Place(world.Units[1], 26, 14);
            world.Place(world.Units[2], 28, 14);
            world.Manager.SetComponentData(world.Units[1], new LandOrder { HasGoal = true, GoalCell = new int2(8, 3) });
            using var maps = world.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = world.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            ref var catalog = ref catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value;
            Assert.That(catalog.TryGetById(105, out var low));
            Assert.That(catalog.TryGetById(121, out var high));
            var end = new float2(34, 14);
            Assert.That(UnitPlacement.Sweep(ref map, low, world.Pose(1).Position, end).Allowed);
            var mover = new UnitOccupancy(low, world.Pose(1));
            Assert.That(mover.Sweep(ref map, end, new UnitOccupancy(high, world.Pose(2)), out var point));
            // The low center reaches 7.8 at x=27.6, leaving .3+.1+.5+.3 until the high center at 9.
            Assert.That(point.x, Is.EqualTo(27.6f).Within(.0001f));
            world.Step(3);
            Assert.That(world.Pose(1).Position.x, Is.EqualTo(27.6f).Within(.001f));
            Assert.That(world.Pose(1).Elevation, Is.EqualTo(7.8f).Within(.001f));
            Assert.That(world.Pose(2).Elevation, Is.EqualTo(9));
        }

        // SimIds 2-5 meet in opposite bands at tick 1. Two pairs of low flyers
        // contest a goal and intersect on a diagonal. 56 independent orders
        // put all four encounters through the parallel proposal/commit path.
        internal static CombatTestWorld Crossing(bool reverseAllocation = false)
        {
            var seat = CombatTestWorld.Funded(0, 1, 3, 101, 105, 121, 104, 120, 105);
            seat.Loadout[5].Count = 60;
            var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Seat(4, 15, 3, troops: 0) },
                width: 24, height: 24, terrain: Strait, configure: unit =>
                {
                    unit.Weapon = default;
                    unit.Combat.MoveSpeed = unit.UnitId == 101 ? 0 : 180;
                }, reverseAllocation: reverseAllocation);
            void Order(int i, float x, float z, int column, int row)
            {
                world.Place(world.Units[i], x, z);
                world.Manager.SetComponentData(world.Units[i],
                    new LandOrder { HasGoal = true, GoalCell = new int2(column, row) });
            }
            Order(1, 22, 14, 6, 3);
            Order(2, 30, 14, 6, 3);
            Order(3, 22, 22, 6, 5);
            Order(4, 30, 22, 6, 5);
            Order(5, 22, 30, 6, 7);
            Order(6, 30, 30, 6, 7);
            Order(7, 22, 36, 6, 9);
            Order(8, 26, 36, 5, 9);
            for (int i = 0; i < 56; i++)
                Order(i + 9, 6 + i % 8 * 8, 46 + i / 8 * 4, 2 + i % 8 * 2, 11 + i / 8);
            return world;
        }

        [Test]
        public void ParallelContestsRespectMovingBodiesUnderWorkerAndAllocationChanges()
        {
            int workers = JobsUtility.JobWorkerCount;
            try
            {
                using var normal = Crossing();
                using var reverse = Crossing(true);
                normal.Step();
                JobsUtility.JobWorkerCount = 0;
                reverse.Step();
                for (int i = 0; i < normal.Units.Length; i++)
                    Assert.That(reverse.Pose(i).Center, Is.EqualTo(normal.Pose(i).Center), $"SimId {i + 1}");
                Assert.That(normal.Pose(1).Position, Is.EqualTo(new float2(26, 14)));
                Assert.That(normal.Pose(2).Position, Is.EqualTo(normal.Pose(1).Position));
                Assert.That(normal.Pose(3).Position, Is.EqualTo(new float2(26, 22)));
                Assert.That(normal.Pose(4).Position, Is.EqualTo(normal.Pose(3).Position));
                Assert.That(normal.Pose(5).Position, Is.EqualTo(new float2(26, 30)));
                Assert.That(normal.Pose(6).Position.x, Is.GreaterThanOrEqualTo(27.2f));
                Assert.That(normal.Pose(7).Position, Is.EqualTo(new float2(26, 38)));
                Assert.That(normal.Pose(8).Position.x, Is.GreaterThan(24));
            }
            finally { JobsUtility.JobWorkerCount = workers; }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AtlasSuggestsAnAlternateOnlyWhenTheCompletedOrderCannotExit(bool tight)
        {
            using var world = Pair(true, false, tight);
            world.Place(world.Units[1], 18, 14);
            var exit = world.Pose(2).Position;
            world.Orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Production, UnitId = 105,
                Position = exit, Progress = 1, InvestedMass = 8, InvestedEnergy = 12 });
            StreamingEconomyTests.Assign(world, 3, 1);
            world.Manager.SetComponentData(world.Units[3], new UniversalFactoryState
            {
                BaseTier = TechTier.Experimental, ActiveModule = FactoryModuleKind.Air, ActiveOrderId = 1
            });
            world.EnableAi(1, 0);
            world.Ai.Update();
            var suggestions = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(suggestions.Length, Is.EqualTo(tight ? 1 : 0));
            var expected = tight ? suggestions[0].ExitPosition : exit;
            if (tight) Assert.That(expected, Is.Not.EqualTo(exit));
            world.StepEconomy();
            Assert.That(world.Manager.GetComponentData<UnitPose>(world.Find(6)).Position, Is.EqualTo(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FissionReservesBothDiveMarginsBeforeChargingTheMother(bool tight)
        {
            var seat = CombatTestWorld.Funded(0, 6, 3, 301, 310);
            seat.Faction = Faction.Amalgam;
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Seat(4, 15, 3, troops: 0) },
                terrain: Strait, configure: unit =>
                {
                    StreamingEconomyTests.Quiet(unit);
                    if (tight && unit.UnitId == 304) unit.Space.ClearanceBelow = .7f;
                });
            var command = new AmalgamFissionCommand { MotherSimId = 1, UnitId = 304, SpawnCell = new int2(6, 3) };
            world.Manager.GetBuffer<AmalgamFissionCommand>(world.Match).Add(command);
            world.StepFull();
            Assert.That(world.State.NextSimId, Is.EqualTo(tight ? 3 : 4));
            if (tight)
            {
                Assert.That(world.Economy[0].MotherMassStored, Is.EqualTo(560));
                world.Place(world.Units[1], 34, 14);
                world.Manager.GetBuffer<AmalgamFissionCommand>(world.Match).Add(command);
                world.StepFull();
            }
            Assert.That(world.Economy[0].MotherMassStored, Is.EqualTo(420));
            Assert.That(world.Manager.GetComponentData<UnitPose>(world.Find(4)).Position, Is.EqualTo(new float2(26, 14)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ScenarioUsesLegalShallowsAndCanStackDistinctBandsInOneDeepCell(bool deep)
        {
            var seats = new SeatSetup[8];
            for (byte i = 0; i < seats.Length; i++)
                seats[i] = CombatTestWorld.Seat(i, i < 4 ? 0 : 15, i % 4,
                    deep && i % 2 == 1 ? (ushort)201 : (ushort)101, troops: 0);
            using var world = new CombatTestWorld(seats, terrain: (x, z) =>
                new MapCell((x == 2 || x == 13) && z == 4
                    ? deep ? ElevationTier.Seabed : ElevationTier.Shallows
                    : ElevationTier.Plains));
            var deployment = new ScenarioDeployment(ScenarioKind.Static, 16, new[] { 0, 0, 1, 0 });
            Assert.That(deployment.Apply(world.Manager, world.Match));
            Assert.That(world.State.NextSimId, Is.EqualTo(deep ? 20 : 16));
            if (deep)
            {
                Assert.That(world.Manager.GetComponentData<UnitPose>(world.Find(13)).Position,
                    Is.EqualTo(world.Manager.GetComponentData<UnitPose>(world.Find(10)).Position));
                Assert.That(world.Manager.GetComponentData<UnitPose>(world.Find(13)).Elevation, Is.EqualTo(2.5f));
                Assert.That(world.Manager.GetComponentData<UnitPose>(world.Find(10)).Elevation, Is.EqualTo(1.25f));
            }
        }
    }
}
