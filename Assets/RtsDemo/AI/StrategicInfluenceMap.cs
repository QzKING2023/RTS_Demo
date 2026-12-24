using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed partial class StrategicInfluenceMap
    {
        internal uint PendingFactoryUpgrade, PendingFactoryUpgradeSince;
        internal TechTier PendingFactoryUpgradeTier;
        internal uint FactorySurplusSince;
        internal uint LastAirThreatTick;
        internal readonly System.Collections.Generic.Dictionary<uint, (RtsDemo.Simulation.FactoryModuleKind module, uint tick)> FactoryModuleSwitches = new();
        readonly int2 size;
        readonly uint[] lastSeen;
        public readonly int[] Friendly, Threat;
        public StrategicInfluenceMap(int2 size)
        {
            this.size = size;
            lastSeen = new uint[size.x * size.y];
            Friendly = new int[lastSeen.Length];
            Threat = new int[lastSeen.Length];
        }
        internal readonly System.Collections.Generic.Dictionary<uint, (ushort[] cycle, int next)> FactoryRotation = new();
        internal bool HasAtlasProfile;
        internal AtlasSeatProfile AtlasProfile;
        internal AtlasGreedyMine Mining;
        internal readonly System.Collections.Generic.Dictionary<(ushort type, int2 min), uint> RetryBuildingAt = new();
        internal AtlasFrontSearch FrontSearch;
        internal readonly System.Collections.Generic.Dictionary<(ushort producer, float2 site, ushort product), bool>
            FactoryExits = new();
        internal readonly System.Collections.Generic.HashSet<int2> KnownDeposits = new();
        internal bool Explored(int2 cell) => lastSeen[Index(cell)] != 0;
        internal uint LastSeen(int2 cell) => lastSeen[Index(cell)];
        public int Index(int2 cell) => cell.y * size.x + cell.x;
        public void See(int2 cell, uint tick) => lastSeen[Index(cell)] = tick;
        public bool Visible(int2 cell, uint tick) => lastSeen[Index(cell)] == tick;
        public int2 Search(ref MapBlueprintBlob map, int2 home, uint seed) =>
            Search(ref map, home, seed, null, 0);

        internal int2 Search(ref MapBlueprintBlob map, int2 home, uint seed, int[] regions, int region)
        {
            var mirror = MapSymmetryTransform.Apply(map.Symmetry,size,home);
            int2 best = home;
            double min = double.PositiveInfinity;
            for (int i = 0; i < lastSeen.Length; i++)
            {
                int2 cell = new int2(i % size.x,i / size.x);
                if (regions == null ? !DomainAllowed(ref map, cell) : regions[i] != region) continue;
                double score = lastSeen[i] * 1e8 + math.distancesq((float2)cell,mirror) +
                    (math.hash(new uint2(seed,(uint)i)) & 255) / 256.0;
                if (score < min) { min = score; best = cell; }
            }
            return best;
        }
        static bool DomainAllowed(ref MapBlueprintBlob map,int2 cell) =>
            RtsDemo.Simulation.DomainMovement.CanOccupy(ref map,cell,RtsDemo.Core.CombatDomain.Land);
    }
}
