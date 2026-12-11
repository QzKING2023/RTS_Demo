using System;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    [Serializable]
    public struct LargeMatchMacroConfig : IComponentData
    {
        public float ExtractionMultiplier, EnergyMultiplier, BuildPowerMultiplier;
        public int TargetMobilesPerSeat;
        public int FactoriesPerSeat, WarGatesPerSeat, MothersPerSeat;
    }

    [Serializable]
    public sealed class LargeMatchSetup : MatchSetup
    {
        public LargeMatchMacroConfig Macro = LargeMatchSettings.DefaultMacro;
    }

    public static class LargeMatchSettings
    {
        public static int2 MapSize => new int2(72, 52);
        public const int AssaultMinimumPerSeat = 280, AssaultMinimumTotal = 3450;
        public const int SubCoreTarget = 5, ConstructionSearchRadius = 6;
        public const int ExtraDepositPairs = 32;
        public const float StartingMass = 840, StartingEnergy = 2880;

        public static LargeMatchMacroConfig DefaultMacro => new LargeMatchMacroConfig
        {
            ExtractionMultiplier = 14f, EnergyMultiplier = 14f, BuildPowerMultiplier = 5f,
            TargetMobilesPerSeat = 460,
            FactoriesPerSeat = 8,
            WarGatesPerSeat = 8,
            MothersPerSeat = 8
        };
    }
}
