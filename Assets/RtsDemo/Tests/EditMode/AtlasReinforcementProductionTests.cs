using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasReinforcementProductionTests
    {
        [Test]
        public void AnExistingScoutLetsTheFactoryReinforceTheFightingForce()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            for (int i = 0; i < 120; i++)
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
            }
            var row = observer.Seats[0];
            Assert.That(row.Orders, Is.Not.Empty);
            Assert.That(row.CombatDeliveries, Does.Contain(row.Orders.First()));
        }
    }
}
