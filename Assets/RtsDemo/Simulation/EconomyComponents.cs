using System;
using RtsDemo.Core;
using RtsDemo.Units;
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
        // 供审计读取结算时的容量和当刻支出。刻末刷新不覆盖，TickDigest 只遍历公开字段。
        public float SettledMassStorageCap { get; internal set; }
        public float SettledEnergyStorageCap { get; internal set; }
        public float SettledMassSpent { get; internal set; }
        public float SettledEnergySpent { get; internal set; }
        public float MassStored, EnergyStored, MassThrottle, EnergyPoweredSeconds;
        public float MassGeneration, EnergyGeneration, MassDemand, EnergyDemand, PendingRecoveryEnergyDemand;
        public float CoreMassGeneration, CoreEnergyGeneration, MiningRate, FabricationRate;
        public double TotalMassMined, TotalMassFabricated, TotalCoreMass, TotalCoreEnergy;
        public int ActiveExtractors;
        public bool MassStalled;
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

    public enum WorkKind : byte { Construction, Production, Repair, GateUpgrade, FactoryUpgrade, BuildingUpgrade, CoreSpecialization }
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
                case TechTier.T2: mass = 800; energy = 2880; work = 80; return true;
                case TechTier.T3: mass = 3600; energy = 12000; work = 600; return true;
                default: return false;
            }
        }
    }

    // Order IDs are assigned by the command producer and must be unique within the match.
    [Serializable]
    public struct WorkOrder : IBufferElementData, IComparable<WorkOrder>
    {
        public uint Id, TargetId, ProducerId, SiteId;
        // 新建普通核心时指定要直建的阶梯，省略时用目录初始阶梯。
        public TechTier UpgradeTier;
        public AtlasCoreForm Specialization;
        public FactoryModuleKind InitialModule;
        public byte SeatIndex;
        public WorkKind Kind;
        public WorkStatus Status;
        public ushort UnitId;
        // Own settlement feedback. No information about the obstacle is exposed.
        public bool ExitBlocked;
        public bool ResumeRequested;
        public float2 Position;
        public float Progress;
        public float InvestedMass, InvestedEnergy;
        // 长工期逐步累积时避免单精度进度在最后一步多扣一笔或迟一拍完工。
        public double CompletedWork;
        // 阿特拉斯生产订单保留各次事件的实际仿真步。零表示尚未发生，交付后不再占用产线。
        public uint PaidTick, DeliveredTick, DeliveredSimId, DepartedTick, RallyArrivalTick;
        public readonly bool HasInvestment => InvestedMass > 0 || InvestedEnergy > 0 || Progress >= 1;
        public readonly bool IsBuildingChange =>
            Kind is WorkKind.FactoryUpgrade or WorkKind.BuildingUpgrade or WorkKind.CoreSpecialization;
        public readonly bool IsAtlasLineWork => Kind == WorkKind.Production || IsBuildingChange;
        public int CompareTo(WorkOrder other) => Id.CompareTo(other.Id);
    }

    // 仅观战方按需挂载。记录本刻实际结算的施工出力，暂停和零支付不留旧样本。
    [InternalBufferCapacity(0)]
    public struct ConstructionOutput : IBufferElementData
    {
        public uint Tick, OrderId, SiteId, EngineerId;
        public byte SeatIndex, TeamIndex;
        public float Power;
    }

    public struct WorkAssignment : IComponentData
    {
        public uint OrderId, WreckId;
    }

    public struct EnergyConsumer : IComponentData
    {
        // 手动关闭与升阶、转移造成的停工分别记录，恢复部署时保留原先的开关。
        public bool Paused, Stalled, Suspended;
        public bool RadarPaused, SonarPaused;
        public float PoweredSeconds;
        public readonly bool Offline => Paused || Suspended || Stalled && PoweredSeconds <= 0;

        // 只裁剪本步仿真副本的主动探测半径。基础光学、常规武器均可独立工作。
        public readonly void ApplySensors(ref UnitDefinitionBlob definition)
        {
            if (Offline || RadarPaused) definition.Combat.RadarRange = 0;
            if (Offline || SonarPaused) definition.Combat.SonarRange = 0;
        }

        internal readonly float AtlasUpkeep(in UnitDefinitionBlob definition)
        {
            float total = definition.Economy.EnergyUpkeep;
            if (!RadarPaused && !SonarPaused) return total;
            bool radar = definition.Combat.RadarRange > 0;
            bool sonar = definition.Combat.SonarRange > 0;
            if (!radar || !sonar)
                return radar && RadarPaused || sonar && SonarPaused ? 0 : total;
            // 两阶驱逐舰同时搭载雷达与声呐，关掉其中一台只减去相应的运行费用。
            float radarCost = AtlasWeapons.RadarUpkeep(definition.Identity.UnitId);
            return (RadarPaused ? 0 : radarCost) + (SonarPaused ? 0 : total - radarCost);
        }
    }
}
