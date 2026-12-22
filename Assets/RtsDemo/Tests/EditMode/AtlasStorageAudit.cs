using System;
using System.Linq;
using NUnit.Framework;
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
                massDelta += Reconcile(t.Tick, false, t.OpeningMass, t.MassCap, t.GeneratedMass, t.Reclaimed,
                    t.MassSpent, t.MassOverflow, t.MassStored);
                energyDelta += Reconcile(t.Tick, true, t.OpeningEnergy, t.EnergyCap, t.GeneratedEnergy, 0,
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
            double reclaimed, double spent, double overflow, double stored)
        {
            // 结算前先裁掉超出容量的库存，按双精度计算净变化与溢出，写入库存时才取单精度。
            double carry = Math.Min(opening, cap);
            double balance = carry + (income + reclaimed - spent);
            float expected = (float)Math.Min(cap, Math.Max(0, balance));
            double excess = opening - carry + Math.Max(0, balance - cap);
            if (stored != expected || Math.Abs(excess - overflow) > .0000001)
                Assert.Fail(Invariant($"tick={tick} energy={energy} opening={opening:R} cap={cap:R} income={income:R}+{reclaimed:R} spent={spent:R} balance={balance:R} expected={expected:R} stored={stored:R} excess={excess:R} overflow={overflow:R}"));
            // Neither the reported closing stock nor reported overflow is used to estimate roundoff.
            return expected + excess - (opening + income + reclaimed - spent);
        }
    }

    public class AtlasStorageAuditTests
    {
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
