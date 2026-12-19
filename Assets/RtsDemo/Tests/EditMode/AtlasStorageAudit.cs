using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    // Separately audit each single-precision storage write. Accumulated payments
    // and receipts use doubles, so their difference need not equal the stored float.
    internal static class AtlasStorageAudit
    {
        internal static void Check(AtlasSeatTimeline seat)
        {
            double massDelta = 0, energyDelta = 0;
            foreach (var t in seat.Ticks)
            {
                massDelta += Reconcile(t.Tick, false, t.OpeningMass, t.MassCap, t.Mined, t.Reclaimed,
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
            Assert.That(seat.Mines.Sum(m => m.Mass), Is.EqualTo(e.TotalMassGenerated).Within(.001));
            Assert.That(mass + massDelta, Is.EqualTo(e.MassStored).Within(.00001));
            Assert.That(energy + energyDelta, Is.EqualTo(e.EnergyStored).Within(.00001));
        }

        // Mono can retain more precision in local intermediate values than the Burst settlement.
        // A round trip through the bits forces a binary32 write at each arithmetic boundary.
        static float Single(float value) => math.asfloat(math.asuint(value));

        internal static double Reconcile(uint tick, bool energy, double opening, float cap, double income,
            double reclaimed, double spent, double overflow, double stored)
        {
            // Reduced power capacity discards excess before generation. Mass is capped after work.
            float carry = energy ? Math.Min((float)opening, cap) : (float)opening;
            float received = Single(carry + (float)income);
            float balance = Single(Single(received + (float)reclaimed) - (float)spent);
            float expected = Math.Min(cap, Math.Max(0, balance));
            double excess = (double)Single((float)opening - carry) + Math.Max(0, Single(balance - cap));
            if (stored != expected || Math.Abs(excess - overflow) > .0000001)
                Assert.Fail(Invariant($"tick={tick} energy={energy} opening={opening:R} cap={cap:R} income={income:R}+{reclaimed:R} spent={spent:R} received={received:R} expected={expected:R} stored={stored:R} excess={excess:R} overflow={overflow:R}"));
            // Neither the reported closing stock nor reported overflow is used to estimate roundoff.
            return expected + excess - (opening + income + reclaimed - spent);
        }
    }

    public class AtlasStorageAuditTests
    {
        [Test]
        public void EachSinglePrecisionWriteMattersAtTheFirstGenerationTick()
        {
            var delta = AtlasStorageAudit.Reconcile(91, true, 600.001953125, 720, 12 * (1f / 30), 0,
                1.33333337f, 0, 599.06866455078125);
            Assert.That(delta, Is.GreaterThan(0));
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
