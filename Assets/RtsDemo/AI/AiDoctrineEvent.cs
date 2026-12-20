using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AiEventKind : byte { ConstructionOrdered, ProductionOrdered, RepairOrdered, ReclaimAssigned,
        TierRequested, FactoryRetooled, DemandPaused, DemandResumed, ObjectiveAssigned, ExitRelocated,
        RecoveryEntered, RecoveryExited, SubCoreDeployed, LatticeDisconnected, MotherMassFission,
        MotherMassDegeneration, SeatEliminated, ReclaimSpike, ExperimentalCompleted, MineBudgetDeferred, DepositDiscovered, BuilderArrived,
        MineIncomeStarted, MineIncomeInterrupted, MineIncomeRestored, MineAwaitingFunds, EmergencyPowerThenRetryMine,
        GeneratorAwaitingEnergy, FactoryAwaitingFunds, FactoryRebuildAwaitingFunds, FactoryRebuildAwaitingPower,
        FactoryRebuildAwaitingSite, FactoryRebuildAwaitingBuilder, TacticalAssignment, MineExpansionDeferred, RouteAssessment, Support }
    [System.Flags] public enum AiEventFields : byte
    {
        Actor=1, Product=2, Location=4, Order=8, Module=16, Tier=32, Objective=64, PrivatePlan=128
    }
    [System.Serializable]
    public struct AiDoctrineEvent : IBufferElementData
    {
        public uint Sequence, Tick, ActorSimId, OrderId;
        public double MatchTimeSeconds;
        public byte SeatIndex, TeamIndex;
        public Faction Faction;
        public AiEventKind EventKind;
        public TechTier TechTier;
        public FactoryModuleKind FactoryModule;
        public TacticalRole Role;
        public CombatDomainMask Domains;
        public ushort UnitId;
        public int2 TargetCell;
        public float2 Position;
        public AiObjectiveKind Objective;
        public AtlasTacticalTask Task;
        public AtlasTacticalReason Reason;
        public IntelMask IntelMask;
        public uint ObservedTick;
        public bool HasMine, HistoricalIntel;
        public int2 Mine;
        public int Route, Wave;
        public float2 IntelPosition;
        public AiEventFields ValidFields;
        [field: UnityEngine.SerializeField]
        public AtlasSupportSummary Support { get; internal set; }
    }
}
