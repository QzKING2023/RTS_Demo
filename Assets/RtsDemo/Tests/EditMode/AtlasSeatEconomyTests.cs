using NUnit.Framework;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSeatEconomyTests
    {
        [Test]
        public void MiningSeatTrainsSecondEngineerWhileBuildingPowerThenStartsFactory()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106, 107, 175),
                CombatTestWorld.Funded(4, 13, 3, 175)
            }, deposits: new[] { new int2(3, 3) });
            world.Place(world.Units[1], 14, 10);
            world.Place(world.Units[2], 14, 14);
            world.Place(world.Units[3], 30, 22);
            world.StepEconomy(15);
            world.EnableAi(17, 0);
            world.StepAiFull();

            Assert.That(world.Orders.Length, Is.EqualTo(2));
            Assert.That(world.Orders[0].UnitId, Is.EqualTo(109));
            Assert.That(world.Orders[0].SiteId, Is.Positive);
            Assert.That(world.Orders[1].UnitId, Is.EqualTo(106));
            Assert.That(world.Orders[1].ProducerId, Is.EqualTo(1));
            Assert.That(world.Orders[1].InvestedMass, Is.Positive);

            // 第二座普通核心基地仍空闲，第一座的在制订单已补齐缺口。
            world.StepEconomy(14);
            world.StepAiFull();
            Assert.That(world.Orders.Length, Is.EqualTo(2));
            world.StepEconomy(179);
            world.StepAiFull();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Orders.Length, Is.EqualTo(3));
            Assert.That(world.Orders[2].UnitId, Is.EqualTo(108));
            Assert.That(world.Orders[2].SiteId, Is.Positive);
        }

        [Test]
        public void PowerShortageSendsOneBuilderAndKeepsThePaidOrder()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106, 106, 108, 109),
                CombatTestWorld.Funded(4, 13, 3, 175)
            });
            world.Place(world.Units[1], 14, 10);
            world.Place(world.Units[2], 14, 22);
            world.Place(world.Units[3], 22, 14);
            world.Place(world.Units[4], 22, 22);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 4, NewOrderId = 1, TargetUnitId = 111,
                TargetModule = FactoryModuleKind.Land, ExitPosition = new float2(26, 14)
            });
            world.StepEconomy(15);
            var paid = world.Orders[0].InvestedMass;
            Assert.That(paid, Is.Positive);
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            paid = world.Orders[0].InvestedMass;
            world.EnableAi(17, 0);
            world.StepAiFull();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(paid));
            Assert.That(world.Orders.Length, Is.EqualTo(2));
            Assert.That(world.Orders[1].UnitId, Is.EqualTo(109));

            world.StepEconomy(13);
            world.Economy.ElementAt(0).EnergyStored = 720;
            world.StepAiFull();
            Assert.That(world.Orders.Length, Is.EqualTo(2));
            Assert.That(world.Orders[0].Id, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[0].InvestedMass, Is.GreaterThan(paid));
        }

        [Test]
        public void SurplusBuildsOneExtraFactoryWhenBothMinesAreWorking()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 5, 175, 106, 106, 107, 107, 108, 109),
                CombatTestWorld.Funded(4, 26, 5, 175)
            }, 32, 14, deposits: new[] { new int2(3, 3), new int2(3, 7) });
            world.Place(world.Units[1], 22, 14);
            world.Place(world.Units[2], 22, 30);
            world.Place(world.Units[3], 14, 14);
            world.Place(world.Units[4], 14, 30);
            world.Place(world.Units[5], 34, 22);
            world.Place(world.Units[6], 34, 34);
            world.StepEconomy(15);
            world.EnableAi(17, 0);
            world.StepAiFull();

            int factories = 0;
            foreach (var order in world.Orders)
            {
                if (order.UnitId != 108) continue;
                Assert.That(order.SiteId, Is.Positive);
                factories++;
            }
            Assert.That(factories, Is.EqualTo(1));
        }
    }
}
