using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    internal static class FlightPlacement
    {
        internal static void Evaluate(ref MapBlueprintBlob map, in UnitDefinitionBlob def,
            float2 from, float2 to, ref UnitSite site)
        {
            // Interim fixed altitude until the two flight profiles are sampled separately.
            site.Center.y = map.Elevations.PlateauY + 2f;
            site.AvailableBelow = site.BottomY - math.max(site.TerrainY, map.WaterY);
            site.Reason = DomainMovement.Check(ref map, from, to, site.Radius, def.Identity, out site.BlockedAt);
        }
    }
}
