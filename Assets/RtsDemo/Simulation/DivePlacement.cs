using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    internal static class DivePlacement
    {
        internal static void Evaluate(ref MapBlueprintBlob map, in UnitDefinitionBlob def,
            float2 from, float2 to, float draft, ref UnitSite site)
        {
            bool surface = draft > 0;
            bool deep = def.Space.Band == HeightBand.Deep;
            float minimumDepth = surface ? draft + def.Space.ClearanceBelow : deep ? 10 : 3;
            site.Center.y = surface ? map.WaterY - draft + def.Space.HalfHeight : map.WaterY - (deep ? 9 : 2.5f);
            site.AvailableBelow = float.PositiveInfinity;
            site.AvailableAbove = surface ? float.PositiveInfinity : map.WaterY - site.TopY;
            float bandLimit = map.WaterY - minimumDepth;
            float bodyLimit = site.BottomY - def.Space.ClearanceBelow;
            float limit = surface ? bandLimit : math.min(bandLimit, bodyLimit);
            var reason = bandLimit <= bodyLimit ? PlacementBlock.DiveDepth : PlacementBlock.DiveBed;
            float first = float.PositiveInfinity;
            if (site.AvailableAbove < def.Space.ClearanceAbove)
            {
                first = 0;
                site.Block(PlacementBlock.DiveSurface, from);
            }

            float size = map.CellSize;
            var sweep = new FootprintSweep(from, to, site.Radius);
            // Include both cells at a shared edge. One extra ring represents the map boundary.
            int2 lo = math.max(-1, (int2)math.ceil((math.min(from, to) - site.Radius) / size) - 1);
            int2 hi = math.min(map.Size, (int2)math.floor((math.max(from, to) + site.Radius) / size));
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                float2 min = new float2(x, z) * size, max = min + size;
                float entry = sweep.Entry(min, max);
                if (!math.isfinite(entry)) continue;
                var block = PlacementBlock.OutsideMap;
                if (x >= 0 && x < map.Size.x && z >= 0 && z < map.Size.y)
                {
                    var cell = map.Cells[z * map.Size.x + x];
                    float peak = sweep.Peak(cell, min, size, map.Elevations);
                    site.AvailableBelow = math.min(site.AvailableBelow, site.BottomY - peak);
                    if (peak <= limit) continue;
                    block = cell.Tier > ElevationTier.Shallows ? PlacementBlock.Terrain : reason;

                    // Only the uphill part beyond the limiting contour blocks a ramp.
                    float low = map.Elevations[cell.Tier];
                    if (cell.Ramp != RampDirection.None && low < limit)
                    {
                        float fraction = (limit - low) / (map.Elevations[cell.Tier + 1] - low);
                        int2 uphill = MapSymmetryTransform.Offset(cell.Ramp);
                        int axis = uphill.x == 0 ? 1 : 0;
                        if (uphill[axis] > 0) min[axis] += size * fraction;
                        else max[axis] -= size * fraction;
                        // A rounded contour must never reopen a cell whose peak exceeds the limit.
                        float contour = sweep.Entry(min, max);
                        if (math.isfinite(contour)) entry = contour;
                    }
                }
                if (entry >= first) continue;
                first = entry;
                site.Block(block, math.lerp(from, to, entry));
            }
        }
    }
}
