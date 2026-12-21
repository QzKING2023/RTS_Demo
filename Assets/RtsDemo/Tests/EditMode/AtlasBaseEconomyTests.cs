using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasBaseEconomyTests
    {
        [Test]
        public void OrdinaryOpeningBuildsMineGeneratorAndAdjacentStorageWithOneWorker()
        {
            var launch = MatchLaunchConfig.CreateAtlasDuel(17);
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            var map = CombatTestWorld.Blueprint(16, 8, null, new[] { new int2(3, 3) });
            var setup = launch.BuildMatchSetup(map, catalog);
            setup.Seats[0].Anchor = new int2(2, 3);
            setup.Seats[1].Anchor = new int2(12, 3);
            using var world = new CombatTestWorld(map, setup);
            byte seat = setup.Seats[0].SeatIndex;
            world.EnableAi(launch.Seed, seat);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = launch.AtlasOpening });
            world.StepAiFull();
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            var mine = world.Orders[0];
            Assert.That(mine.ProducerId, Is.EqualTo(2));
            Assert.That(mine.UnitId, Is.EqualTo(107));
            Assert.That(mine.SiteId, Is.Not.Zero);
            Assert.That(world.Economy[0].MiningRate, Is.Zero);
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(1));
            Assert.That(world.Economy[0].MassStored, Is.EqualTo(210 + (1 - 6) / 30f).Within(.001));

            // 第二次决策不能把自己的工地当作新的阻挡物，也不能把基地自产当成采矿。
            world.StepEconomy(14);
            world.StepAiFull();
            Assert.That(world.Orders[0].SiteId, Is.EqualTo(mine.SiteId));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            world.StepEconomy(164);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(36));
            Assert.That(world.Orders[0].InvestedEnergy, Is.EqualTo(120));
            Assert.That(world.Economy[0].TotalMassMined, Is.Zero);
            world.StepEconomy();
            Assert.That(world.Economy[0].MiningRate, Is.EqualTo(4));
            Assert.That(world.Economy[0].MassGeneration, Is.EqualTo(5));

            Build(109, new float2(14, 10), 180);
            Build(172, new float2(14 + 4f / 3, 14), 150);
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyGeneration, Is.EqualTo(16));
            Assert.That(world.Economy[0].MiningRate, Is.EqualTo(4.3125f));
            Assert.That(world.Economy[0].MassGeneration, Is.EqualTo(5.3125f));
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(610));
            Assert.That(world.Economy[0].EnergyStorageCap, Is.EqualTo(840));

            void Build(ushort product, float2 position, int ticks)
            {
                uint id = world.Orders[world.Orders.Length - 1].Id + 1;
                world.Orders.Add(new WorkOrder { Id = id, SeatIndex = seat, Kind = WorkKind.Construction,
                    UnitId = product, Position = position, ProducerId = 2 });
                world.Manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = id });
                world.StepEconomy(ticks);
                Assert.That(world.Orders[world.Orders.Length - 1].Status, Is.EqualTo(WorkStatus.Complete));
            }
        }

        [Test]
        public void FloatingBuildersRetainTheirOwnSurfaceDomain()
        {
            var seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106),
                CombatTestWorld.Funded(4, 12, 3, 175, 106)
            };
            using var world = new CombatTestWorld(seats, terrain: (x, z) => new MapCell(ElevationTier.Shallows));
            var origin = world.Pose(1);
            world.StepEconomy();
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Units[0]).Domain,
                Is.EqualTo(CombatDomain.SeaSurface));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Units[1]).Domain,
                Is.EqualTo(CombatDomain.SeaSurface));
            Assert.That(world.Pose(1).Position, Is.EqualTo(origin.Position));
            Assert.That(origin.Elevation, Is.GreaterThan(world.Map.WaterY));
        }

        [Test]
        public void StartingCoreKeepsTheMineFreeAndCountsItsStorageOnce()
        {
            var seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106),
                CombatTestWorld.Funded(4, 12, 3, 175, 106)
            };
            using var world = new CombatTestWorld(seats, deposits: new[] { new int2(2, 3) });
            float2 center = world.Pose(0).Position;
            Assert.That(math.cmax(math.abs(center - new float2(10, 14))), Is.GreaterThan(10f / 3f));
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.EqualTo(1));
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(210));
            Assert.That(world.Economy[0].EnergyStorageCap, Is.EqualTo(720));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Units[1]).UnitId, Is.EqualTo(106));
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(world.Units[0]).Mass, Is.EqualTo(360));
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(world.Units[0]).IsSite, Is.False);
        }
    }
}
