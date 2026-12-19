using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasReinforcementIntelTests
    {
        [Test]
        public void PrivateExitOfAnAlliedFactoryCannotReserveAnEmptyDeposit()
        {
            var mine = new int2(3, 7);
            var site = new float2(14, 30);
            var beside = Inspect(new float2(26, 26));
            var across = Inspect(site);
            Assert.That(beside.Any(e => e.EventKind == AiEventKind.ConstructionOrdered &&
                e.UnitId == 107 && e.Position.Equals(site)), Is.True);
            CollectionAssert.AreEqual(beside, across);

            AiDoctrineEvent[] Inspect(float2 exit)
            {
                using var world = new CombatTestWorld(new[] {
                    CombatTestWorld.Funded(0, 3, 5, 101, 109),
                    CombatTestWorld.Funded(1, 9, 5, 101, 108),
                    CombatTestWorld.Funded(4, 28, 4),
                    CombatTestWorld.Funded(5, 28, 10)
                }, 32, 15, deposits: new[] { mine });
                var factory = world.Units[3];
                world.Place(factory, 26, 30);
                // Both worlds have the same visible factory and the same busy production line.
                // Neither exit has an entity yet. Observe the decision before physical settlement.
                world.Orders.Add(new WorkOrder {
                    SeatIndex = 1, ProducerId = 4, Id = 1, UnitId = 111,
                    Kind = WorkKind.Production, Position = exit
                });
                StreamingEconomyTests.Assign(world, 3, 1);
                world.Manager.SetComponentData(factory, new UniversalFactoryState {
                    BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land, ActiveOrderId = 1
                });
                world.EnableAi(42, 0);
                world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
                var observer = new DepositExpansionTests.MineObserver();
                world.Ai.Registry.Register(observer);
                world.Ai.Update();
                Assert.That(observer.Candidates.Single().cell, Is.EqualTo(mine));
                DepositExpansionTests.CheckMineMarkers(world, mine, true);
                return world.Events;
            }
        }
    }
}
