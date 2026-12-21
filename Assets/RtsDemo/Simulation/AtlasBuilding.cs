using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum AtlasCoreForm : byte { Ordinary, Fortress, Radar }
    public enum AtlasFlightPhase : byte { Deployed, TakingOff, Airborne, Landing }
    public enum AtlasFlightAction : byte { TakeOff, Move, Hold, Land }

    // 指令只描述本席的意图。目标地块要到建筑抵达并开始降落时才作现场裁定。
    public struct AtlasRelocationCommand : IBufferElementData
    {
        public uint BuildingId;
        public byte SeatIndex;
        public AtlasFlightAction Action;
        public float2 Target;
    }

    // 阶梯和水陆归属存在 UnitIdentity。实体另记实际建设路线的成本，
    // 同阶直建与逐阶升级的最终性能相同，维修和残骸价值却不同。
    public struct AtlasBuilding : IComponentData
    {
        // 现阶段使用产线近旁空位交付。与工程兵作业距离分开，产线本身不能外出施工。
        public const float ExitRange = 8;
        public static float DeliveryRange(in UnitDefinitionBlob actor) =>
            actor.Identity.Faction == Faction.Atlas &&
            (actor.Identity.IsCommandCore || actor.Identity.IsUniversalFactory)
                ? ExitRange : actor.Economy.WorkRange;
        public uint SiteOrderId;
        public float Mass, Energy, Work;
        public float UpgradeMass;
        public AtlasCoreForm CoreForm;
        public FactoryModuleKind InitialModule;
        public AtlasFlightPhase FlightPhase;
        public int FlightTicksRemaining;
        public float2 Destination;
        public bool LandingRequested, LandingBlocked;
        public readonly bool IsDeployed => FlightPhase == AtlasFlightPhase.Deployed;
        public readonly bool IsAirborne => FlightPhase == AtlasFlightPhase.Airborne;
        public readonly bool IsSite => SiteOrderId != 0;

        internal static AtlasBuilding From(in UnitDefinitionBlob definition, FactoryModuleKind initialModule) => new()
        {
            // 预置成品没有施工订单。正常施工在第一次扣款前已校验挂件。
            InitialModule = definition.Identity.IsUniversalFactory && initialModule == FactoryModuleKind.None
                ? FactoryModuleKind.Land : initialModule,
            Mass = definition.Combat.MassCost,
            Energy = definition.Combat.EnergyCost,
            Work = definition.Combat.BuildTime
        };

        public static bool IsEngineer(ushort id) => id is 106 or 168 or 169;

        public static bool CanConstruct(ushort id) => id is 107 or 108 or 109 or >= 170 and <= 175;

        // 直接建造只有普通基地可指定阶梯。储仓、提取器和母厂从 T1 逐阶升级。
        public static bool QuoteConstruction(ref UnitDefinitionBlob definition, TechTier requested)
        {
            ushort id = definition.Identity.UnitId;
            if (!CanConstruct(id)) return false;
            if (requested == 0 || requested == definition.Identity.Tier) return true;
            if (id != 175 || requested is not (TechTier.T2 or TechTier.T3)) return false;
            definition.Identity.Tier = requested;
            ApplyTier(ref definition);
            bool second = requested == TechTier.T2;
            definition.Combat.MassCost = second ? 900 : 2160;
            definition.Combat.EnergyCost = second ? 3000 : 7200;
            definition.Combat.BuildTime = second ? 180 : 600;
            return true;
        }

        public static bool QuoteUpgrade(ushort id, TechTier target, out float mass, out float energy, out float work)
        {
            mass = energy = work = 0;
            if (target != TechTier.T2 && target != TechTier.T3) return false;
            bool second = target == TechTier.T2;
            switch (id)
            {
                case 175:
                    mass = second ? 640 : 1400;
                    energy = second ? 2160 : 4800;
                    work = second ? 144 : 720;
                    return true;
                case 107:
                    mass = second ? 200 : 1200;
                    energy = second ? 720 : 4320;
                    work = second ? 60 : 360;
                    return true;
                case 172:
                case 173:
                    mass = second ? 60 : 150;
                    energy = second ? 200 : 500;
                    work = second ? 20 : 120;
                    return true;
                case 108:
                    return WorkCosts.ForUpgrade(WorkKind.FactoryUpgrade, target, out mass, out energy, out work);
                default:
                    return false;
            }
        }

        internal static void ApplyTier(ref UnitDefinitionBlob def)
        {
            var tier = def.Identity.Tier;
            if (tier != TechTier.T2 && tier != TechTier.T3) return;
            bool second = tier == TechTier.T2;
            switch (def.Identity.UnitId)
            {
                case 175:
                    def.Combat.MaxHealth = second ? 8000 : 19200;
                    break;
                case 108:
                    def.Combat.MaxHealth = second ? 3000 : 9000;
                    break;
                case 107:
                    def.Combat.MaxHealth = second ? 900 : 2100;
                    def.Economy.MassStorage = second ? 150 : 240;
                    def.Economy.ExtractionRate = second ? 10 : 24;
                    break;
                case 172:
                    def.Combat.MaxHealth = second ? 350 : 840;
                    def.Economy.MassStorage = second ? 750 : 1800;
                    break;
                case 173:
                    def.Combat.MaxHealth = second ? 350 : 840;
                    def.Economy.EnergyStorage = second ? 3000 : 7200;
                    break;
                default:
                    return;
            }
            def.Economy.BuildPower = second ? 6 : 20;
        }

        public readonly void Apply(ref UnitDefinitionBlob def, UnitIdentity identity)
        {
            def.Identity = identity;
            BuildingGrid.SetDomain(ref def, identity.Domain == CombatDomain.SeaSurface
                ? HeightBand.SeaSurface : HeightBand.Ground);
            ApplyTier(ref def);
            def.Combat.MassCost = Mass;
            def.Combat.EnergyCost = Energy;
            def.Combat.BuildTime = Work;
            if (!IsSite) return;
            def.Identity.Flags &= unchecked((byte)~(UnitIdentity.CommandCoreFlag | UnitIdentity.UniversalFactoryFlag));
            def.Economy = default;
            def.Weapon = default;
            def.Combat.OpticalRange = def.Combat.RadarRange = def.Combat.SonarRange = 0;
        }
    }
}
