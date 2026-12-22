using NUnit.Framework;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasMobilityTests
    {
        [Test]
        public void BlockedFactoryWaitsSixSecondsThenFliesAndDeliversPaidTankOnce()
        {
            var roster = new ushort[35];
            roster[0] = 175;
            roster[1] = 108;
            for (int i = 2; i < 34; i++) roster[i] = 172;
            roster[34] = 106;
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 5, 5, roster),
                CombatTestWorld.Funded(4, 21, 5) }, 24, 12);
            var manager = world.Manager;
            world.EnableAi(17, 0);
            var factory = world.Units[1];
            AtlasBuilding Building() => manager.GetComponentData<AtlasBuilding>(factory);
            world.Place(world.Units[0], 6, 6);
            world.Place(world.Units[34], 14, 6);
            world.Place(factory, 22, 22);
            // 仓库与母厂不相连，坦克不能穿过这一圈仓库。
            int next = 2;
            for (int z = -4; z <= 4; z++)
            for (int x = -4; x <= 4; x++)
                if (math.max(math.abs(x), math.abs(z)) == 4)
                    world.Place(world.Units[next++], 22 + x * (4f / 3), 22 + z * (4f / 3));
            manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetUnitId = 111, NewOrderId = 1, ExitPosition = new float2(34, 22)
            });
            world.StepEconomy(300);
            var paid = world.Orders[0];
            var before = world.Economy[0];
            Assert.That(paid.ExitBlocked, Is.True);

            world.StepAiFull();
            world.StepEconomy(164);
            world.StepAiFull();
            Assert.That(Building().IsDeployed, Is.True);
            world.StepEconomy(14);
            world.StepAiFull();
            Assert.That(Building().FlightPhase, Is.EqualTo(AtlasFlightPhase.TakingOff));
            world.StepEconomy(179);
            world.StepAiFull();
            Assert.That(Building().LandingRequested, Is.True);
            world.StepEconomy(74);
            // 仓库同样拦住了低空航线。模拟现场腾出北侧和东侧的空间，原单仍须在落地后交付。
            Assert.That(Building().LandingBlocked, Is.True);
            for (int i = 2; i < 34; i++)
            {
                var position = world.Pose(i).Position;
                if (position.x > 27 || position.y > 27)
                    world.Place(world.Units[i], position.x + 40, position.y);
            }
            world.StepAiFull();
            Assert.That(Building().Destination.y, Is.GreaterThan(22));
            Assert.That(world.Orders[0].DeliveredTick, Is.Zero);
            world.StepEconomy(450);

            Assert.That(Building().IsDeployed, Is.True);
            Assert.That(math.distance(world.Pose(1).Position, new float2(22)), Is.GreaterThan(6));
            var delivered = world.Orders[0];
            Assert.That(delivered.Id, Is.EqualTo(paid.Id));
            Assert.That(delivered.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(delivered.PaidTick, Is.EqualTo(paid.PaidTick));
            Assert.That(delivered.InvestedMass, Is.EqualTo(paid.InvestedMass));
            Assert.That(delivered.InvestedEnergy, Is.EqualTo(paid.InvestedEnergy));
            Assert.That(delivered.DeliveredSimId, Is.Not.Zero);
            var after = world.Economy[0];
            Assert.That(before.MassStored + after.TotalMassGenerated - before.TotalMassGenerated -
                (after.TotalMassOverflowLoss - before.TotalMassOverflowLoss), Is.EqualTo(after.MassStored).Within(.08));
            Assert.That(before.EnergyStored + after.TotalEnergyGenerated - before.TotalEnergyGenerated -
                (after.TotalEnergyOverflowLoss - before.TotalEnergyOverflowLoss), Is.EqualTo(after.EnergyStored).Within(.08));
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].Land.Built, Is.EqualTo(1));
        }
    }
}
