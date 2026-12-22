using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    [TestFixture(AtlasOpeningVersion.Reinforcements)]
    [TestFixture(AtlasOpeningVersion.Encounters)]
    public class AtlasReinforcementIntelTests
    {
        readonly AtlasOpeningVersion opening;
        public AtlasReinforcementIntelTests(AtlasOpeningVersion opening) => this.opening = opening;

        public enum PrivateFact { HiddenGarrison, LostOccupation, TeammateExit }

        [Test]
        public void UnobservedChangesPreserveFactoryOptionsRankingAndExecution([Values] PrivateFact change)
        {
            var original = Inspect(false);
            var altered = Inspect(true);
            CollectionAssert.AreEqual(original.events, altered.events);
            Assert.That(original.seat.Decisions.Count, Is.EqualTo(2));
            Assert.That(original.seat.Decisions.First().Candidates.Count(x => x.Action == AtlasFactoryAction.Produce),
                Is.GreaterThan(1));
            Assert.That(original.seat.Decisions.First().Outcome, Is.Not.Null);
            AtlasReinforcementParityTests.CheckDecisions(original.seat, altered.seat);

            (AiDoctrineEvent[] events, AtlasSeatTimeline seat) Inspect(bool alter)
            {
                var known = new int2(3, 7);
                var remote = new int2(24, 5);
                using var game = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 9, 7, 101, 106, 109, 109, 109, 108),
                    CombatTestWorld.Funded(1, 14, 7, 101, 108), CombatTestWorld.Funded(4, 34, 7),
                    CombatTestWorld.Funded(5, 34, 12, 101, 109)
                }, 40, 16, deposits: new[] { known, remote }, configure: u => u.Combat.RadarRange = 0);
                if (alter && change == PrivateFact.HiddenGarrison) game.Place(game.Units.Last(), 98, 22);
                game.Place(game.Units[1], 30, 30);
                game.Place(game.Units[2], 14, 34);
                game.Place(game.Units[5], 46, 30);
                game.Place(game.Units[7], 50, 30);
                game.Orders.Add(new WorkOrder
                {
                    Id = 1, SeatIndex = 1, ProducerId = 8, Kind = WorkKind.Production, UnitId = 111,
                    Position = alter && change == PrivateFact.TeammateExit ? new float2(46, 26) : new float2(54, 30)
                });
                game.Manager.SetComponentData(game.Units[7], new UniversalFactoryState
                    { ActiveOrderId = 1, BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
                StreamingEconomyTests.Assign(game, 7, 1);
                game.EnableAi(42, 0);
                game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = opening });
                var observer = new AtlasSettlementObserver();
                observer.Attach(game.Manager, game.Match);
                for (int tick = 1; tick <= 16; tick++)
                {
                    if (tick == 2)
                    {
                        game.Place(game.Units[2], 38, 26);
                        if (alter && change == PrivateFact.LostOccupation) game.Place(game.Units.Last(), 14, 30);
                    }
                    game.StepAiFull();
                    observer.Observe(game.Manager, game.Match);
                }
                Assert.That(game.Manager.GetComponentData<TeamIntel>(game.Units.Last()).Team0.Mask, Is.EqualTo(IntelMask.None));
                DepositExpansionTests.CheckMineMarkers(game, known, true);
                DepositExpansionTests.CheckMineMarkers(game, remote, true);
                return (game.Events, observer.Seats[0]);
            }
        }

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
                world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = opening });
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
