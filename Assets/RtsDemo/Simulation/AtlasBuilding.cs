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
        // 供现有调度器在厂旁选集结点。实际起步位和离厂通路由产线在交付时裁定。
        public const float ExitRange = 8;
        public const int FactoryVerticalSeconds = 6;
        public const float FactoryFlightSpeed = 2;
        public static int VerticalFlightTicks(in UnitIdentity id) =>
            (id.IsCommandCore ? 10 : FactoryVerticalSeconds) * MatchState.TickRate;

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
        public float2 FlightOrigin, Destination;
        public bool LandingRequested, LandingBlocked;
        // 停工时产线的即时需求归零。保留起飞前的短缺状态，复工仍按实际供给裁定。
        public bool2 FlightStalls;
        public readonly bool IsDeployed => FlightPhase == AtlasFlightPhase.Deployed;
        public readonly bool IsAirborne => FlightPhase == AtlasFlightPhase.Airborne;
        public readonly bool InVerticalTransit => FlightPhase is AtlasFlightPhase.TakingOff or AtlasFlightPhase.Landing;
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

        public static bool CanConstruct(ushort id) => id is 107 or 108 or 109 or 122 or
            >= 145 and <= 161 or 166 or 167 or >= 170 and <= 175;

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

        // 经营预算与逐步结算共用同一份数值。普通核心开始改造后不再自产。
        public static float2 CoreGeneration(TechTier tier) => tier switch
        {
            TechTier.T2 => new float2(2.5f, 10),
            TechTier.T3 => new float2(6, 24),
            _ => new float2(1, 4)
        };

        public static float CoreUpkeep(AtlasCoreForm form, TechTier tier) => form switch
        {
            AtlasCoreForm.Fortress => tier == TechTier.T1 ? 12 : tier == TechTier.T2 ? 48 : 120,
            AtlasCoreForm.Radar => tier == TechTier.T1 ? 8 : tier == TechTier.T2 ? 36 : 90,
            _ => 0
        };

        // 三项分别为追加物质、能量和工作量。专精不改变已完成的阶梯。
        public static float3 SpecializationCost(AtlasCoreForm form, TechTier tier)
        {
            if (form == AtlasCoreForm.Fortress)
                return tier switch
                {
                    TechTier.T1 => new float3(240, 800, 60),
                    TechTier.T2 => new float3(600, 2000, 180),
                    TechTier.T3 => new float3(1440, 4800, 600),
                    _ => default
                };
            if (form == AtlasCoreForm.Radar)
                return tier switch
                {
                    TechTier.T1 => new float3(120, 400, 40),
                    TechTier.T2 => new float3(300, 1000, 120),
                    TechTier.T3 => new float3(720, 2400, 400),
                    _ => default
                };
            return default;
        }

        public static bool QuoteUpgrade(ushort id, TechTier target, out float mass, out float energy, out float work,
            AtlasCoreForm form = AtlasCoreForm.Ordinary)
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
                    if (form != AtlasCoreForm.Ordinary)
                    {
                        // 同一座普通基地先专精或先升阶，到达同阶同形态时的累计投入相等。
                        float3 difference = SpecializationCost(form, target) -
                            SpecializationCost(form, second ? TechTier.T1 : TechTier.T2);
                        mass += difference.x;
                        energy += difference.y;
                        work += difference.z;
                    }
                    return true;
                case 107:
                    // T1、T2 提取器的建造算力分别为 2、6，升级期间停采 30、60 秒。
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

        internal static void ApplyTier(ref UnitDefinitionBlob def, AtlasCoreForm form = AtlasCoreForm.Ordinary)
        {
            var tier = def.Identity.Tier;
            bool second = tier == TechTier.T2;
            if (def.Identity.UnitId == 175)
            {
                if (tier == TechTier.T2 || tier == TechTier.T3)
                {
                    def.Combat.MaxHealth = second ? 8000 : 19200;
                    def.Combat.OpticalRange = second ? 22 : 26;
                    def.Economy.BuildPower = second ? 6 : 20;
                }
                if (form == AtlasCoreForm.Fortress)
                {
                    def.Identity.Flags |= UnitIdentity.TurretFlag;
                    def.Weapon = AtlasWeapons.FortressMain(tier);
                    def.Combat.MaxHealth = tier == TechTier.T1 ? 4800 : second ? 12000 : 28800;
                    def.Economy.EnergyUpkeep = CoreUpkeep(form, tier);
                }
                else if (form == AtlasCoreForm.Radar)
                {
                    def.Combat.RadarRange = tier == TechTier.T1 ? 96 : second ? 144 : 192;
                    def.Economy.EnergyUpkeep = CoreUpkeep(form, tier);
                }
                return;
            }
            if (tier != TechTier.T2 && tier != TechTier.T3) return;
            switch (def.Identity.UnitId)
            {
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

        // 收拢后保留建筑身份和原有光学，移动只由转移指令驱动。沿用目录的低空随地形飞行曲线。
        internal static void SetAirborne(ref UnitDefinitionBlob def)
        {
            bool core = def.Identity.IsCommandCore;
            def.Identity.Domain = CombatDomain.Air;
            def.Space.Band = HeightBand.LowAir;
            def.Space.BodyHeight = core ? 1.1f : .9f;
            def.Space.ClearanceAbove = .1f;
            def.Space.ClearanceBelow = .2f;
            def.ChassisRadius = core ? 1.4f : 1.1f;
            def.Combat.MoveSpeed = core ? 1 : FactoryFlightSpeed;
            def.ReservesLowAir = false;
        }

        public readonly void Apply(ref UnitDefinitionBlob def, UnitIdentity identity)
        {
            def.Identity = identity;
            def.ReservesLowAir = InVerticalTransit;
            if (IsAirborne) SetAirborne(ref def);
            else BuildingGrid.SetDomain(ref def, identity.Domain == CombatDomain.SeaSurface
                    ? HeightBand.SeaSurface : HeightBand.Ground);
            ApplyTier(ref def, CoreForm);
            if (!IsDeployed) def.Weapon = default;
            def.Combat.MassCost = Mass;
            def.Combat.EnergyCost = Energy;
            def.Combat.BuildTime = Work;
            if (!IsSite) return;
            // 巨像开工即占用完整底盘，竣工前只有工地身份，不能接收移动和开火指令。
            def.Identity.Flags |= UnitIdentity.StructureFlag;
            def.Identity.Flags &= unchecked((byte)~(UnitIdentity.CommandCoreFlag | UnitIdentity.UniversalFactoryFlag));
            def.Economy = default;
            def.Weapon = default;
            def.Combat.MoveSpeed = 0;
            def.Combat.OpticalRange = def.Combat.RadarRange = def.Combat.SonarRange = 0;
        }
    }
}
