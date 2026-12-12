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
            site.Center.y = CenterY(ref map, def, to);
            site.Reason = DomainMovement.Check(ref map, from, to, site.Radius, def.Identity, out site.BlockedAt);
            if (!site.Allowed) return;

            bool moving = math.any(from != to);
            float start = moving ? CenterY(ref map, def, from) : site.Center.y;
            float radius = site.Radius, size = map.CellSize;
            var sweep = new FootprintSweep(from, to, radius);
            var reverse = new FootprintSweep(to, from, radius);
            var destination = new FootprintSweep(to, to, radius);
            int2 lo = (int2)math.floor((math.min(from, to) - radius) / size);
            int2 hi = (int2)math.floor((math.max(from, to) + radius) / size);
            float support = map.WaterY, first = float.PositiveInfinity;
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                float2 origin = new float2(x, z) * size;
                float entry = sweep.Entry(origin, origin + size);
                if (!math.isfinite(entry)) continue;
                var cell = map.Cells[z * map.Size.x + x];
                float peak = math.max(map.WaterY, sweep.Peak(cell, origin, size, map.Elevations));
                if (!moving) support = math.max(support, peak);
                else if (math.isfinite(destination.Entry(origin, origin + size)))
                    support = math.max(support, destination.Peak(cell, origin, size, map.Elevations));

                // Bound the interpolated body from below throughout contact with this
                // cell. A ramp uses the highest point swept, even on a long step.
                float t = start <= site.Center.y ? entry : 1 - reverse.Entry(origin, origin + size);
                float lowest = math.lerp(start, site.Center.y, t);
                if (lowest < peak + def.Space.HalfHeight + def.Space.ClearanceBelow && entry < first)
                {
                    first = entry;
                    site.Block(PlacementBlock.FlightClearance, math.clamp(math.lerp(from, to, entry), origin, origin + size));
                }
            }
            site.AvailableBelow = site.BottomY - support;
        }

        static float CenterY(ref MapBlueprintBlob map, in UnitDefinitionBlob def, float2 point) =>
            def.Space.Band == HeightBand.HighAir ? def.Flight.HighY :
                Follow(ref map, point, def.Flight.MaxSlope) + def.Flight.LowOffset;

        // Lowest surface above both land and water with a bounded rise in any direction.
        // A nearby hill contributes its height minus slope * Chebyshev distance. Taking
        // the maximum anticipates cliffs from any heading, equally on spawn and movement.
        static float Follow(ref MapBlueprintBlob map, float2 point, float slope)
        {
            float height = map.WaterY;
            float reach = (map.Elevations.PlateauY - height) / slope;
            float size = map.CellSize;
            int2 lo = (int2)math.floor(math.max(0, (point - reach) / size));
            int2 hi = (int2)math.floor(math.min((float2)(map.Size - 1), (point + reach) / size));
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var cell = map.Cells[z * map.Size.x + x];
                float2 origin = new float2(x, z) * size;
                float2 local = point - origin;
                float near = math.cmax(math.abs(local - math.clamp(local, 0, size)));
                if (cell.Ramp == RampDirection.None)
                {
                    height = math.max(height, map.Elevations[cell.Tier] - near * slope);
                    continue;
                }
                // Expanding a square from point, the maximum ramp height grows linearly
                // from first contact to the uphill edge. Only these two radii can win.
                float2 uphill = MapSymmetryTransform.Offset(cell.Ramp);
                float far = math.max(near, size * .5f - math.dot(uphill, local - size * .5f));
                float first = MapQuery.SurfaceHeight(cell, (local + uphill * near) / size, map.Elevations);
                height = math.max(height, math.max(first - near * slope, map.Elevations[cell.Tier + 1] - far * slope));
            }
            return height;
        }
    }
}
