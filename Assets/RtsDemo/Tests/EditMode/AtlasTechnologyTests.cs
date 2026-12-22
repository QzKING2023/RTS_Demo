using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasTechnologyTests
    {
        static CombatTestWorld Base(ushort engineer = 106)
        {
            var home = CombatTestWorld.Funded(0, 4, 6, 175, 106, engineer, 107, 107, 109, 108, 108);
            var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 32, 6, 175) },
                40, 16, deposits: new[] { new int2(8, 2), new int2(8, 10) },
                configure: unit =>
                {
                    if (unit.UnitId == 107) unit.Economy.ExtractionRate = 80;
                    if (unit.UnitId == 109) unit.Economy.EnergyGeneration = 600;
                });
            world.Place(world.Units[3], 34, 10);
            world.Place(world.Units[4], 34, 42);
            world.Place(world.Units[6], 50, 14);
            world.Place(world.Units[7], 50, 42);
            world.EnableAi(73, 0);
            world.StepEconomy(15);
            return world;
        }

        static WorkOrder[] Decide(CombatTestWorld world)
        {
            world.StepAiFull();
            var orders = world.Orders.AsNativeArray().ToArray();
            world.StepEconomy(14);
            return orders;
        }

        [Test]
        public void SustainedSurplusStartsOnePaidMineUpgradeAlongsideProduction()
        {
            using var world = Base();
            for (int round = 0; round < 6; round++)
                Assert.That(Decide(world).Any(o => o.IsBuildingChange), Is.False);
            var orders = Decide(world);
            var mine = orders.Single(o => o.Kind == WorkKind.BuildingUpgrade);
            Assert.That(mine.UnitId, Is.EqualTo(107));
            Assert.That(mine.UpgradeTier, Is.EqualTo(TechTier.T2));
            Assert.That(mine.InvestedMass, Is.Positive);
            Assert.That(orders.Count(o => o.Kind == WorkKind.Production && o.InvestedMass > 0), Is.EqualTo(2));
        }

        [Test]
        public void FactoryWaitsForItsPaidTankBeforeUpgrading()
        {
            using var world = Base();
            for (int i = 3; i <= 4; i++)
            {
                var identity = world.Manager.GetComponentData<UnitIdentity>(world.Units[i]);
                identity.Tier = TechTier.T3;
                world.Manager.SetComponentData(world.Units[i], identity);
            }
            world.StepEconomy(15);
            var first = Decide(world).First(o => o.UnitId == 111);
            // 首辆轻型坦克按正常建造速度耗时十秒。
            for (int round = 1; round < 20; round++)
                Assert.That(Decide(world).Any(o => o.Kind == WorkKind.FactoryUpgrade), Is.False);
            var orders = Decide(world);
            var upgrade = orders.Single(o => o.Kind == WorkKind.FactoryUpgrade);
            Assert.That(orders.Single(o => o.Id == first.Id).Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(upgrade.UpgradeTier, Is.EqualTo(TechTier.T2));
            Assert.That(upgrade.InvestedMass, Is.Positive);
            Assert.That(Decide(world).Any(o => o.ProducerId == upgrade.ProducerId &&
                o.Kind == WorkKind.Production && o.Status == WorkStatus.Active), Is.False);
            Assert.That(orders.Any(o => o.Kind == WorkKind.Production && o.Status == WorkStatus.Active &&
                o.ProducerId != upgrade.ProducerId), Is.True);
        }

        [Test]
        public void VisibleEnemyCoreStartsOneColossusSiteWithAdvancedEngineer()
        {
            using var world = Base(169);
            world.Place(world.Units[2], 102, 26);
            for (int round = 0; round < 7; round++)
            {
                world.Manager.SetComponentData(world.Units[8], new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = world.Pose(8).Position }
                });
                Decide(world);
            }
            var giant = Decide(world).Single(o => o.UnitId == 122);
            Assert.That(giant.Kind, Is.EqualTo(WorkKind.Construction));
            Assert.That(giant.ProducerId, Is.EqualTo(3));
            Assert.That(giant.SiteId, Is.Not.Zero);
            Assert.That(giant.InvestedMass, Is.Positive);
        }
    }
}
