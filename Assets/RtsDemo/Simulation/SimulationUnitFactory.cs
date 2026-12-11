using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;

namespace RtsDemo.Simulation
{
    internal static class SimulationUnitFactory
    {
        public static void Create(EntityCommandBuffer commands, UnitDefinitionBlob definition,
            UnitPose pose, UnitSeatTeam owner, uint id)
        {
            var unit = commands.CreateEntity();
            commands.AddComponent(unit, definition.Identity);
            commands.AddComponent(unit, pose);
            commands.AddComponent(unit,new TeamIntel());
            commands.AddComponent(unit, owner);
            commands.AddComponent(unit, new Health { Current = definition.Combat.MaxHealth });
            commands.AddComponent(unit, new SimId { Value = id });
            commands.AddComponent(unit, new UnitTurretYaw());
            commands.AddComponent(unit, new LandOrder());
            commands.AddComponent(unit, new WeaponState());
            var profile = definition.Economy;
            if (profile.BuildPower > 0 || profile.ReclaimRate > 0 ||
                definition.Identity.IsCommandCore || definition.Identity.IsUniversalFactory)
                commands.AddComponent(unit, new WorkAssignment());
            if (definition.Identity.IsUniversalFactory)
                commands.AddComponent(unit, new UniversalFactoryState { BaseTier = definition.Identity.Tier });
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
