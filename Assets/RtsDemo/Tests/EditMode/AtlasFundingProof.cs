using System;
using System.Linq;
using RtsDemo.AI;

namespace RtsDemo.Tests
{
    internal struct AtlasFundingProof
    {
        public uint Start, End, Delivered;
        public double Opening, Paid, FromSecond, OtherMines, NonMining, Reclaimed;
        uint[] orderIds;
        public readonly string Orders => orderIds == null ? string.Empty : string.Join("+", orderIds);
        public readonly double Minimum => Paid - Opening - OtherMines - NonMining - Reclaimed;

        public readonly double ChargeFor(FactoryOrderOutcome order)
        {
            if (orderIds == null || !orderIds.Contains(order.Order.Id)) return 0;
            double amount = 0;
            foreach (var payment in order.Payments)
                if (payment.Tick >= Start && payment.Tick <= End) amount += payment.Mass;
            return amount;
        }

        // Use only newly paid mass on actual deliveries. Even an overflow, or income
        // already used for construction, is allowed to pay the army in this lower bound.
        public static AtlasFundingProof Measure(AtlasSeatTimeline seat, uint through)
        {
            if (seat.SecondIncomeTick == 0 || through <= seat.SecondIncomeTick) return default;
            var delivered = seat.CombatDeliveries
                .Where(o => o.AcceptedTick > seat.SecondIncomeTick && o.DeliveryTick <= through).ToArray();
            var paid = new double[through + 1];
            foreach (var order in delivered)
                foreach (var payment in order.Payments)
                    paid[payment.Tick] += payment.Mass;
            var second = new double[through + 1];
            foreach (var mine in seat.Mines.Where(m => m.Cell.Equals(seat.SecondMine.Cell)))
                foreach (var entry in mine.Income)
                    if (entry.Tick <= through) second[entry.Tick] += entry.Mass;

            // An interval's deficit is the change in cumulative payments less all
            // alternative income, minus the full stock just before its first tick.
            double net = 0, lowest = double.PositiveInfinity;
            var best = new AtlasFundingProof();
            var window = new AtlasFundingProof();
            for (uint tick = seat.SecondIncomeTick + 1; tick <= through; tick++)
            {
                var row = seat.Ticks[(int)tick - 1];
                if (net + row.OpeningMass < lowest)
                {
                    lowest = net + row.OpeningMass;
                    window = new AtlasFundingProof { Start = tick, Opening = row.OpeningMass };
                }
                double other = Math.Max(0, row.Mined - second[tick]);
                double nonMining = row.CoreMass + row.Fabricated;
                net += paid[tick] - other - nonMining - row.Reclaimed;
                window.NonMining += nonMining;
                window.Paid += paid[tick];
                window.OtherMines += other;
                window.FromSecond += second[tick];
                window.Reclaimed += row.Reclaimed;
                window.End = tick;
                if (window.Minimum > best.Minimum) best = window;
            }
            if (best.Start == 0) return default;
            var used = delivered.Where(o => o.Payments.Any(p =>
                p.Tick >= best.Start && p.Tick <= best.End && p.Mass > 0)).ToArray();
            best.Delivered = used.Max(o => o.DeliveryTick);
            best.orderIds = used.Select(o => o.Order.Id).ToArray();
            return best;
        }
    }
}
