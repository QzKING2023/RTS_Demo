using RtsDemo.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Units
{
    [System.Flags]
    public enum IntelMask : byte { None = 0, Optical = 1, Radar = 2, Sonar = 4 }

    public struct IntelEcho
    {
        public IntelMask Mask;
        public CombatDomain Domain;
        public float2 Position, Velocity;
    }

    public struct TeamIntel : IComponentData
    {
        public IntelEcho Team0, Team1;
        public readonly IntelEcho ForTeam(int team) => team == 0 ? Team0 : Team1;
    }

    public struct IntelObserverSingleton : IComponentData { public int TeamIndex; }
}
