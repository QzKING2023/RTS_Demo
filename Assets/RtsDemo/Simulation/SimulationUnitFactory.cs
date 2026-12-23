using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;

namespace RtsDemo.Simulation
{
    internal static class SimulationUnitFactory
    {
        public static Entity Create(EntityCommandBuffer commands, UnitDefinitionBlob definition,
            UnitPose pose, UnitSeatTeam owner, uint id, float splitMass = 0, SiphonCystState cyst = default,
            AtlasBuilding site = default, bool pendingSupply = false)
        {
            var unit = commands.CreateEntity();
            if (definition.Identity.Faction == Faction.Atlas && (definition.Identity.IsStructure || site.IsSite))
            {
                if (site.IsSite) site.Apply(ref definition, definition.Identity);
                else site = AtlasBuilding.From(definition, site.InitialModule);
                commands.AddComponent(unit, site);
            }
            commands.AddComponent(unit, definition.Identity);
            commands.AddComponent(unit, pose);
            commands.AddComponent(unit,new TeamIntel());
            commands.AddComponent(unit, owner);
            float health = splitMass > 0 ? splitMass : definition.Combat.MaxHealth;
            commands.AddComponent(unit, new Health { Current = health });
            if (definition.Identity.IsMotherMass)
                commands.AddComponent(unit, MotherMassRules.Create(health));
            if (definition.Identity.IsSiphonCyst)
                commands.AddComponent(unit, cyst);
            commands.AddComponent(unit, new SimId { Value = id });
            commands.AddComponent(unit, new UnitTurretYaw());
            commands.AddComponent(unit, new LandOrder());
            commands.AddComponent(unit, new WeaponState());
            if (site.IsSite) return unit;
            AddCapabilities(commands, unit, definition, site.InitialModule, pendingSupply);
            return unit;
        }

        internal static void AddCapabilities(EntityCommandBuffer commands, Entity unit, in UnitDefinitionBlob definition,
            FactoryModuleKind initialModule, bool pendingSupply)
        {
            if (definition.Identity.Faction == Faction.Atlas)
            {
                var host = AtlasContainerRules.HostKindOf(definition.Identity);
                if (host != EmbarkHostKind.None) commands.AddBuffer<EmbarkedPassenger>(unit);
                if (host == EmbarkHostKind.AirTransport)
                {
                    commands.AddComponent(unit, new AtlasTransportLandingState());
                    commands.AddComponent(unit, new AtlasTransportBayState());
                    commands.AddComponent(unit, new AtlasTransportState());
                    commands.AddBuffer<AtlasTransportTaskEntry>(unit);
                }
                else if (host == EmbarkHostKind.AircraftCarrier)
                {
                    commands.AddComponent(unit, new AtlasCarrierState());
                    commands.AddComponent(unit, new AtlasCarrierDeckState());
                    commands.AddBuffer<AtlasCarrierQueueEntry>(unit);
                    commands.AddBuffer<AtlasCarrierLaunchEntry>(unit);
                }
                if (definition.Identity.UnitId is 162 or 163) commands.AddComponent(unit, new AtlasMissileSiloState());
                if (definition.Identity.UnitId is 164 or 165) commands.AddComponent(unit, new AtlasMissileDefenseState());
                if (definition.Identity.UnitId == 120) commands.AddComponent(unit, new AtlasSubmarineStrategicState());
                if (AtlasStrategicRules.HasStrategicAperture(definition.Identity.UnitId))
                    commands.AddComponent(unit, new AtlasStrategicApertureState());
                if (definition.Identity.UnitId == 122) commands.AddComponent(unit, new AtlasColossusBayState());
            }
            var kind = definition.Identity.NodeKind;
            if (kind != LatticeNodeKind.None)
                commands.AddComponent(unit, new LatticeConnection { Hops = kind == LatticeNodeKind.Prime ||
                    kind == LatticeNodeKind.SubCore ? 0 : -1 });
            if (kind == LatticeNodeKind.WarGate)
                commands.AddComponent(unit, new WarGateState { Tier = TechTier.T1 });
            var profile = definition.Economy;
            if (profile.BuildPower > 0 || profile.ReclaimRate > 0 ||
                definition.Identity.IsCommandCore || definition.Identity.IsUniversalFactory ||
                definition.Identity.Faction == Faction.Atlas && definition.Identity.UnitId == 122)
                commands.AddComponent(unit, new WorkAssignment());
            if (definition.Identity.IsUniversalFactory)
                commands.AddComponent(unit, new UniversalFactoryState
                {
                    BaseTier = definition.Identity.Tier, ActiveModule = initialModule
                });
            if (definition.Identity.Faction == Faction.Amalgam) return;
            // 生产或施工完成当步尚未支付运行费。下一步结算供电之后才可启用主动设备。
            if (profile.EnergyUpkeep > 0)
                commands.AddComponent(unit, new EnergyConsumer { Suspended = pendingSupply });
            if (profile.ShieldHealth > 0)
                commands.AddComponent(unit, new EnergyShield
                {
                    // 新建区域护盾从零充能。预置成品和重型运输机初始满盾。
                    Current = pendingSupply && definition.Identity.IsStructure ? 0 : profile.ShieldHealth,
                    Max = profile.ShieldHealth, Radius = profile.ShieldRadius,
                    RechargeRate = profile.ShieldRecharge, CooldownTicks = (uint)profile.ShieldCooldownTicks
                });
        }
    }
}
