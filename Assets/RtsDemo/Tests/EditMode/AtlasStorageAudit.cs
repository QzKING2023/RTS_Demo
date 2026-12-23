using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Simulation;
using Unity.Mathematics;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    // 单独核对每刻的库存和溢出，不允许两个错误互相抵消。
    internal static class AtlasStorageAudit
    {
        internal static void Check(AtlasSeatTimeline seat)
        {
            double massDelta = 0, energyDelta = 0;
            foreach (var t in seat.Ticks)
            {
                massDelta += Reconcile(t.Tick, false, t.OpeningMass, t.SettledMassCap, t.MassCap, t.GeneratedMass, t.Reclaimed,
                    t.MassSpent, t.MassOverflow, t.MassStored);
                energyDelta += Reconcile(t.Tick, true, t.OpeningEnergy, t.SettledEnergyCap, t.EnergyCap, t.GeneratedEnergy, 0,
                    t.EnergySpent, t.EnergyOverflow, t.EnergyStored);
            }
            var start = seat.Ticks[0];
            var e = seat.End;
            double mass = start.OpeningMass + e.TotalMassAcquired - e.TotalMassOverflowLoss - seat.Ticks.Sum(t => t.MassSpent);
            double energy = start.OpeningEnergy + e.TotalEnergyGenerated - e.TotalEnergyOverflowLoss - seat.Ticks.Sum(t => t.EnergySpent);
            TestContext.WriteLine(Invariant(
                $"storage,{e.SeatIndex},{seat.Ticks.Count},{mass:R},{massDelta:R},{e.MassStored:R},{energy:R},{energyDelta:R},{e.EnergyStored:R}"));
            Assert.That(seat.Mines.Sum(m => m.Mass), Is.EqualTo(e.TotalMassMined).Within(.001));
            Assert.That(mass + massDelta, Is.EqualTo(e.MassStored).Within(.00001));
            Assert.That(energy + energyDelta, Is.EqualTo(e.EnergyStored).Within(.00001));
        }

        internal static double Reconcile(uint tick, bool energy, double opening, float cap, double income,
            double reclaimed, double spent, double overflow, double stored) =>
            Reconcile(tick, energy, opening, cap, cap, income, reclaimed, spent, overflow, stored);

        internal static double Reconcile(uint tick, bool energy, double opening, float settledCap, float closingCap,
            double income, double reclaimed, double spent, double overflow, double stored)
        {
            // 结算前先裁掉超出容量的库存，按双精度计算净变化与溢出，写入库存时才取单精度。
            double carry = Math.Min(opening, settledCap);
            double balance = carry + (income + reclaimed - spent);
            float settled = (float)Math.Min(settledCap, Math.Max(0, balance));
            double excess = opening - carry + Math.Max(0, balance - settledCap);
            // 竣工扩容不能追回已溢出的资源。战斗缩容按结算后实际写入的单精度库存再次裁切。
            float expected = Math.Min(settled, closingCap);
            excess += Math.Max(0, (double)settled - closingCap);
            if (stored != expected || !(Math.Abs(excess - overflow) <= .0000001))
                Assert.Fail(Invariant($"tick={tick} energy={energy} opening={opening:R} settledCap={settledCap:R} closingCap={closingCap:R} income={income:R}+{reclaimed:R} spent={spent:R} balance={balance:R} settled={settled:R} expected={expected:R} stored={stored:R} excess={excess:R} overflow={overflow:R}"));
            // Neither the reported closing stock nor reported overflow is used to estimate roundoff.
            return expected + excess - (opening + income + reclaimed - spent);
        }
    }

    public class AtlasStorageAuditTests
    {
        [Test]
        public void ExpansionKeepsOverflowFromSettlement()
        {
            double Audit(double stored, double overflow) => AtlasStorageAudit.Reconcile(3310, true, 1560, 1560, 1680,
                2.9333333969116211, 0, 2.4717655181884766, overflow, stored);

            Assert.That(Audit(1560, 0.46156787872314453), Is.Zero);
            Assert.Throws<AssertionException>(() => Audit(1560.46155f, 0));
        }

        [Test]
        public void DestructionAddsClosingLossToSettlementOverflow()
        {
            double Audit(double stored, double overflow) =>
                AtlasStorageAudit.Reconcile(2, false, 608, 610, 210, 4, 3, 2, overflow, stored);

            // 结算时溢出 3，随后物质仓被毁，再损失 400。
            Assert.That(Audit(210, 403), Is.Zero);
            Assert.Throws<AssertionException>(() => Audit(210, 400));
            Assert.Throws<AssertionException>(() => Audit(610, 3));
            Assert.Throws<AssertionException>(() => Audit(209, 404));

            // 结算时尚未满仓，刻末损失必须从已舍入的库存计算。
            double roundedLoss = (double)(float)600.1 - 210;
            AtlasStorageAudit.Reconcile(3, false, 600, 610, 210, .1, 0, 0, roundedLoss, 210);
            Assert.Throws<AssertionException>(() =>
                AtlasStorageAudit.Reconcile(3, false, 600, 610, 210, .1, 0, 0, 390.1, 210));
        }

        [Test]
        public void GeneratorCompletionRecordsBothCapsOnFirstTick()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106), CombatTestWorld.Funded(4, 13, 3)
            }, configure: unit =>
            {
                // 仅在夹具中让发电厂一刻竣工，且耗电低于核心基地当刻的产量。
                if (unit.UnitId != 109) return;
                unit.Combat.BuildTime = .01f;
                unit.Combat.EnergyCost = .05f;
            });
            game.Place(game.Units[1], 14, 10);
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            game.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 2, Kind = WorkKind.Construction, UnitId = 109, Position = new float2(18, 10)
            });
            StreamingEconomyTests.Assign(game, 1, 1);
            game.StepEconomy();
            observer.Observe(game.Manager, game.Match);

            Assert.That(game.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            var seat = observer.Seats[0];
            var tick = seat.Ticks.Single();
            Assert.That(tick.SettledEnergyCap, Is.EqualTo(720));
            Assert.That(tick.EnergyCap, Is.EqualTo(840));
            Assert.That(tick.EnergyStored, Is.EqualTo(720));
            Assert.That(tick.EnergyOverflow, Is.Positive);
            AtlasStorageAudit.Check(seat);
        }

        [Test]
        public void EliminationKeepsAuditConsistentThroughSubsequentTicks()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 3, 175), CombatTestWorld.Funded(1, 12, 12, 175),
                CombatTestWorld.Funded(4, 10, 3, 175, 111), CombatTestWorld.Funded(5, 16, 12, 175)
            }, width: 24, height: 16);
            game.Place(game.Units[3], 24, 14);
            game.Manager.SetComponentData(game.Units[0], new Health { Current = 1 });
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            for (int tick = 1; tick <= 60; tick++)
            {
                game.StepEconomy();
                observer.Observe(game.Manager, game.Match);
                if (observer.Seats[0].EliminationTick > 0 && tick >= observer.Seats[0].EliminationTick + 2) break;
            }

            var seat = observer.Seats[0];
            uint elim = seat.EliminationTick;
            Assert.That(elim, Is.Positive);
            Assert.That(seat.Ticks[(int)elim - 1].SettledEnergyCap, Is.EqualTo(720));
            Assert.That(seat.Ticks[(int)elim - 1].EnergyCap, Is.Zero);
            Assert.That(seat.Ticks[(int)elim].SettledEnergyCap, Is.Zero);
            Assert.That(seat.Ticks[(int)elim].EnergyCap, Is.Zero);
            AtlasStorageAudit.Check(seat);
        }

        [Test]
        public void EliminationWithActiveSpendKeepsAuditConsistent()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 3, 175, 174), CombatTestWorld.Funded(1, 12, 12, 175),
                CombatTestWorld.Funded(4, 10, 3, 175, 111), CombatTestWorld.Funded(5, 16, 12, 175)
            }, width: 24, height: 16);
            // 把质量制造厂放在远处，让轻型坦克先击毁核心基地。
            game.Place(game.Units[1], 14, 46);
            game.Place(game.Units[4], 24, 14);
            game.Manager.SetComponentData(game.Units[0], new Health { Current = 1 });
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            var seat = observer.Seats[0];
            for (int tick = 1; tick <= 60 && seat.EliminationTick == 0; tick++)
            {
                game.StepEconomy();
                observer.Observe(game.Manager, game.Match);
            }

            uint elim = seat.EliminationTick;
            Assert.That(elim, Is.Positive);
            Assert.That(game.Economy[0].MassSpent, Is.Zero);
            Assert.That(game.Economy[0].EnergySpent, Is.Zero);
            Assert.That(seat.Ticks[(int)elim - 1].EnergySpent, Is.Positive);
            AtlasStorageAudit.Check(seat);

            for (int i = 0; i < 2; i++)
            {
                game.StepEconomy();
                observer.Observe(game.Manager, game.Match);
                Assert.That(seat.Ticks[(int)elim + i].EnergySpent, Is.Zero);
                AtlasStorageAudit.Check(seat);
            }
        }

        [Test]
        public void StorageRoundsOnlyAfterNetChange()
        {
            var delta = AtlasStorageAudit.Reconcile(91, true, 600.001953125, 720, 12 * (1f / 30), 0,
                1.33333337f, 0, (float)(600.001953125 + ((double)(12 * (1f / 30)) - 1.33333337f)));
            Assert.That(Math.Abs(delta), Is.LessThan(.000031));
        }

        [Test]
        public void OverflowAndStorageMustBothMatchEvenWhenErrorsCancelInTheTotal()
        {
            Assert.That(AtlasStorageAudit.Reconcile(1, true, 20, 15, 3, 0, 1, 7, 15), Is.Zero);
            Assert.Throws<AssertionException>(() => AtlasStorageAudit.Reconcile(1, true, 20, 15, 3, 0, 1, 8, 14));
            Assert.Throws<AssertionException>(() => AtlasStorageAudit.Reconcile(2, false, 10, 40, 2, 1, 3, 0, 10.001));
            Assert.Throws<AssertionException>(() => AtlasStorageAudit.Reconcile(3, false, 10, 10, 2, 1, 0, 2.99, 10));
        }
    }
}
