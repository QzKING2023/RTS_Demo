using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFactoryExitTests
    {
        [Test]
        public void ADisconnectedRingDoesNotGrantPassageIntoAClosedCourtyard()
        {
            var roster = new ushort[34];
            roster[0] = 175;
            roster[1] = 108;
            for (int i = 2; i < roster.Length; i++) roster[i] = 172;
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 5, 5, roster),
                CombatTestWorld.Funded(4, 21, 5) }, 24, 12);
            var manager = world.Manager;
            manager.AddBuffer<ProductionDelivery>(world.Match);
            world.Place(world.Units[0], 6, 6);
            world.Place(world.Units[1], 22, 22);
            int next = 2, door = -1;
            for (int z = -4; z <= 4; z++)
            for (int x = -4; x <= 4; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) != 4) continue;
                if (x == 4 && z == 0) door = next;
                world.Place(world.Units[next++], 22 + x * (4f / 3), 22 + z * (4f / 3));
            }
            manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetUnitId = 111, NewOrderId = 1, ExitPosition = new float2(34, 22)
            });
            world.StepEconomy(300);
            Assert.That(world.Orders[0].ExitBlocked, Is.True);
            uint paid = world.State.Tick;
            Assert.That(world.Orders[0].PaidTick, Is.EqualTo(paid));
            world.StepEconomy(2);
            Assert.That(world.Orders[0].PaidTick, Is.EqualTo(paid));
            Assert.That(world.Orders[0].DeliveredTick, Is.Zero);
            Assert.That(world.Orders[0].DeliveredSimId, Is.Zero);
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].Land.Built, Is.Zero);
            world.Kill(door);
            world.StepEconomy();
            Assert.That(manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Orders[0].PaidTick, Is.EqualTo(paid));
            Assert.That(world.Orders[0].DeliveredTick, Is.EqualTo(world.State.Tick));
            Assert.That(world.Orders[0].DepartedTick, Is.Zero);
        }

        [Test]
        public void AOneCellPondCannotStartADestroyerWithoutAWaterRoute()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 13, 3) }, 16, 8, (x, z) =>
                new MapCell(x == 6 && z == 3 ? ElevationTier.Seabed : ElevationTier.Plains));
            world.Place(world.Units[1], 22, 14);
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetUnitId = 114, NewOrderId = 1, ExitPosition = new float2(26, 14)
            });
            world.StepEconomy();
            Assert.That(world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match)[0].Rejection,
                Is.EqualTo(FactoryRetoolRejection.InvalidPlacement));
            Assert.That(world.Orders.Length, Is.Zero);
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
        }

        [Test]
        public void EngineerCannotWorkOnANearbySiteWhilePassingThroughTheFactory()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 13, 3) });
            var manager = world.Manager;
            manager.AddBuffer<ProductionDelivery>(world.Match);
            world.Place(world.Units[1], 22, 14);
            manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetUnitId = 106, NewOrderId = 1, ExitPosition = new float2(34, 14)
            });
            world.StepEconomy(90);
            var engineer = manager.GetBuffer<ProductionDelivery>(world.Match)[0].Unit;
            Assert.That(manager.HasComponent<FactoryEgress>(engineer), Is.True);
            world.Orders.Add(new WorkOrder { Id = 2, Kind = WorkKind.Construction, UnitId = 172,
                Position = new float2(26, 18) });
            manager.SetComponentData(engineer, new WorkAssignment { OrderId = 2 });
            world.StepEconomy(5);
            Assert.That(world.Orders[1].SiteId, Is.Zero);
            Assert.That(world.Orders[1].InvestedMass, Is.Zero);
            world.StepEconomy(20);
            Assert.That(manager.HasComponent<FactoryEgress>(engineer), Is.False);
            Assert.That(world.Orders[1].SiteId, Is.Not.Zero);
            Assert.That(world.Orders[0].DepartedTick, Is.Positive);
            Assert.That(world.Orders[0].RallyArrivalTick, Is.Zero);
            manager.SetComponentData(engineer, new LandOrder { HasGoal = true, GoalCell = new int2(7, 3),
                HasDestination = true, Destination = new float2(30, 14) });
            world.StepEconomy(60);
            Assert.That(world.Orders[0].RallyArrivalTick, Is.Zero, "途中改派不能算作抵达原集结点");
        }

        [Test]
        public void NavalModuleRequiresConnectedWaterAndWaitsForThePaidDestroyerToFit()
        {
            var owner = CombatTestWorld.Funded(0, 2, 3, 175, 108, 119);
            using var world = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 20, 3) }, 24, 10,
                (x, z) => new MapCell(x >= 6 && x <= 13 ? ElevationTier.Seabed : ElevationTier.Plains));
            var manager = world.Manager;
            manager.AddBuffer<ProductionDelivery>(world.Match);
            manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 0 });
            var factory = world.Units[1];
            world.Place(factory, 18, 14);
            world.Place(world.Units[2], 27, 14);
            void Command(uint id, ushort product) =>
                manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = 2, TargetModule = FactoryModuleKind.Naval, NewOrderId = id,
                    TargetUnitId = product, ExitPosition = new float2(42, 14)
                });

            // 集结点虽在水面，厂房和海之间隔着陆地时仍不能造船。
            Command(0, 0);
            world.StepEconomy(90);
            Assert.That(manager.GetComponentData<UniversalFactoryState>(factory).ActiveModule,
                Is.EqualTo(FactoryModuleKind.Naval));
            Command(1, 114);
            world.StepEconomy();
            Assert.That(manager.GetBuffer<FactoryRetoolReceipt>(world.Match)[0].Rejection,
                Is.EqualTo(FactoryRetoolRejection.InvalidPlacement));
            Assert.That(world.Orders.Length, Is.Zero);

            // 同一片海岸，改在紧贴水面的厂址开工。一艘战列舰挡住所有相邻下水位。
            world.Place(factory, 22, 14);
            Command(2, 114);
            uint before = world.State.NextSimId;
            world.StepEconomy(450);
            var paid = world.Orders[0];
            Assert.That(paid.Progress, Is.EqualTo(1));
            Assert.That(paid.InvestedMass, Is.EqualTo(180));
            Assert.That(paid.InvestedEnergy, Is.EqualTo(600));
            Assert.That(paid.ExitBlocked, Is.True);
            world.StepEconomy(30);
            Assert.That(world.State.NextSimId, Is.EqualTo(before));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].SeaSurface.Built, Is.Zero);
            world.Place(world.Units[2], 46, 26);
            world.StepEconomy();
            var deliveries = manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.That(deliveries.Length, Is.EqualTo(1));
            var ship = deliveries[0].Unit;
            Assert.That(manager.GetComponentData<UnitIdentity>(ship).UnitId, Is.EqualTo(114));
            Assert.That(manager.GetComponentData<UnitPose>(ship).Position.x, Is.InRange(24.9f, 26.3f));
            world.Kill(1);
            world.StepEconomy(35);
            Assert.That(manager.Exists(ship), Is.True);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].SeaSurface.Built, Is.EqualTo(1));
        }

        [Test]
        public void EnclosedFactoryDeliversOnceInsideAndTheTankLosesPassageOutside()
        {
            var owner = CombatTestWorld.Funded(0, 5, 5, 175, 108, 172, 172, 172, 172, 172, 172,
                172, 172, 172, 172, 172, 172, 172, 172, 172, 172);
            using var world = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 21, 5) }, 24, 12);
            var manager = world.Manager;
            manager.AddBuffer<ProductionDelivery>(world.Match);
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 0 });
            world.Place(world.Units[0], 6, 6);
            world.Place(world.Units[1], 22, 22);
            int index = 2;
            for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
                if (math.abs(z) == 2 || math.abs(x) == 2)
                    world.Place(world.Units[index++], 22 + x * (4f / 3), 22 + z * (4f / 3));

            world.Orders.Add(new WorkOrder { Id = 1, ProducerId = 2, UnitId = 111,
                Kind = WorkKind.Production, Position = new float2(30, 22) });
            manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = 1 });
            uint before = world.State.NextSimId;
            world.StepEconomy(300);
            var deliveries = manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.That(deliveries.Length, Is.EqualTo(1));
            var tank = deliveries[0].Unit;
            Assert.That(deliveries[0].OrderId, Is.EqualTo(1));
            uint delivered = world.State.Tick;
            Assert.That(world.Orders[0].PaidTick, Is.EqualTo(delivered));
            Assert.That(world.Orders[0].DeliveredTick, Is.EqualTo(delivered));
            Assert.That(world.Orders[0].DeliveredSimId, Is.EqualTo(deliveries[0].SimId));
            Assert.That(world.Orders[0].DepartedTick, Is.Zero);
            Assert.That(world.Orders[0].RallyArrivalTick, Is.Zero);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(manager.GetComponentData<UnitIdentity>(tank).UnitId, Is.EqualTo(111));
            Assert.That(math.distance(manager.GetComponentData<UnitPose>(tank).Position, new float2(22)),
                Is.LessThan(.18f), "交付时仍应在厂内，至多移动了一步");
            Assert.That(manager.HasComponent<FactoryEgress>(tank), Is.True);

            // 单位按实际移速穿过一整圈储仓，再转身也不能沿原路穿回去。
            world.StepEconomy(30);
            Assert.That(manager.HasComponent<FactoryEgress>(tank), Is.False);
            var pose = manager.GetComponentData<UnitPose>(tank);
            Assert.That(pose.Position.x, Is.GreaterThan(25.93f));
            uint departed = world.Orders[0].DepartedTick;
            Assert.That(departed, Is.InRange(delivered + 1, world.State.Tick));
            Assert.That(world.Orders[0].RallyArrivalTick, Is.Zero);
            for (int i = 0; i < 40 && world.Orders[0].RallyArrivalTick == 0; i++) world.StepEconomy();
            Assert.That(math.distance(manager.GetComponentData<UnitPose>(tank).Position, new float2(30, 22)),
                Is.LessThan(.001f));
            uint arrived = world.State.Tick;
            Assert.That(world.Orders[0].RallyArrivalTick, Is.EqualTo(arrived));
            manager.SetComponentData(tank, new LandOrder { HasGoal = true, GoalCell = new int2(5, 5),
                HasDestination = true, Destination = new float2(22) });
            world.StepEconomy(40);
            pose = manager.GetComponentData<UnitPose>(tank);
            Assert.That(pose.Position.x, Is.GreaterThanOrEqualTo(25.93f));
            Assert.That(world.Orders[0].DepartedTick, Is.EqualTo(departed));
            Assert.That(world.Orders[0].RallyArrivalTick, Is.EqualTo(arrived));
            Assert.That(world.State.NextSimId, Is.EqualTo(before + 1));
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].Land.Built, Is.EqualTo(1));
            Assert.That(manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
        }
    }
}
