using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasBaseEconomyTests
    {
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
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.One);
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(210));
            Assert.That(world.Economy[0].EnergyStorageCap, Is.EqualTo(720));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Units[1]).UnitId, Is.EqualTo(106));
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(world.Units[0]).Mass, Is.EqualTo(360));
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(world.Units[0]).IsSite, Is.False);
        }
    }
}
