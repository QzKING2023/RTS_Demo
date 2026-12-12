using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    internal static class DivePlacement
    {
        internal static void Evaluate(ref MapBlueprintBlob map, in UnitDefinitionBlob def,
            float2 from, float2 to, ref UnitSite site)
        {
            // Retain the legacy seabed midpoint and cell restriction pending depth profiles.
            site.Center.y = (map.WaterY + site.TerrainY) * .5f;
            site.AvailableBelow = site.BottomY - site.TerrainY;
            site.AvailableAbove = map.WaterY - site.TopY;
            site.Reason = DomainMovement.Check(ref map, from, to, site.Radius, def.Identity, out site.BlockedAt);
        }
    }
}
