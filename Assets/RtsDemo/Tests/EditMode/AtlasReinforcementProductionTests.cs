using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasReinforcementProductionTests
    {
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void OnlyALegalMineCanBeWaitingForFunds(bool occupied, bool cutOff)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 109, 111);
            seat.StartingMass = 34;
            var site = new int2(9, 5);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                terrain: (x, _) => new MapCell(cutOff && x >= 5 && x <= 7 ? ElevationTier.Seabed : ElevationTier.Plains),
                deposits: new[] { site });
            world.Place(world.Units[1], 14, 26);
            world.Place(world.Units[2], 38, 26);
            if (occupied) world.Place(world.Units[3], 38, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            world.StepAiFull();

            var events = world.Events;
            Assert.That(events.Any(e => e.EventKind == AiEventKind.DepositDiscovered && e.TargetCell.Equals(site)), Is.True);
            Assert.That(world.Orders.Length, Is.Zero);
            Assert.That(world.Economy[0].MassStored, Is.EqualTo(34));
            bool legal = !occupied && !cutOff;
            Assert.That(events.Any(e => e.EventKind == AiEventKind.MineAwaitingFunds), Is.EqualTo(legal));
            Assert.That(events.Any(e => e.ActorSimId == 2 && e.EventKind == AiEventKind.ObjectiveAssigned &&
                e.Objective == AiObjectiveKind.Scout), Is.EqualTo(!legal));
        }

        [Test]
        public void ANewlyOccupiedMineReleasesTravelFundsAndTheEngineerReturnsWhenItClears()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            seat.StartingMass = 35;
            var target = new int2(3, 9);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5), target });
            world.Place(world.Units[1], 14, 26);
            world.Place(world.Units[2], 10, 22);
            world.Place(world.Units[4], 10, 38);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            var row = observer.Seats[0];
            void Run(int ticks)
            {
                for (int i = 0; i < ticks; i++)
                {
                    world.StepAiFull();
                    observer.Observe(world.Manager, world.Match);
                }
            }

            Run(1);
            Assert.That(world.Manager.GetComponentData<LandOrder>(world.Units[1]).HasDestination, Is.True);
            Assert.That(row.Orders, Is.Empty);
            Assert.That(world.Events.Any(e => e.EventKind == AiEventKind.FactoryAwaitingFunds), Is.True);
            world.Place(world.Units[4], 14, 38);
            Run(120);
            var combat = row.CombatDeliveries.Single();
            Assert.That(combat.AcceptedTick, Is.InRange(2u, 31u));
            Assert.That(world.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 107), Is.False);

            world.Place(world.Units[4], 10, 38);
            Run(600);
            Assert.That(row.SecondIncomeTick, Is.InRange(122u, 721u));
            Assert.That(row.SecondMine.Cell, Is.EqualTo(target));
            Assert.That(row.SecondMine.Mass, Is.Positive);
        }

        [Test]
        public void TheIdleCheckDetectsAFullyFundedLineEvenWhenItEventuallyRestarts()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            using var activity = new AtlasFactoryActivity(world.Manager, world.Match);
            for (int i = 0; i < 450; i++)
            {
                world.StepFull();
                activity.Observe();
            }
            Assert.That(world.Orders.Length, Is.Zero);
            Assert.That(activity.LongestUnexplained(0), Is.EqualTo(450));
            world.StepAiFull();
            activity.Observe();
            Assert.That(activity.Restarts(0), Is.EqualTo(1));
            Assert.That(activity.LongestUnexplained(0), Is.EqualTo(450));
        }

        [Test]
        public void AnEmptyStockDefersALegalProductAndMiningPaysForItWithoutASecondPrompt()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            seat.StartingMass = 0;
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.Place(world.Units[2], 10, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            var row = observer.Seats[0];
            for (int i = 0; i < 360; i++)
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
                if (row.CombatDeliveries.Count != 0) break;
            }
            var wait = world.Events.FirstOrDefault(e => e.EventKind == AiEventKind.FactoryAwaitingFunds);
            Assert.That(wait.Tick, Is.InRange(1u, 15u));
            Assert.That(wait.OrderId, Is.Zero);
            Assert.That(wait.ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
            Assert.That(world.Catalog.TryGetById(wait.UnitId, out var product), Is.True);
            var cost = product.Combat.MassCost;
            Assert.That(cost, Is.GreaterThan(0));
            var funded = row.Ticks.First(t => t.OpeningMass + 3 * row.End.MassGeneration >= cost);
            var delivery = row.CombatDeliveries.Single();
            Assert.That(delivery.AcceptedTick, Is.InRange(funded.Tick, funded.Tick + 30), "重新有能力付款后应恢复生产");
            Assert.That(delivery.Order.ProducerId, Is.EqualTo(wait.ActorSimId));
            Assert.That(delivery.Order.UnitId, Is.EqualTo(wait.UnitId));
            Assert.That(delivery.Payments.Sum(p => p.Mass), Is.EqualTo(cost).Within(.001));
            Assert.That(row.End.TotalMassGenerated, Is.GreaterThanOrEqualTo(cost));
            Assert.That(row.End.TotalMassReclaimed, Is.Zero);
        }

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
