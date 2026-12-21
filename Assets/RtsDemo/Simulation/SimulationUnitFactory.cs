using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;

namespace RtsDemo.Simulation
{
    internal static class SimulationUnitFactory
    {
        public static Entity Create(EntityCommandBuffer commands, UnitDefinitionBlob definition,
            UnitPose pose, UnitSeatTeam owner, uint id, float splitMass = 0, SiphonCystState cyst = default,
            AtlasBuilding site = default)
        {
            var unit = commands.CreateEntity();
            if (definition.Identity.Faction == Faction.Atlas && definition.Identity.IsStructure)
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
            AddCapabilities(commands, unit, definition, site.InitialModule);
            return unit;
        }

        internal static void AddCapabilities(EntityCommandBuffer commands, Entity unit, in UnitDefinitionBlob definition,
            FactoryModuleKind initialModule)
        {
            var kind = definition.Identity.NodeKind;
            if (kind != LatticeNodeKind.None)
                commands.AddComponent(unit, new LatticeConnection { Hops = kind == LatticeNodeKind.Prime ||
                    kind == LatticeNodeKind.SubCore ? 0 : -1 });
            if (kind == LatticeNodeKind.WarGate)
                commands.AddComponent(unit, new WarGateState { Tier = TechTier.T1 });
            var profile = definition.Economy;
            if (profile.BuildPower > 0 || profile.ReclaimRate > 0 ||
                definition.Identity.IsCommandCore || definition.Identity.IsUniversalFactory)
                commands.AddComponent(unit, new WorkAssignment());
            if (definition.Identity.IsUniversalFactory)
                commands.AddComponent(unit, new UniversalFactoryState
                {
                    BaseTier = definition.Identity.Tier, ActiveModule = initialModule
                });
            if (definition.Identity.Faction == Faction.Amalgam) return;
            if (profile.EnergyUpkeep > 0)
                commands.AddComponent(unit, new EnergyConsumer());
            if (profile.ShieldHealth > 0)
                commands.AddComponent(unit, new EnergyShield
                {
                    Current = profile.ShieldHealth, Max = profile.ShieldHealth, Radius = profile.ShieldRadius,
                    RechargeRate = profile.ShieldRecharge, CooldownTicks = (uint)profile.ShieldCooldownTicks
                });
        }
    }
}
