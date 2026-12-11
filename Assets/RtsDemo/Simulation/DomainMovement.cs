using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class DomainMovement
    {
        public static bool CanOccupy(ref MapBlueprintBlob map, int2 cell, CombatDomain domain)
        {
            if (!MapQuery.TryGetElevationTier(ref map, cell, out var tier)) return false;
            return domain switch
            {
                CombatDomain.Air => true,
                CombatDomain.Submerged => tier == ElevationTier.Seabed,
                CombatDomain.SeaSurface => tier <= ElevationTier.Shallows,
                _ => tier != ElevationTier.Seabed
            };
        }

        public static bool CanCross(ref MapBlueprintBlob map, int2 from, int2 to, CombatDomain domain) =>
            math.csum(math.abs(to-from)) == 1 && CanOccupy(ref map,from,domain) && CanOccupy(ref map,to,domain) &&
            (domain != CombatDomain.Land || MapQuery.CanTraverse(ref map,from,to));

        public static bool SharesMovementPlane(CombatDomain a, CombatDomain b) =>
            a == b || (a <= CombatDomain.SeaSurface && b <= CombatDomain.SeaSurface);

        public static bool TryGetElevation(ref MapBlueprintBlob map, float2 position, CombatDomain domain, out float elevation)
        {
            elevation = 0;
            if (!CanOccupy(ref map,(int2)math.floor(position/map.CellSize),domain) ||
                !MapQuery.TryGetSurfaceHeight(ref map,position,out float ground)) return false;
            elevation = domain switch
            {
                CombatDomain.Air => math.max(ground,map.WaterY),
                CombatDomain.SeaSurface => map.WaterY,
                CombatDomain.Submerged => (ground + map.WaterY) * .5f,
                _ => ground
            };
            return domain != CombatDomain.Submerged || ground < map.WaterY;
        }

        public static bool CanPlace(ref MapBlueprintBlob map, float2 position, float radius,
            UnitIdentity identity, out float elevation)
        {
            elevation = 0;
            if (!identity.IsUniversalFactory)
                return Clear(ref map, position, position, radius, identity.Domain) &&
                    TryGetElevation(ref map, position, identity.Domain, out elevation);

            int2 lo = (int2)math.floor((position - radius) / map.CellSize);
            int2 hi = (int2)math.floor((position + radius) / map.CellSize);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var cell = new int2(x, z);
                if (!CanOccupy(ref map, cell, CombatDomain.Land) &&
                    !CanOccupy(ref map, cell, CombatDomain.SeaSurface)) return false;
            }
            if (!MapQuery.TryGetSurfaceHeight(ref map, position, out float ground)) return false;
            elevation = math.max(ground, map.WaterY);
            return true;
        }

        public static bool Clear(ref MapBlueprintBlob map, float2 from, float2 to, float radius, CombatDomain domain)
        {
            int2 lo = (int2)math.floor((math.min(from,to) - radius) / map.CellSize);
            int2 hi = (int2)math.floor((math.max(from,to) + radius) / map.CellSize);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int2 c = new int2(x,z);
                if (!CanOccupy(ref map,c,domain) ||
                    (x > lo.x && !CanCross(ref map,c,c - new int2(1,0),domain)) ||
                    (z > lo.y && !CanCross(ref map,c,c - new int2(0,1),domain))) return false;
            }
            return true;
        }
    }
}
