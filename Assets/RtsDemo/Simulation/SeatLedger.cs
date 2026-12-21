using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;

namespace RtsDemo.Simulation
{
    public struct DomainForceCounters
    {
        public int Built, Lost, Killed, ConfirmedKilled;

        internal readonly DomainForceCounters ObservedByTeam()
        {
            var result = this;
            result.Killed = ConfirmedKilled;
            return result;
        }
    }

    [InternalBufferCapacity(0)]
    public struct SeatLedger : IBufferElementData
    {
        public byte SeatIndex;
        public double TotalDamageDealt, MassKilled, MassLost;
        public int Killed, Lost;
        public DomainForceCounters Land, SeaSurface, Submerged, Air, Experimental;
        public double ConfirmedDamageDealt, ConfirmedMassKilled;
        public int ConfirmedKilled;

        // 实验级单位也计入所属作战域。
        public readonly int UnitsBuilt => Land.Built + SeaSurface.Built + Submerged.Built + Air.Built;

        // Copy at sampling time. A later sighting or change of perspective must
        // never turn an unseen impact into a confirmed kill on an earlier curve.
        public readonly SeatLedger ObservedByTeam()
        {
            var row = this;
            row.TotalDamageDealt = ConfirmedDamageDealt;
            row.MassKilled = ConfirmedMassKilled;
            row.Killed = ConfirmedKilled;
            row.Land = Land.ObservedByTeam();
            row.SeaSurface = SeaSurface.ObservedByTeam();
            row.Submerged = Submerged.ObservedByTeam();
            row.Air = Air.ObservedByTeam();
            row.Experimental = Experimental.ObservedByTeam();
            return row;
        }

        public readonly double? KillLossRatio => MassLost > 0 ? MassKilled / MassLost
            : MassKilled > 0 ? double.PositiveInfinity : (double?)null;

        internal static bool IsExperimental(in UnitIdentity identity) =>
            identity.Tier == TechTier.Experimental && !identity.IsCommandCore;

        internal static void RecordBuilt(DynamicBuffer<SeatLedger> ledger, byte seat, in UnitIdentity identity) =>
            RecordForce(ledger, seat, identity, new DomainForceCounters { Built = 1 });

        internal static void RecordKill(DynamicBuffer<SeatLedger> ledger, byte seat, in UnitDefinitionBlob victim, bool confirmed) =>
            RecordForce(ledger, seat, victim.Identity,
                new DomainForceCounters { Killed = 1, ConfirmedKilled = confirmed ? 1 : 0 }, victim.Combat.MassCost);

        internal static void RecordLoss(DynamicBuffer<SeatLedger> ledger, byte seat, in UnitDefinitionBlob victim) =>
            RecordForce(ledger, seat, victim.Identity, new DomainForceCounters { Lost = 1 }, victim.Combat.MassCost);

        internal static void RecordDamage(DynamicBuffer<SeatLedger> ledger, byte seat, float amount, bool confirmed)
        {
            int slot = FindSeat(ledger, seat);
            if (slot < 0) return;
            ref var row = ref ledger.ElementAt(slot);
            row.TotalDamageDealt += amount;
            if (confirmed) row.ConfirmedDamageDealt += amount;
        }

        private static void RecordForce(DynamicBuffer<SeatLedger> ledger, byte seat, in UnitIdentity identity,
            DomainForceCounters change, float mass = 0)
        {
            int slot = FindSeat(ledger, seat);
            if (slot < 0) return;
            ref var row = ref ledger.ElementAt(slot);
            // 现场巨像尚未交付，只损失已经付出的物质，不产生作战单位的阵亡或击杀。
            if (identity.UnitId == 122 && identity.IsStructure)
            {
                row.MassLost += mass * change.Lost;
                return;
            }
            row.Killed += change.Killed;
            row.ConfirmedKilled += change.ConfirmedKilled;
            row.ConfirmedMassKilled += mass * change.ConfirmedKilled;
            row.Lost += change.Lost;
            row.MassKilled += mass * change.Killed;
            row.MassLost += mass * change.Lost;
            switch (identity.Domain)
            {
                case CombatDomain.Land: Add(ref row.Land, change); break;
                case CombatDomain.SeaSurface: Add(ref row.SeaSurface, change); break;
                case CombatDomain.Submerged: Add(ref row.Submerged, change); break;
                case CombatDomain.Air: Add(ref row.Air, change); break;
            }
            if (IsExperimental(identity)) Add(ref row.Experimental, change);
        }

        private static void Add(ref DomainForceCounters counters, DomainForceCounters change)
        {
            counters.Built += change.Built;
            counters.Lost += change.Lost;
            counters.Killed += change.Killed;
            counters.ConfirmedKilled += change.ConfirmedKilled;
        }

        private static int FindSeat(DynamicBuffer<SeatLedger> ledger, byte seat)
        {
            for (int i = 0; ledger.IsCreated && i < ledger.Length; i++)
                if (ledger[i].SeatIndex == seat) return i;
            return -1;
        }
    }
}
