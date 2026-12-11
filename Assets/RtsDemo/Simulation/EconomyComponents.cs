using System;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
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
        public uint EnergyStallTicks, DegenerationCount;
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
