using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSettlementTests
    {
        [Test, Timeout(300000)]
        public void OriginalSiriusMatchHasTheSameTimelineWithAndWithoutSettlementEvidence()
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Reinforcements);
            var expected = new List<TickDigest>();
            using (var game = new SpectatorEntryFixture(config))
            {
                while (!game.State.Finished && game.State.Tick < 5400)
                {
                    game.Step();
                    expected.Add(TickDigest.Capture(game.Manager, game.Match));
                }
            }

            var observer = new AtlasSettlementObserver();
            var actual = new List<TickDigest>();
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed);
                using var batch = BatchMatchRunner.Start(request, path);
                batch.MatchStarted += observer.Attach;
                batch.TickCompleted += observer.Observe;
                batch.TickCompleted += (manager, match) => actual.Add(TickDigest.Capture(manager, match));
                batch.Advance(5400);
                Assert.That(batch.Error, Is.Null);
                Assert.That(batch.FirstOrders, Is.Null);
            }
            finally { if (File.Exists(path)) File.Delete(path); }

            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            foreach (var index in config.GetAiControlledSeatIndices())
            {
                var row = observer.Seats[index];
                Assert.That(row.Ticks.Count, Is.EqualTo(expected.Count));
                Assert.That(row.FirstIncomeTick, Is.InRange(1u, 1800u));
                foreach (var mine in row.Mines)
                {
                    TestContext.WriteLine(FormattableString.Invariant(
                        $"seat={index} cell={mine.Cell} extractor={mine.SimId} order={mine.OrderId} accepted={mine.AcceptedTick} completed={mine.CompleteTick} income={mine.IncomeTick} mined={mine.Mass:R}"));
                    Assert.That(mine.OrderId, Is.Positive);
                    Assert.That(mine.AcceptedTick, Is.InRange(1u, mine.CompleteTick));
                    if (mine.IncomeTick > 0) Assert.That(mine.IncomeTick, Is.GreaterThan(mine.CompleteTick));
                }
                foreach (var order in row.Orders)
                {
                    double mass = order.Payments.Sum(p => (double)p.Mass);
                    double energy = order.Payments.Sum(p => (double)p.Energy);
                    TestContext.WriteLine(FormattableString.Invariant(
                        $"seat={index} factory={order.Order.ProducerId} order={order.Order.Id} product={order.Order.UnitId} accepted={order.AcceptedTick} payments={mass:R}/{energy:R} transferred={order.TransferredMass:R}/{order.TransferredEnergy:R} paid={order.PaidTick} delivered={order.DeliveryTick} entity={order.UnitSimId} state={order.Order.Status}"));
                    Assert.That(mass + order.TransferredMass, Is.EqualTo(order.Order.InvestedMass).Within(.001));
                    Assert.That(energy + order.TransferredEnergy, Is.EqualTo(order.Order.InvestedEnergy).Within(.001));
                }
                Assert.That(row.CombatDeliveries, Is.Not.Empty, $"Seat {index}");
                Assert.That(row.Mines.Sum(m => m.Mass), Is.EqualTo(row.End.TotalMassGenerated).Within(.001));
                TestContext.WriteLine($"seat={index} ticks={row.Ticks.Count} secondIncome={row.SecondIncomeTick} combat={row.CombatDeliveries.Count} firstHit={row.FirstHit} firstLoss={row.FirstLoss} firstDamage={row.FirstDamage}");
            }
        }

        [Test]
        public void RecordDamageAndLossButNeverRepeatTheLastPaymentAfterElimination()
        {
            using var game = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 3, 3, 101, 108),
                CombatTestWorld.Funded(1, 10, 3), CombatTestWorld.Funded(4, 20, 3), CombatTestWorld.Funded(5, 22, 5) },
                26, configure: unit => unit.Combat.MoveSpeed = 0);
            var manager = game.Manager;
            game.Place(game.Units[0], 6, 14);
            game.Place(game.Units[1], 14, 14);
            var observer = new AtlasSettlementObserver();
            observer.Attach(manager, game.Match);
            manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = 1, TargetUnitId = 111, ExitPosition = new float2(18, 14)
            });
            for (int tick = 1; tick <= 6; tick++)
            {
                if (tick == 2) manager.SetComponentData(game.Units[1], new Health { Current = 120 });
                if (tick == 3) game.Kill(0);
                game.StepEconomy();
                observer.Observe(manager, game.Match);
            }
            var seat = observer.Seats[0];
            Assert.That((seat.FirstHit, seat.FirstLoss, seat.EliminationTick), Is.EqualTo((2u, 3u, 3u)));
            Assert.That(seat.Ticks[2].MassSpent, Is.Positive);
            Assert.That(seat.Ticks.Skip(3).All(t => t.MassSpent == 0 && t.EnergySpent == 0), Is.True);
            Assert.That(seat.Ticks.Sum(t => t.MassSpent), Is.EqualTo(seat.Orders.Single().Order.InvestedMass).Within(.0001));
            Assert.That(seat.CombatDeliveries, Is.Empty);
        }

        [TestCase(35, 0)]
        [TestCase(0, 120)]
        public void ASecondChargeOnADeliveredOrderInvalidatesTheEvidence(int extraMass, int extraEnergy)
        {
            using var game = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 3, 3, 101, 108),
                CombatTestWorld.Funded(4, 14, 3) }, configure: unit => unit.Combat.MoveSpeed = 0);
            game.Place(game.Units[1], 14, 14);
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = 1, TargetUnitId = 111, ExitPosition = new float2(18, 14)
            });
            for (int i = 0; i < 89; i++)
            {
                game.StepEconomy();
                observer.Observe(game.Manager, game.Match);
            }
            game.StepEconomy();
            Assert.That(game.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            // Corrupt the receipt after the last settlement, before the observer reads it.
            var orders = game.Orders;
            orders.ElementAt(0).InvestedMass += extraMass;
            orders.ElementAt(0).InvestedEnergy += extraEnergy;
            Assert.Throws<InvalidOperationException>(() => observer.Observe(game.Manager, game.Match));
            Assert.That(observer.Seats[0].CombatDeliveries, Is.Empty);
        }

        [TestCase(WorkStatus.Canceled, nameof(ProductionDelivery))]
        [TestCase(WorkStatus.Canceled, nameof(WorkOrder.InvestedMass))]
        [TestCase(WorkStatus.Canceled, nameof(WorkOrder.InvestedEnergy))]
        [TestCase(WorkStatus.Canceled, nameof(WorkOrder.Status))]
        [TestCase(WorkStatus.Complete, nameof(WorkOrder.InvestedMass))]
        [TestCase(WorkStatus.Complete, nameof(WorkOrder.InvestedEnergy))]
        [TestCase(WorkStatus.Complete, nameof(WorkOrder.Status))]
        public void AFinalFactoryOrderCannotBeChangedOrDeliveredLater(WorkStatus final, string field)
        {
            using var game = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 3, 3, 101, 108, 111),
                CombatTestWorld.Funded(4, 14, 3) }, configure: unit => unit.Combat.MoveSpeed = 0);
            game.Place(game.Units[0], 6, 14);
            game.Place(game.Units[1], 14, 14);
            game.Place(game.Units[2], 10, 10);
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            for (int tick = 1; tick <= 95; tick++)
            {
                if (tick == 1 || final == WorkStatus.Canceled && tick == 16)
                    game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
                    {
                        FactorySimId = 2, NewOrderId = (uint)tick, TargetUnitId = 111,
                        ExitPosition = tick == 1 ? new float2(18, 14) : new float2(22, 14)
                    });
                game.StepEconomy();
                observer.Observe(game.Manager, game.Match);
            }
            var original = observer.Seats[0].Orders[0];
            Assert.That(original.Order.Status, Is.EqualTo(final));
            Assert.That(original.DeliveryTick, Is.EqualTo(final == WorkStatus.Canceled ? 0 : 90));
            game.StepEconomy();
            var orders = game.Orders;
            switch (field)
            {
                case nameof(ProductionDelivery):
                    // First delivery claimed for the canceled order, matching both
                    // owner and model, with an entity never seen in a delivery.
                    game.Manager.GetBuffer<ProductionDelivery>(game.Match).Add(new ProductionDelivery
                    {
                        OrderId = 1, Unit = game.Units[2],
                        SimId = game.Manager.GetComponentData<SimId>(game.Units[2]).Value
                    });
                    break;
                case nameof(WorkOrder.InvestedMass): orders.ElementAt(0).InvestedMass++; break;
                case nameof(WorkOrder.InvestedEnergy): orders.ElementAt(0).InvestedEnergy++; break;
                case nameof(WorkOrder.Status): orders.ElementAt(0).Status = WorkStatus.Active; break;
            }
            Assert.Throws<InvalidOperationException>(() => observer.Observe(game.Manager, game.Match));
        }

        [Test]
        public void FactoryPaymentRequiresAcceptanceAndAnIndependentCombatDelivery()
        {
            using var game = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 3, 3, 101, 108, 106),
                CombatTestWorld.Funded(4, 14, 3) }, configure: unit => unit.Combat.MoveSpeed = 0);
            var manager = game.Manager;
            game.Place(game.Units[0], 6, 14);
            game.Place(game.Units[1], 14, 14);
            game.Place(game.Units[2], 18, 14);
            var observer = new AtlasSettlementObserver();
            observer.Attach(manager, game.Match);
            var seat = observer.Seats[0];
            void Produce(uint id, ushort product, float2 exit, int ticks)
            {
                manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = 2, NewOrderId = id, TargetUnitId = product, ExitPosition = exit
                });
                for (int i = 0; i < ticks; i++)
                {
                    game.StepEconomy();
                    observer.Observe(manager, game.Match);
                }
            }

            Produce(1, 111, new float2(18, 14), 95);
            Assert.That(seat.Orders.Count, Is.EqualTo(1));
            Assert.That(seat.Orders[0].PaidTick, Is.EqualTo(90));
            Assert.That(seat.Orders[0].DeliveryTick, Is.Zero);
            Assert.That(seat.CombatDeliveries, Is.Empty);
            Produce(2, 111, new float2(22, 14), 1);
            Assert.That(seat.Orders[0].Order.Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(seat.Orders[1].DeliveryTick, Is.EqualTo(96));
            Assert.That(seat.Orders[1].TransferredMass, Is.EqualTo(35).Within(.001));
            Assert.That(seat.Orders[1].Payments, Is.Empty);
            Assert.That(seat.Ticks.Last().MassSpent, Is.Zero);
            Produce(3, 106, new float2(14, 10), 90);
            Produce(4, 113, new float2(14, 18), 90);
            Assert.That(seat.Orders.Count(o => o.DeliveryTick > 0), Is.EqualTo(3));
            Assert.That(seat.CombatDeliveries, Is.Empty);
            Produce(5, 111, new float2(14, 22), 45);
            Produce(6, 112, new float2(10, 10), 46);
            var delivered = seat.CombatDeliveries.Single();
            Assert.That((delivered.AcceptedTick, delivered.DeliveryTick), Is.EqualTo((322u, 366u)));
            Assert.That((delivered.Order.Id, delivered.Order.ProducerId, delivered.Order.UnitId),
                Is.EqualTo((6u, 2u, (ushort)112)));
            Assert.That(delivered.TransferredMass, Is.EqualTo(17.5).Within(.001));
            Assert.That(delivered.TransferredEnergy, Is.EqualTo(60).Within(.001));
            Assert.That(delivered.Payments.Sum(p => p.Mass), Is.EqualTo(17.5).Within(.001));
            Assert.That(delivered.Payments.Sum(p => p.Energy), Is.EqualTo(60).Within(.001));
            Assert.That(manager.GetComponentData<UnitIdentity>(game.Find(delivered.UnitSimId)).UnitId, Is.EqualTo(112));
            Assert.That(seat.Ticks.Sum(t => t.MassSpent), Is.EqualTo(140).Within(.001));
            Assert.That(seat.Ticks.Sum(t => t.EnergySpent), Is.EqualTo(480).Within(.001));

            Produce(7, 111, new float2(18, 14), 45);
            Produce(8, 111, new float2(18, 18), 46);
            var relocated = seat.Orders.Last();
            Assert.That(relocated.DeliveryTick, Is.Positive);
            Assert.That(relocated.Payments.Sum(p => p.Mass), Is.EqualTo(17.5).Within(.001));
            Assert.That(seat.CombatDeliveries.Count, Is.EqualTo(1), "Changing the exit does not start a new production round.");
        }

        [Test]
        public void ReclaimAndRebuildingOneCellDoNotCountAsASecondMine()
        {
            using var game = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 101, 106),
                CombatTestWorld.Funded(4, 12, 3) }, configure: StreamingEconomyTests.Quiet,
                deposits: new[] { new int2(2, 5), new int2(4, 3) });
            var manager = game.Manager;
            var wreck = manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage));
            manager.SetComponentData(wreck, new SimId { Value = 100 });
            manager.SetComponentData(wreck, game.Pose(1));
            manager.SetComponentData(wreck, new Wreckage { MassValue = .3f });
            manager.SetComponentData(game.Units[1], new WorkAssignment { WreckId = 100 });
            var observer = new AtlasSettlementObserver();
            observer.Attach(manager, game.Match);
            var seat = observer.Seats[0];
            void Advance()
            {
                game.StepEconomy();
                observer.Observe(manager, game.Match);
            }
            void Build(uint id, float2 site)
            {
                StreamingEconomyTests.AddOrder(game, id, WorkKind.Construction, 107, site);
                StreamingEconomyTests.Assign(game, 0, id);
                for (int i = 0; i < 91; i++) Advance();
            }

            var first = new float2(10, 22);
            Build(19, first);
            Assert.That(seat.FirstIncomeTick, Is.EqualTo(91));
            Assert.That(seat.Ticks[0].OpeningMass, Is.EqualTo(210));
            Assert.That(seat.Ticks[0].Reclaimed, Is.EqualTo(.2).Within(.00001));
            Assert.That(seat.Ticks[0].Mined, Is.Zero);
            Assert.That(seat.FirstMine.OrderId, Is.EqualTo(19));
            manager.SetComponentData(game.Find(seat.FirstMine.SimId), new Health());
            Advance();
            Build(20, first);
            Assert.That(seat.Mines.Count, Is.EqualTo(2));
            Assert.That(seat.SecondIncomeTick, Is.Zero);
            Assert.That(seat.SecondMine, Is.Null);
            Build(21, new float2(18, 14));
            var second = seat.SecondMine;
            Assert.That(second.OrderId, Is.EqualTo(21));
            Assert.That(second.Cell, Is.EqualTo(new int2(4, 3)));
            Assert.That((second.AcceptedTick, second.CompleteTick, second.IncomeTick), Is.EqualTo((184u, 273u, 274u)));
            Assert.That(seat.SecondIncomeTick, Is.EqualTo(274));
            Assert.That(second.Mass, Is.EqualTo(4d / 30).Within(.000001));
            Assert.That(seat.Mines.Sum(m => m.Mass), Is.EqualTo(game.Economy[0].TotalMassGenerated).Within(.000001));
            Assert.Throws<InvalidOperationException>(() => observer.Observe(manager, game.Match));
            Assert.That(seat.Ticks.Count, Is.EqualTo(274));
        }

        [Test]
        public void OnlyTheActualClaimantEarnsAndACompletedExtractorStartsOnTheNextTick()
        {
            var first = new int2(3, 3);
            var next = new int2(2, 5);
            using var game = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 101, 107),
                CombatTestWorld.Funded(1, 10, 3, 101, 107), CombatTestWorld.Funded(4, 22, 3),
                CombatTestWorld.Funded(5, 22, 5) }, 26,
                configure: StreamingEconomyTests.Quiet, deposits: new[] { first, next });
            game.Place(game.Units[0], 10, 14);
            game.Place(game.Units[1], 14, 14);
            game.Place(game.Units[3], 14, 14);
            game.Manager.AddBuffer<DepositSettlement>(game.Match);
            StreamingEconomyTests.AddOrder(game, 19, WorkKind.Construction, 107, new float2(10, 22));
            StreamingEconomyTests.Assign(game, 0, 19);
            game.StepEconomy(90);
            var entries = game.Manager.GetBuffer<DepositSettlement>(game.Match, true).AsNativeArray().ToArray();
            Assert.That(entries, Has.Length.EqualTo(2));
            Assert.That(entries.All(e => e.SeatIndex == 0), Is.True);
            var original = entries.Single(e => e.Cell.Equals(first));
            Assert.That(original.SimId, Is.EqualTo(2));
            Assert.That(original.Mass, Is.EqualTo(4d / 30).Within(.000001));
            var completed = entries.Single(e => e.Cell.Equals(next));
            Assert.That(completed.CompletedOrderId, Is.EqualTo(19));
            Assert.That(completed.Mass, Is.Zero);
            game.StepEconomy();
            entries = game.Manager.GetBuffer<DepositSettlement>(game.Match, true).AsNativeArray().ToArray();
            Assert.That(entries, Has.Length.EqualTo(2));
            Assert.That(entries.Single(e => e.Cell.Equals(next)).SimId, Is.EqualTo(completed.SimId));
            Assert.That(entries.Sum(e => e.Mass), Is.EqualTo(8d / 30).Within(.000001));
            Assert.That(game.Economy[1].TotalMassGenerated, Is.Zero);
        }

        [TestCase(0), TestCase(1)]
        public void ControlledOpeningLeavesOpponentsAtTheirOriginalPositions(int team)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Reinforcements);
            using var game = new SpectatorEntryFixture(config);
            var manager = game.Manager;
            using var query = manager.CreateEntityQuery(typeof(UnitSeatTeam), typeof(UnitPose));
            using var units = query.ToEntityArray(Allocator.Temp);
            var enemies = units.ToArray().Where(e => manager.GetComponentData<UnitSeatTeam>(e).TeamIndex != team)
                .ToDictionary(e => e, e => manager.GetComponentData<UnitPose>(e).Position);
            Assert.That(enemies, Is.Not.Empty);
            AtlasOpeningFixture.Isolate(manager, game.Match, config, team);
            var observer = new AtlasSettlementObserver();
            observer.Attach(manager, game.Match);
            while (!game.State.Finished && game.State.Tick < 1800)
            {
                game.Step();
                observer.Observe(manager, game.Match);
                foreach (var enemy in enemies)
                    if (manager.HasComponent<Health>(enemy.Key))
                        Assert.That(manager.GetComponentData<UnitPose>(enemy.Key).Position, Is.EqualTo(enemy.Value));
            }
            foreach (var index in config.GetAiControlledSeatIndices())
            {
                var row = observer.Seats[index];
                if (config.Seats[index].TeamIndex == team)
                {
                    Assert.That(row.FirstIncomeTick, Is.InRange(1u, 1800u));
                    Assert.That((row.FirstHit, row.FirstLoss, row.FirstShieldHit), Is.EqualTo((0u, 0u, 0u)));
                }
                else Assert.That(row.FirstDamage, Is.Zero);
            }
            foreach (var action in manager.GetBuffer<AiDoctrineEvent>(game.Match, true))
                Assert.That(config.Seats[action.SeatIndex].TeamIndex, Is.EqualTo(team));
        }

        [Test]
        public void BothOrdinaryEntriesPreserveTheOpeningAndRejectReservedVersions()
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Reinforcements);
            Assert.That(config.Validate(out var error), Is.True, error);
            using var game = new SpectatorEntryFixture(config);
            var policy = game.Manager.GetComponentData<AtlasOpeningPolicy>(game.Match);
            Assert.That(policy.Version, Is.EqualTo(config.AtlasOpening));
            Assert.That(game.Manager.HasBuffer<FactoryRetoolReceipt>(game.Match), Is.False);
            Assert.That(game.Manager.HasBuffer<ProductionDelivery>(game.Match), Is.False);
            Assert.That(game.Manager.HasBuffer<DepositSettlement>(game.Match), Is.False);
            var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed);
            using var batch = BatchMatchRunner.Start(request, Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json"));
            AtlasOpeningVersion? observed = null;
            batch.MatchStarted += (manager, match) => observed = manager.GetComponentData<AtlasOpeningPolicy>(match).Version;
            batch.Advance(1);
            Assert.That(batch.Error, Is.Null);
            Assert.That(observed, Is.EqualTo(config.AtlasOpening));
            Assert.That(batch.FirstOrders, Is.Null);
            foreach (var version in new[] { AtlasOpeningVersion.FutureAtlas, (AtlasOpeningVersion)255 })
            {
                config.AtlasOpening = version;
                Assert.That(config.Validate(out _), Is.False);
                Assert.Throws<ArgumentException>(() => new BatchMatchRequest(config, 1));
            }
        }
    }
}
