using Unity.Entities;

namespace RtsDemo.Simulation
{
    public enum ShieldMode : byte { Offline, Active, EnergyStalled, Collapsed }

    public struct EconomyVisualLinks : IComponentData
    {
        public Entity Dome, Alarm, Badge;
    }

    public struct EnergyShield : IComponentData
    {
        public float Current, Max, Radius, RechargeRate;
        public uint CooldownTicks, CooldownEndTick;
        public float PoweredSeconds;
        public ShieldMode Mode;
    }
}
