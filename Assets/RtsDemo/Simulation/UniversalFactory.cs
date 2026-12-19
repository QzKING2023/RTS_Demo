using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum FactoryModuleKind : byte { None, Land, Air, Naval }

    // Opt in per seat. Historical simulations retain unfinished production on factory loss.
    public struct FactoryLossRules : IComponentData
    {
        public byte CancelProductionSeats;
        internal readonly bool CancelsOnLoss(in WorkOrder order) => order.Kind == WorkKind.Production &&
            (CancelProductionSeats & (1 << order.SeatIndex)) != 0;
    }

    public struct UniversalFactoryState : IComponentData
    {
        public TechTier BaseTier;
        public FactoryModuleKind ActiveModule;
        public uint ActiveOrderId, LastHotSwapTick;
        public float RetoolProgress;
        public byte RetoolFlashTicks;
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
        public float2 ExitPosition;
        // A tier request is a separate order. Leave both target fields empty and supply a fresh NewOrderId.
        public TechTier UpgradeBaseTier;
    }

    public enum FactoryRetoolRejection : byte
    {
        None, FactoryUnavailable, InvalidRequest, SeatUnavailable, LineOccupied,
        InvalidUpgrade, DuplicateOrder, InvalidProduct, InvalidPlacement, ModuleMismatch
    }

    // Optional, per settlement. Preserve command order and the exact newly created
    // order before payment, delivery or destruction can change its state.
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
    }

    public static class UniversalFactoryMath
    {
        public static bool ModuleMatchesDomain(FactoryModuleKind module, CombatDomain domain) =>
            module != FactoryModuleKind.None && module == ModuleForDomain(domain);

        public static FactoryModuleKind ModuleForDomain(CombatDomain domain) => domain switch
        {
            CombatDomain.Land => FactoryModuleKind.Land,
            CombatDomain.Air => FactoryModuleKind.Air,
            CombatDomain.SeaSurface or CombatDomain.Submerged => FactoryModuleKind.Naval,
            _ => FactoryModuleKind.None
        };

        public static RetoolResult QuoteRetool(in WorkOrder prior, in UnitDefinitionBlob previous,
            in UnitDefinitionBlob target, bool usesEnergy)
        {
            float mass = 0, energy = 0;
            if (prior.Kind == WorkKind.Production && prior.Status == WorkStatus.Active)
            {
                mass = prior.InvestedMass;
                energy = prior.InvestedEnergy;
                // Historical orders may record only progress. Never restore a previous swap's loss.
                if (mass == 0 && energy == 0 && prior.Progress > 0)
                {
                    mass = prior.Progress * previous.Combat.MassCost;
                    if (usesEnergy) energy = prior.Progress * previous.Combat.EnergyCost;
                }
            }
            return ComputeRetool(mass, energy, target.Combat.MassCost, usesEnergy ? target.Combat.EnergyCost : 0);
        }

        public static RetoolResult ComputeRetool(float investedMass, float investedEnergy,
            float newMassCost, float newEnergyCost)
        {
            float massRatio = newMassCost > 0 ? investedMass / newMassCost : 1f;
            float energyRatio = newEnergyCost > 0 ? investedEnergy / newEnergyCost : 1f;
            float progress = math.saturate(math.min(massRatio, energyRatio));
            if (progress >= 1f - 1e-6f) progress = 1f;
            float retainedMass = progress * newMassCost;
            float retainedEnergy = progress * newEnergyCost;
            return new RetoolResult
            {
                Progress = progress,
                RetainedMass = retainedMass,
                RetainedEnergy = retainedEnergy,
                LostMass = math.max(0f, investedMass - retainedMass),
                LostEnergy = math.max(0f, investedEnergy - retainedEnergy)
            };
        }
    }
}
