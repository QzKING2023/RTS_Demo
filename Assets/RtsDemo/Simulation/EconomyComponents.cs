using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    [InternalBufferCapacity(0)]
    public struct SeatEconomy : IBufferElementData
    {
        public byte SeatIndex;
        public bool UsesEnergy, EnergyStalled;
        public float BaseMassCap, BaseEnergyCap, MassStorageCap, EnergyStorageCap;
        public float MassStored, EnergyStored, MassThrottle, EnergyPoweredSeconds;
        public float MassGeneration, EnergyGeneration, MassDemand, EnergyDemand, PendingRecoveryEnergyDemand;
        public float MassSpent, EnergySpent;
        public double TotalMassGenerated, TotalMassReclaimed, TotalEnergyGenerated, ShieldDamageIntercepted;
        public double TotalMassRetoolLoss, TotalEnergyRetoolLoss;
        public float MotherMassStored;
        public uint EnergyStallTicks, DegenerationCount, MassStallTicks, AnyStallTicks;
        public double TotalMassOverflowLoss, TotalEnergyOverflowLoss;
        public readonly double TotalMassAcquired => TotalMassGenerated + TotalMassReclaimed;
        public readonly double TotalMassRetoolAndOverflowLoss => TotalMassRetoolLoss + TotalMassOverflowLoss;
        internal ReclaimSpikeWindow ReclaimSpike;
    }

    internal struct ReclaimSpikeWindow
    {
        private FixedList512Bytes<double> buckets;
        private uint latestTick, lastSpikeTick;
        private bool hasSpike, pending;
        private float2 location;

        public void Record(uint tick, float amount, float2 wreckPosition)
        {
            const int window = MatchState.TickRate;
            if (buckets.Length == 0)
                for (int i = 0; i < window; i++) buckets.Add(0);

            uint expired = math.min(tick - latestTick, (uint)window);
            for (uint i = 0; i < expired; i++)
                buckets[(int)((tick - i) % window)] = 0;
            latestTick = tick;
            buckets[(int)(tick % window)] += amount;

            if (hasSpike && tick - lastSpikeTick < 90) return;
            double total = 0;
            for (int i = 0; i < window; i++) total += buckets[i];
            if (total < 60) return;
            hasSpike = pending = true;
            lastSpikeTick = tick;
            location = wreckPosition;
        }

        public bool TryConsume(out float2 wreckPosition)
        {
            wreckPosition = location;
            bool ready = pending;
            pending = false;
            return ready;
        }
    }

    public enum WorkKind : byte { Construction, Production, Repair, GateUpgrade }
    public enum WorkStatus : byte { Active, Paused, Canceled, Complete }

    // Order IDs are assigned by the command producer and must be unique within the match.
    public struct WorkOrder : IBufferElementData, IComparable<WorkOrder>
    {
        public uint Id, TargetId, ProducerId;
        public RtsDemo.Core.TechTier UpgradeTier;
        public byte SeatIndex;
        public WorkKind Kind;
        public WorkStatus Status;
        public ushort UnitId;
        public float2 Position;
        public float Progress;
        public float InvestedMass, InvestedEnergy;
        public int CompareTo(WorkOrder other) => Id.CompareTo(other.Id);
    }

    public struct WorkAssignment : IComponentData
    {
        public uint OrderId, WreckId;
    }

    public struct EnergyConsumer : IComponentData
    {
        public bool Paused, Stalled;
        public float PoweredSeconds;
    }
}
