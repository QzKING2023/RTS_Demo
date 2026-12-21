using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AtlasFactoryAction : byte { None, Produce, Upgrade, ChangeProduct, ChangeExit, Wait, Keep, Relocate }
    public enum AtlasFactoryTask : byte { Policy, PowerRecovery, PausedConsumers, Queued, Occupied, NoCandidates }
    public enum AtlasFactoryExclusion : byte { None, Tier, Module, Terrain, Occupied, MaximumTier, NoAlternateExit }
    public enum AtlasFactoryPreference : byte { Reserve, Deferred, Hold, Reinforce, Upgrade, Deliver, Breakthrough }

    [System.Flags]
    public enum AtlasFactoryRisk : ushort
    {
        None = 0, Budget = 1, MineReserve = 2, BlockedExit = 4, NoStalledFront = 8,
        Defence = 16, ReinforcementReserve = 32, AlreadyCommitted = 64, NoRoute = 128, TooLate = 256
    }

    // Optional evidence for a single AI update. Only the observer retains history.
    [InternalBufferCapacity(0)]
    public struct AtlasFactoryOption : IBufferElementData
    {
        public AtlasFactoryAction Action;
        public ushort Product;
        public TechTier Tier;
        public FactoryModuleKind Module;
        public float2 Position, Cost;
        // Work 为目录中的总工作量。Seconds 按本厂实际速率和已经保留的进度估计。
        public float Work, Seconds, ArrivalSeconds;
        public AtlasFactoryExclusion Exclusion;
        public AtlasFactoryRisk Risk;
        public AtlasFactoryPreference Preference;
        public int Utility, Ordinal;
    }

    [InternalBufferCapacity(0)]
    public struct AtlasFactoryDecision : IBufferElementData
    {
        public byte Seat;
        public uint Tick, Factory, CurrentOrder;
        public TechTier Tier;
        public FactoryModuleKind Module;
        public float2 Committed, Available;
        public float2 ColossusExit, ReinforcementReserve, SiegePosition;
        public uint SiegeObservedTick;
        // 没有观察到近期伤损时无法估计前线还能坚持多久，SupportSeconds 记为零。
        public float TravelSeconds, ArrivalSeconds, SupportSeconds;
        public int HomeGuards;
        public AtlasFactoryTask Task;
        public int Start, CandidateCount, ExcludedCount;
        public AtlasFactoryOption Choice;
        public int CommandIndex;
        public FactoryRetoolCommand Command;
        public AtlasRelocationCommand Relocation;
    }
}
