using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    internal sealed class AtlasReinforcementEvidence
    {
        public readonly FactoryOrderOutcome First, Second;
        public readonly AtlasFundingProof Proof;
        public readonly uint Through, FirstEnemyDamage;
        readonly AtlasSeatTimeline row;

        public AtlasReinforcementEvidence(AtlasSettlementObserver match, byte seat, bool beforeDamage)
        {
            row = match.Seats[seat];
            Through = (uint)row.Ticks.Count;
            FirstEnemyDamage = match.Seats.Values.Where(s => s.TeamIndex != row.TeamIndex)
                .Select(s => s.FirstDamage).Where(t => t > 0).DefaultIfEmpty().Min();
            if (beforeDamage)
            {
                uint firstInterruption = match.Seats.Values.Where(s => s.TeamIndex == row.TeamIndex)
                    .SelectMany(s => new[] { s.FirstHit, s.FirstShieldHit, s.FirstLoss, s.EliminationTick })
                    .Append(FirstEnemyDamage).Where(t => t > 0).DefaultIfEmpty(Through + 1).Min();
                Through = firstInterruption - 1;
            }
            if (row.SecondIncomeTick == 0 || row.SecondIncomeTick >= Through) return;
            First = row.CombatDeliveries.FirstOrDefault(o =>
                o.AcceptedTick > row.SecondIncomeTick && o.DeliveryTick <= Through);
            if (First == null) return;
            Second = row.CombatDeliveries.FirstOrDefault(o =>
                o.AcceptedTick > First.DeliveryTick && o.DeliveryTick <= Through);
            Proof = AtlasFundingProof.Measure(row, Through);
        }

        public void CheckSettlement()
        {
            var e = row.End;
            var start = row.Ticks[0];
            Assert.That(row.Mines.Sum(m => m.Mass), Is.EqualTo(e.TotalMassMined).Within(.001));
            // Retool losses refer to amounts spent earlier. Only overflow is taken
            // out of storage on top of the stream of actual charges.
            Assert.That(start.OpeningMass + e.TotalMassAcquired - e.TotalMassOverflowLoss -
                row.Ticks.Sum(t => t.MassSpent), Is.EqualTo(e.MassStored).Within(.05));
            Assert.That(start.OpeningEnergy + e.TotalEnergyGenerated - e.TotalEnergyOverflowLoss -
                row.Ticks.Sum(t => t.EnergySpent), Is.EqualTo(e.EnergyStored).Within(.25));
            CheckPayments();
        }

        public void CheckPayments()
        {
            foreach (var order in row.Orders)
            {
                Assert.That(order.TransferredMass + order.Payments.Sum(p => (double)p.Mass),
                    Is.EqualTo(order.Order.InvestedMass).Within(.001));
                Assert.That(order.TransferredEnergy + order.Payments.Sum(p => (double)p.Energy),
                    Is.EqualTo(order.Order.InvestedEnergy).Within(.001));
            }
            foreach (var order in row.CombatDeliveries)
            {
                Assert.That(order.Payments[0].Tick, Is.InRange(order.AcceptedTick, order.PaidTick));
                Assert.That(order.PaidTick, Is.InRange(1u, order.DeliveryTick));
                Assert.That(order.UnitSimId, Is.Positive);
            }
            Assert.That(Proof.Minimum, Is.LessThanOrEqualTo(Proof.FromSecond + .05));
        }

        const string Header = "map,seed,version,isolatedTeam,seat,lastTick,finished,through," +
            "firstOrder,firstX,firstZ,firstComplete,firstIncome,firstMined," +
            "secondOrder,secondX,secondZ,secondComplete,secondIncome,secondMined,concurrent," +
            "factory1,order1,unit1,accepted1,firstPayment1,paid1,delivered1,entity1,mass1,energy1," +
            "factory2,order2,unit2,accepted2,firstPayment2,paid2,delivered2,entity2,mass2,energy2," +
            "proofFrom,proofTo,proofDelivered,opening,combatPaid,otherMines,reclaimed,secondMine,minimum,proofOrders," +
            "firstDamageDealt,firstEnemyDamage,firstHealthDrop,firstShieldHit,firstLoss,eliminated,energyStallTicks,massStallTicks," +
            "mined,totalReclaimed,massSpent,energyGenerated,energySpent,massOverflow,energyOverflow," +
            "massRetoolLoss,energyRetoolLoss,massLeft,energyLeft,proofNonMining,coreMass,fabricated,generatedMass";

        public void Write(MatchLaunchConfig config, int team, MatchState state)
        {
            var e = row.End;
            var key = $"{config.MapPreset},{config.Seed},{config.AtlasOpening},{team},{e.SeatIndex}";
            var p = Proof;
            var decisions = row.Decisions;
            TestContext.WriteLine("factoryDecisionHeader,map,seed,version,isolatedTeam,seat,decisions,wait,keep,recovery,noCandidates,submitted,accepted,rejected,delivered");
            TestContext.WriteLine($"factoryDecision,{key},{decisions.Count}," +
                $"{decisions.Count(d => d.Decision.Choice.Action == AtlasFactoryAction.Wait)}," +
                $"{decisions.Count(d => d.Decision.Choice.Action == AtlasFactoryAction.Keep)}," +
                $"{decisions.Count(d => d.Decision.Task is AtlasFactoryTask.PowerRecovery or AtlasFactoryTask.PausedConsumers)}," +
                $"{decisions.Count(d => d.Decision.Task is AtlasFactoryTask.NoCandidates or AtlasFactoryTask.Queued or AtlasFactoryTask.Occupied)}," +
                $"{decisions.Count(d => d.Decision.CommandIndex >= 0)},{decisions.Count(d => d.Outcome != null)}," +
                $"{decisions.Count(d => d.Receipt.HasValue && d.Receipt.Value.Rejection != FactoryRetoolRejection.None)}," +
                $"{decisions.Count(d => d.Outcome?.DeliveryTick > 0)}");
            TestContext.WriteLine("reinforcementHeader," + Header);
            TestContext.WriteLine($"reinforcement,{key},{state.Tick},{state.Finished},{Through}," +
                $"{Mine(row.FirstMine)},{Mine(row.SecondMine)},{row.SecondIncomeTick}," +
                $"{Round(First)},{Round(Second)},{p.Start},{p.End},{p.Delivered}," +
                Invariant($"{p.Opening:F6},{p.Paid:F6},{p.OtherMines:F6},{p.Reclaimed:F6},{p.FromSecond:F6},{p.Minimum:F6},{p.Orders},") +
                $"{row.FirstDamage},{FirstEnemyDamage},{row.FirstHit},{row.FirstShieldHit},{row.FirstLoss},{row.EliminationTick},{e.EnergyStallTicks},{e.MassStallTicks}," +
                Invariant($"{e.TotalMassMined:F6},{e.TotalMassReclaimed:F6},{row.Ticks.Sum(t => t.MassSpent):F6},{e.TotalEnergyGenerated:F6},{row.Ticks.Sum(t => t.EnergySpent):F6},") +
                Invariant($"{e.TotalMassOverflowLoss:F6},{e.TotalEnergyOverflowLoss:F6},{e.TotalMassRetoolLoss:F6},{e.TotalEnergyRetoolLoss:F6},{e.MassStored:F6},{e.EnergyStored:F6},{p.NonMining:F6},{e.TotalCoreMass:F6},{e.TotalMassFabricated:F6},{e.TotalMassGenerated:F6}"));
            foreach (var order in row.CombatDeliveries)
            {
                var paid = p.ChargeFor(order);
                TestContext.WriteLine(Invariant($"combatDelivery,{key},{Round(order)},{order.TransferredMass:F6},{order.TransferredEnergy:F6},{paid:F6}"));
            }
        }

        static string Mine(AtlasMineTimeline mine) => mine == null ? "0,0,0,0,0,0" :
            Invariant($"{mine.OrderId},{mine.Site.x},{mine.Site.y},{mine.CompleteTick},{mine.IncomeTick},{mine.Mass:F6}");

        static string Round(FactoryOrderOutcome o) => o == null ? "0,0,0,0,0,0,0,0,0,0" :
            $"{o.Order.ProducerId},{o.Order.Id},{o.Order.UnitId},{o.AcceptedTick},{o.Payments[0].Tick},{o.PaidTick},{o.DeliveryTick},{o.UnitSimId}," +
            Invariant($"{o.Payments.Sum(x => (double)x.Mass):F6},{o.Payments.Sum(x => (double)x.Energy):F6}");
    }
}
