using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class DomainMovement
    {
        public static bool CanOccupy(ref MapBlueprintBlob map, int2 cell, CombatDomain domain, bool hover = false, bool amphibious = false)
        {
            if (!MapQuery.TryGetElevationTier(ref map, cell, out var tier)) return false;
            if (hover || amphibious) return true;
            return domain switch
            {
                CombatDomain.Air => true,
                // Coarse water mask. Only UnitPlacement can decide whether a particular diver fits.
                CombatDomain.Submerged or CombatDomain.SeaSurface => tier <= ElevationTier.Shallows,
                _ => tier != ElevationTier.Seabed
            };
        }

        public static bool CanCross(ref MapBlueprintBlob map, int2 from, int2 to, CombatDomain domain, bool hover = false, bool amphibious = false)
        {
            if (math.csum(math.abs(to-from)) != 1 || !CanOccupy(ref map,from,domain,hover,amphibious) ||
                !CanOccupy(ref map,to,domain,hover,amphibious)) return false;
            if (hover || amphibious)
            {
                MapQuery.TryGetElevationTier(ref map,from,out var a);
                MapQuery.TryGetElevationTier(ref map,to,out var b);
                if (a <= ElevationTier.Shallows && b <= ElevationTier.Shallows) return true;
                if ((a <= ElevationTier.Shallows && b == ElevationTier.Plains) ||
                    (b <= ElevationTier.Shallows && a == ElevationTier.Plains)) return true;
                return MapQuery.CanTraverse(ref map,from,to);
            }
            return domain != CombatDomain.Land || MapQuery.CanTraverse(ref map,from,to);
        }

        public static bool SharesMovementPlane(CombatDomain a, CombatDomain b) =>
            a == b || (a <= CombatDomain.SeaSurface && b <= CombatDomain.SeaSurface);

        // Coarse domain-only probe for terrain graphs and tests. For a real unit use UnitPlacement.
        public static bool Clear(ref MapBlueprintBlob map, float2 from, float2 to, float radius, CombatDomain domain, bool hover = false, bool amphibious = false) =>
            Check(ref map, from, to, radius, domain, hover, amphibious, false, false, false, out _) == PlacementBlock.None;

        internal static PlacementBlock Check(ref MapBlueprintBlob map, float2 from, float2 to, float radius,
            UnitIdentity id, out float2 blockedAt) =>
            Check(ref map, from, to, radius, id.Domain, id.Hover, id.IsAmphibious, id.IsUniversalFactory,
                id.NeedsDryLand, id.WalksOnSeabed, out blockedAt);

        private static PlacementBlock Check(ref MapBlueprintBlob map, float2 from, float2 to, float radius,
            CombatDomain domain, bool hover, bool amphibious, bool factory, bool dry, bool seabed, out float2 blockedAt)
        {
            float2 min = math.min(from, to) - radius, max = math.max(from, to) + radius;
            int2 lo = (int2)math.floor(min / map.CellSize);
            int2 hi = (int2)math.floor(max / map.CellSize);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int2 c = new int2(x,z);
                float2 edge = (float2)c * map.CellSize;
                blockedAt = (math.max(min, edge) + math.min(max, edge + map.CellSize)) * .5f;
                if (math.any(c < 0 | c >= map.Size)) return PlacementBlock.OutsideMap;
                // A universal factory can straddle any in-map combination of land and sea.
                if (factory) continue;
                if (!seabed && !CanOccupy(ref map,c,domain,hover,amphibious)) return PlacementBlock.Terrain;
                if (dry && map.Cells[z * map.Size.x + x].Tier <= ElevationTier.Shallows) return PlacementBlock.Terrain;
                int2 west = c - new int2(1, 0), south = c - new int2(0, 1);
                if (x > lo.x && !(seabed ? MapQuery.CanTraverse(ref map, c, west) :
                    CanCross(ref map, c, west, domain, hover, amphibious)))
                {
                    blockedAt.x = edge.x;
                    return PlacementBlock.Edge;
                }
                if (z > lo.y && !(seabed ? MapQuery.CanTraverse(ref map, c, south) :
                    CanCross(ref map, c, south, domain, hover, amphibious)))
                {
                    blockedAt.y = edge.y;
                    return PlacementBlock.Edge;
                }
            }
            blockedAt = default;
            return PlacementBlock.None;
        }
    }
}
