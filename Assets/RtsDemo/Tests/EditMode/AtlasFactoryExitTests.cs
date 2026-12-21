using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFactoryExitTests
    {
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
            manager.SetComponentData(tank, new LandOrder { HasGoal = true, GoalCell = new int2(5, 5),
                HasDestination = true, Destination = new float2(22) });
            world.StepEconomy(40);
            pose = manager.GetComponentData<UnitPose>(tank);
            Assert.That(pose.Position.x, Is.GreaterThanOrEqualTo(25.93f));
            Assert.That(world.State.NextSimId, Is.EqualTo(before + 1));
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].Land.Built, Is.EqualTo(1));
            Assert.That(manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
        }
    }
}
