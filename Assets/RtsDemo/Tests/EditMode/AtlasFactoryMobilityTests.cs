using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFactoryMobilityTests
    {
        [Test]
        public void LaunchReservesLowAirOnlyAfterTheColumnIsClear()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 3, 3, 175, 108, 105),
                CombatTestWorld.Funded(4, 13, 3) });
            var manager = world.Manager;
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 0 });
            var factory = world.Units[1];
            var plane = world.Units[2];
            AtlasBuilding Building() => manager.GetComponentData<AtlasBuilding>(factory);
            void Launch() => manager.GetBuffer<AtlasRelocationCommand>(world.Match).Add(
                new AtlasRelocationCommand { BuildingId = 2, SeatIndex = 0, Action = AtlasFlightAction.TakeOff });
            world.Place(factory, 26, 14);
            world.Place(plane, 26, 14);
            Launch();
            world.StepEconomy();
            Assert.That(Building().IsDeployed, Is.True);

            world.Place(plane, 34, 14);
            Launch();
            world.StepEconomy();
            Assert.That(Building().FlightPhase, Is.EqualTo(AtlasFlightPhase.TakingOff));
            manager.SetComponentData(plane, new LandOrder { HasGoal = true, GoalCell = new int2(6, 3),
                HasDestination = true, Destination = new float2(26, 14) });
            world.StepEconomy(178);
            Assert.That(Building().FlightPhase, Is.EqualTo(AtlasFlightPhase.TakingOff));
            var area = BuildingGrid.At(108, world.Pose(1).Position, world.Map.CellSize);
            Assert.That(area.Intersects(world.Pose(2).Position, .55f, world.Map.CellSize), Is.False);
            world.StepEconomy();
            Assert.That(Building().IsAirborne, Is.True);
            var identity = manager.GetComponentData<UnitIdentity>(factory);
            var def = world.Catalog.GetByIndex(identity.CatalogIndex);
            Building().Apply(ref def, identity);
            Assert.That(def.Space.Band, Is.EqualTo(HeightBand.LowAir));
            Assert.That(def.ChassisRadius, Is.LessThan(2));
            Assert.That(def.ChassisRadius, Is.GreaterThan(.55f));
            Assert.That(new UnitOccupancy(def, world.Pose(1)).Conflicts(
                new UnitOccupancy(world.Catalog.GetByIndex(manager.GetComponentData<UnitIdentity>(plane).CatalogIndex),
                    world.Pose(2))), Is.False);
        }

        [Test]
        public void RetooledTankCrossesTheSeaRejectsADepositAndDeliversExactlyOnce()
        {
            var owner = CombatTestWorld.Funded(0, 2, 3, 175, 108);
            var other = CombatTestWorld.Funded(4, 22, 3, 175, 106, 106);
            using var world = new CombatTestWorld(new[] { owner, other }, 26, 10,
                (x, z) => new MapCell(x >= 7 && x <= 10 ? ElevationTier.Seabed : ElevationTier.Plains),
                deposits: new[] { new int2(13, 3) });
            var manager = world.Manager;
            manager.AddBuffer<ProductionDelivery>(world.Match);
            var controlled = manager.AddBuffer<AiControlledSeat>(world.Match);
            controlled.Add(new AiControlledSeat { SeatIndex = 0 });
            controlled.Add(new AiControlledSeat { SeatIndex = 4 });
            var factory = world.Units[1];
            world.Place(world.Units[0], 6, 6);
            world.Place(factory, 22, 14);
            world.Place(world.Units[3], 22, 20);
            world.Place(world.Units[4], 62, 20);

            AtlasBuilding Building() => manager.GetComponentData<AtlasBuilding>(factory);
            UniversalFactoryState Line() => manager.GetComponentData<UniversalFactoryState>(factory);
            void Produce(uint order, ushort product, FactoryModuleKind module) =>
                manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = 2, NewOrderId = order, TargetUnitId = product, TargetModule = module,
                    ExitPosition = new float2(70, 14)
                });
            void Fly(AtlasFlightAction action, float x) =>
                manager.GetBuffer<AtlasRelocationCommand>(world.Match).Add(new AtlasRelocationCommand
                {
                    BuildingId = 2, SeatIndex = 0, Action = action, Target = new float2(x, 14)
                });
            void Claim(uint id, int worker, float x)
            {
                world.Orders.Add(new WorkOrder { Id = id, SeatIndex = 4, Kind = WorkKind.Construction,
                    UnitId = 172, Position = new float2(x, 14) });
                manager.SetComponentData(world.Units[worker], new WorkAssignment { OrderId = id });
            }
            void CheckSpend(double mass, double energy)
            {
                var seat = world.Economy[0];
                Assert.That(owner.StartingMass + seat.TotalMassGenerated - seat.TotalMassOverflowLoss - seat.MassStored,
                    Is.EqualTo(mass).Within(.08));
                Assert.That(owner.StartingEnergy + seat.TotalEnergyGenerated - seat.TotalEnergyOverflowLoss - seat.EnergyStored,
                    Is.EqualTo(energy).Within(.08));
                Assert.That(seat.TotalMassRetoolLoss + seat.TotalEnergyRetoolLoss, Is.Zero.Within(.001));
            }

            var line = Line();
            line.ActiveModule = FactoryModuleKind.Air;
            manager.SetComponentData(factory, line);
            var building = Building();
            building.InitialModule = FactoryModuleKind.Air;
            manager.SetComponentData(factory, building);
            Produce(1, 105, FactoryModuleKind.Air);
            world.StepEconomy(150);
            Assert.That(world.Orders[0].CompletedWork, Is.EqualTo(10).Within(.0001));
            CheckSpend(60, 200);
            Produce(2, 111, FactoryModuleKind.Land);
            world.StepEconomy(89);
            Assert.That(Line().ActiveModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            world.StepEconomy();
            Assert.That(Line().ActiveModule, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Orders[1].Progress, Is.EqualTo(.5).Within(.0001));
            CheckSpend(60, 200);

            // 用另一席到场的工程兵尝试在两个位置建仓，直接观察何时可以扣款占地。
            Fly(AtlasFlightAction.TakeOff, 22);
            Claim(3, 3, 22);
            world.StepEconomy(179);
            Assert.That(Building().FlightPhase, Is.EqualTo(AtlasFlightPhase.TakingOff));
            Assert.That(world.Orders[2].ExitBlocked, Is.True);
            Assert.That(world.Orders[2].SiteId, Is.Zero);
            world.StepEconomy();
            Assert.That(Building().IsAirborne, Is.True);
            Fly(AtlasFlightAction.Land, 54);
            world.StepEconomy(210);
            Assert.That(world.Pose(1).Position.x, Is.EqualTo(36).Within(.1));
            Assert.That(manager.GetComponentData<UnitIdentity>(factory).Domain, Is.EqualTo(CombatDomain.Air));
            Assert.That(world.Orders[2].SiteId, Is.Not.Zero);
            world.StepEconomy(269);
            Assert.That(Building().LandingBlocked, Is.False, "抵达矿心之前不提前报告受阻");
            world.StepEconomy();
            Assert.That(Building().IsAirborne, Is.True);
            Assert.That(Building().LandingBlocked, Is.True);
            Assert.That(world.Pose(1).Position.x, Is.EqualTo(54).Within(.1));
            CheckSpend(60, 200);

            Fly(AtlasFlightAction.Land, 62);
            world.StepEconomy(119);
            Assert.That(Building().IsAirborne, Is.True);
            world.StepEconomy();
            Assert.That(Building().FlightPhase, Is.EqualTo(AtlasFlightPhase.Landing));
            Assert.That(manager.GetComponentData<UnitIdentity>(factory).Domain, Is.EqualTo(CombatDomain.Land));
            Claim(4, 4, 62);
            world.StepEconomy(179);
            Assert.That(Building().FlightPhase, Is.EqualTo(AtlasFlightPhase.Landing));
            Assert.That(world.Orders[3].ExitBlocked, Is.True);
            Assert.That(world.Orders[3].SiteId, Is.Zero);
            Assert.That(world.Orders[1].Progress, Is.EqualTo(.5).Within(.0001));
            CheckSpend(60, 200);
            world.StepEconomy();
            Assert.That(Building().IsDeployed, Is.True);
            Assert.That(world.Orders[1].Progress, Is.EqualTo(.5).Within(.0001));
            CheckSpend(60, 200);
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[0].UnitsBuilt, Is.Zero);

            int count = 0;
            Entity tank = Entity.Null;
            for (int i = 0; i < 210; i++)
            {
                world.StepEconomy();
                foreach (var delivery in manager.GetBuffer<ProductionDelivery>(world.Match))
                {
                    count++;
                    Assert.That(i + 1, Is.EqualTo(150), "只需继续生产剩余的五秒");
                    Assert.That(delivery.OrderId, Is.EqualTo(2));
                    tank = delivery.Unit;
                    Assert.That(manager.GetComponentData<UnitIdentity>(tank).UnitId, Is.EqualTo(111));
                    Assert.That(math.distance(manager.GetComponentData<UnitPose>(tank).Position,
                        new float2(62, 14)), Is.LessThan(2.1));
                }
            }
            Assert.That(count, Is.EqualTo(1));
            Assert.That(manager.HasComponent<FactoryEgress>(tank), Is.False);
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Orders[3].SiteId, Is.Zero);
            var ledger = manager.GetBuffer<SeatLedger>(world.Match)[0];
            Assert.That(ledger.Land.Built, Is.EqualTo(1));
            Assert.That(ledger.Air.Built, Is.Zero);
            CheckSpend(120, 400);
        }
    }
}
