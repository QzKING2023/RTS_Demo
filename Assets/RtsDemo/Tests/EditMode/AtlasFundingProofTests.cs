using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFundingProofTests
    {
        [Test]
        public void ProductionOverlappingTheFirstRoundDoesNotCountAsTheNextRound()
        {
            var seat = new AtlasSeatTimeline { SecondIncomeTick = 1, FirstShieldHit = 8 };
            seat.SecondMine = new AtlasMineTimeline();
            for (uint tick = 1; tick <= 9; ++tick)
                seat.Ticks.Add(new AtlasSettlementTick { Tick = tick });
            var prior = new FactoryOrderOutcome { AcceptedTick = 1, DeliveryTick = 3 };
            var first = new FactoryOrderOutcome { AcceptedTick = 2, DeliveryTick = 4 };
            var overlap = new FactoryOrderOutcome { AcceptedTick = 4, DeliveryTick = 5 };
            var next = new FactoryOrderOutcome { AcceptedTick = 6, DeliveryTick = 8 };
            seat.CombatDeliveries.AddRange(new[] { prior, first, overlap, next });
            var match = new AtlasSettlementObserver();
            match.Seats.Add(0, seat);
            var live = new AtlasReinforcementEvidence(match, 0, false);
            Assert.That(live.First, Is.SameAs(first));
            Assert.That(live.Second, Is.SameAs(next));
            var controlled = new AtlasReinforcementEvidence(match, 0, true);
            Assert.That(controlled.Through, Is.EqualTo(7));
            Assert.That(controlled.First, Is.SameAs(first));
            Assert.That(controlled.Second, Is.Null);
            match.Seats.Add(1, new AtlasSeatTimeline { FirstLoss = 4 });
            Assert.That(new AtlasReinforcementEvidence(match, 0, true).First, Is.Null);
            match.Seats.Add(4, new AtlasSeatTimeline { TeamIndex = 1, FirstDamage = 3, FirstLoss = 1 });
            Assert.That(new AtlasReinforcementEvidence(match, 0, true).Through, Is.EqualTo(2));
            Assert.That(new AtlasReinforcementEvidence(match, 0, false).Second, Is.SameAs(next));
        }

        [Test]
        public void StockReclaimOrLaterDepositsCanEachExplainTheWholePayment()
        {
            var seat = new AtlasSeatTimeline { SecondIncomeTick = 1 };
            seat.SecondMine = new AtlasMineTimeline { Cell = new int2(1, 1) };
            seat.Mines.Add(seat.SecondMine);
            seat.SecondMine.Income.Add((2, 3));
            seat.Ticks.Add(new AtlasSettlementTick { Tick = 1 });
            seat.Ticks.Add(default);
            var order = new FactoryOrderOutcome { AcceptedTick = 2, DeliveryTick = 3 };
            order.Payments.Add(new OrderPayment { Tick = 2, Mass = 3 });
            seat.CombatDeliveries.Add(order);
            seat.Ticks.Add(new AtlasSettlementTick { Tick = 3 });
            seat.Ticks[1] = new AtlasSettlementTick { Tick = 2, Mined = 3, OpeningMass = 3 };
            Assert.That(AtlasFundingProof.Measure(seat, 3).Minimum, Is.Zero);
            seat.Ticks[1] = new AtlasSettlementTick { Tick = 2, Mined = 3, Reclaimed = 3 };
            Assert.That(AtlasFundingProof.Measure(seat, 3).Minimum, Is.Zero);
            seat.Ticks[1] = new AtlasSettlementTick { Tick = 2, Mined = 6 };
            Assert.That(AtlasFundingProof.Measure(seat, 3).Minimum, Is.Zero);
            seat.Ticks[1] = new AtlasSettlementTick { Tick = 2, Mined = 3 };
            Assert.That(AtlasFundingProof.Measure(seat, 2).Minimum, Is.Zero, "Delivery is outside the observation.");
            Assert.That(AtlasFundingProof.Measure(seat, 3).Minimum, Is.EqualTo(3));
            order.AcceptedTick = 1;
            Assert.That(AtlasFundingProof.Measure(seat, 3).Minimum, Is.Zero, "Order predates the new income.");
        }

        [Test]
        public void OnlyNewPaymentsThatCannotComeFromOtherSourcesCount()
        {
            // The first two ticks fund other work. At tick 3 there are 2 units left.
            // Of 11 paid, at most 2 + 3 from other mines + 1 reclaimed are independent
            // of the second deposit. The remaining 5 must come from that deposit.
            var seat = new AtlasSeatTimeline { SecondIncomeTick = 1 };
            var mine = new AtlasMineTimeline { Cell = new int2(1, 2) };
            seat.Mines.Add(mine);
            seat.SecondMine = mine;
            AddTick(1, 30, 2, 1, 0);
            AddTick(2, 27, 2, 1, 0);
            AddTick(3, 2, 3, 1, 1);
            AddTick(4, 1, 3, 2, 0);
            var tank = new FactoryOrderOutcome
            {
                Order = new WorkOrder { Id = 8 }, AcceptedTick = 2, DeliveryTick = 4, TransferredMass = 24
            };
            tank.Payments.Add(new OrderPayment { Tick = 3, Mass = 6 });
            tank.Payments.Add(new OrderPayment { Tick = 4, Mass = 5 });
            seat.CombatDeliveries.Add(tank);
            // An older order on a parallel line also pays during the chosen
            // interval. Its charge must be zero in the supporting order ledger.
            var earlier = new FactoryOrderOutcome
            {
                Order = new WorkOrder { Id = 7 }, AcceptedTick = 1, DeliveryTick = 4
            };
            earlier.Payments.Add(new OrderPayment { Tick = 4, Mass = 1 });
            seat.CombatDeliveries.Add(earlier);
            var proof = AtlasFundingProof.Measure(seat, 4);
            Assert.That((proof.Start, proof.End, proof.Delivered), Is.EqualTo((3u, 4u, 4u)));
            Assert.That(proof.Paid, Is.EqualTo(11));
            Assert.That(proof.OtherMines, Is.EqualTo(3));
            Assert.That(proof.Reclaimed, Is.EqualTo(1));
            Assert.That(proof.FromSecond, Is.EqualTo(6));
            Assert.That(proof.Opening, Is.EqualTo(2));
            Assert.That(proof.Minimum, Is.EqualTo(5));
            Assert.That(proof.Orders, Is.EqualTo("8"));
            Assert.That(proof.ChargeFor(tank), Is.EqualTo(11));
            Assert.That(proof.ChargeFor(earlier), Is.Zero);

            void AddTick(uint tick, double opening, double second, double other, double reclaimed)
            {
                mine.Income.Add((tick, second));
                seat.Ticks.Add(new AtlasSettlementTick
                {
                    Tick = tick, OpeningMass = opening, Mined = second + other, Reclaimed = reclaimed
                });
            }
        }
    }
}
