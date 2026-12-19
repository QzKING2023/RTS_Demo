using System;
using RtsDemo.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // Optional evidence cleared on each settlement. A new extractor has a construction
    // order and no yield yet. Only the actual claimant earns mass on later ticks.
    [InternalBufferCapacity(0)]
    public struct DepositSettlement : IBufferElementData
    {
        public int2 Cell;
        public uint SimId, CompletedOrderId;
        public byte SeatIndex;
        public float Mass;
    }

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

    public enum WorkKind : byte { Construction, Production, Repair, GateUpgrade, FactoryUpgrade }
    public enum WorkStatus : byte { Active, Paused, Canceled, Complete }

    public static class WorkCosts
    {
        public static bool ForUpgrade(WorkKind kind, TechTier target, out float mass, out float energy, out float work)
        {
            mass = energy = work = 0;
            if (target < TechTier.T2 || target > TechTier.Experimental) return false;
            if (kind == WorkKind.GateUpgrade)
            {
                int rank = (int)target;
                mass = 35 * rank * rank;
                energy = 120 * rank * rank;
                work = 6 * rank;
                return true;
            }
            if (kind != WorkKind.FactoryUpgrade) return false;
            // Atlas prices can be tuned independently of the War-Gate formula.
            switch (target)
            {
                case TechTier.T2: mass = 140; energy = 480; work = 12; return true;
                case TechTier.T3: mass = 315; energy = 1080; work = 18; return true;
                case TechTier.Experimental: mass = 560; energy = 1920; work = 24; return true;
                default: return false;
            }
        }
    }

    // Order IDs are assigned by the command producer and must be unique within the match.
    [Serializable]
    public struct WorkOrder : IBufferElementData, IComparable<WorkOrder>
    {
        public uint Id, TargetId, ProducerId;
        public TechTier UpgradeTier;
        public byte SeatIndex;
        public WorkKind Kind;
        public WorkStatus Status;
        public ushort UnitId;
        // Own settlement feedback. No information about the obstacle is exposed.
        public bool ExitBlocked;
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
