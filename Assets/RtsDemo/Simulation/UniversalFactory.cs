using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum FactoryModuleKind : byte { None, Land, Air, Naval }

    public struct UniversalFactoryState : IComponentData
    {
        public TechTier BaseTier;
        public FactoryModuleKind ActiveModule;
        public uint ActiveOrderId, LastHotSwapTick;
        public float RetoolProgress;
        public byte RetoolFlashTicks;
        // 旧挂件、原订单和已付进度在改装结束之前仍然有效。
        public FactoryRetoolCommand PendingRetool;
        public byte RetoolTicksRemaining;
        public WorkStatus RetoolOrderStatus;
        // 按物质、能量的顺序记录原订单停摆原因。
        public bool2 RetoolStalls;
        public readonly bool Retooling => RetoolTicksRemaining > 0;
    }

    public struct UniversalFactoryVisualLinks : IComponentData
    {
        public Entity GantryLand, GantryAir, GantryNaval, ProgressRing, BadgeBg;
        public Entity LabelLand, LabelAir, LabelNaval, ProgressFill;
        public Entity DigitHundreds, DigitTens, DigitOnes, PercentGlyph;
    }

    [System.Serializable]
    public struct FactoryRetoolCommand : IBufferElementData
    {
        public uint FactorySimId;
        public FactoryModuleKind TargetModule;
        public ushort TargetUnitId;
        public uint NewOrderId;
        // 沿用旧字段名，指定离厂后的集结目标。实际起步位置由交付时的净空和通路决定。
        public float2 ExitPosition;
        // A tier request is a separate order. Leave both target fields empty and supply a fresh NewOrderId.
        public TechTier UpgradeBaseTier;
    }

    public enum FactoryRetoolRejection : byte
    {
        None, FactoryUnavailable, InvalidRequest, SeatUnavailable, LineOccupied,
        InvalidUpgrade, DuplicateOrder, InvalidProduct, InvalidPlacement, ModuleMismatch
    }

    // 先按指令顺序回报受理结果。跨挂件指令在改装结束时才追加新订单的扣费前快照。
    [InternalBufferCapacity(0)]
    public struct FactoryRetoolReceipt : IBufferElementData
    {
        public uint Tick;
        public FactoryRetoolCommand Command;
        public FactoryRetoolRejection Rejection;
        public WorkOrder Order;
    }

    // Optional settlement evidence. The command buffer resolves Unit to the
    // created entity at playback, even for identical products in the same tick.
    [InternalBufferCapacity(0)]
    public struct ProductionDelivery : IBufferElementData
    {
        public uint OrderId, SimId;
        public Entity Unit;
        public TechTier Tier;
    }

    public struct RetoolResult
    {
        public float Progress, RetainedMass, RetainedEnergy, LostMass, LostEnergy;
        public double RetainedWork;
    }

    public static class UniversalFactoryMath
    {
        public const int RetoolSeconds = 3;

        public static bool ModuleMatchesDomain(FactoryModuleKind module, CombatDomain domain) =>
            module != FactoryModuleKind.None && module == ModuleForDomain(domain);

        public static FactoryModuleKind ModuleForDomain(CombatDomain domain) => domain switch
        {
            CombatDomain.Land => FactoryModuleKind.Land,
            CombatDomain.Air => FactoryModuleKind.Air,
            CombatDomain.SeaSurface or CombatDomain.Submerged => FactoryModuleKind.Naval,
            _ => FactoryModuleKind.None
        };

        public static RetoolResult QuoteRetool(in WorkOrder prior, in UnitDefinitionBlob target, bool usesEnergy)
        {
            if (prior.Kind != WorkKind.Production || prior.Status > WorkStatus.Paused || prior.Progress >= 1)
                return default;
            return ComputeRetool(prior.InvestedMass, prior.InvestedEnergy, target.Combat.MassCost,
                usesEnergy ? target.Combat.EnergyCost : 0, prior.CompletedWork, target.Combat.BuildTime);
        }

        public static RetoolResult ComputeRetool(float investedMass, float investedEnergy,
            float newMassCost, float newEnergyCost) =>
            ComputeRetool(investedMass, investedEnergy, newMassCost, newEnergyCost, 0, 0);

        private static RetoolResult ComputeRetool(float investedMass, float investedEnergy,
            float newMassCost, float newEnergyCost, double completedWork, float newWork)
        {
            // 以三项实际投入为上限。工作量独立保存，避免来回转产时用显示进度反推投入。
            double massRatio = newMassCost > 0 ? (double)investedMass / newMassCost : 1;
            double energyRatio = newEnergyCost > 0 ? (double)investedEnergy / newEnergyCost : 1;
            // 与逐步生产的完工判断一致，吸收工作量逐步相加的浮点误差。
            double workRatio = completedWork + 1e-8 >= newWork ? 1 : completedWork / newWork;
            double progress = math.saturate(math.min(workRatio, math.min(massRatio, energyRatio)));
            float retainedMass = (float)(progress * newMassCost);
            float retainedEnergy = (float)(progress * newEnergyCost);
            return new RetoolResult
            {
                Progress = progress >= 1 ? 1 : math.min(.99999994f, (float)progress),
                RetainedMass = retainedMass,
                RetainedEnergy = retainedEnergy,
                RetainedWork = progress >= 1 ? newWork : math.min(completedWork, progress * newWork),
                LostMass = math.max(0f, investedMass - retainedMass),
                LostEnergy = math.max(0f, investedEnergy - retainedEnergy)
            };
        }
    }
}
