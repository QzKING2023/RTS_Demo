using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    internal static class FlightPlacement
    {
        // Follow is slope-bounded. Even at the far edge of a tick's swept disk,
        // support can rise by at most slope * (radius + step) above either sample.
        internal static bool ClearsTerrain(ref MapBlueprintBlob map, in UnitDefinitionBlob def)
        {
            float required = def.Space.HalfHeight + def.Space.ClearanceBelow;
            if (def.Space.Band == HeightBand.HighAir)
                return def.Flight.HighY >= map.Elevations.PlateauY + required;
            float step = def.Combat.MoveSpeed / MatchState.TickRate;
            return def.Flight.LowOffset >= required + def.Flight.MaxSlope * (def.ChassisRadius + step);
        }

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
                LowCenterY(ref map, def.Flight, point);

        internal static float LowCenterY(ref MapBlueprintBlob map, in FlightProfile flight, float2 point) =>
            Follow(ref map, point, flight.MaxSlope) + flight.LowOffset;

        // Invert Follow over the interval where the disks overlap. A point of
        // height h contributes above the ceiling inside a square of half-width
        // (h - ceiling) / slope. Clip against the union for each cell.
        internal static float FirstAbove(ref MapBlueprintBlob map, float2 from, float2 to,
            float slope, float ceiling, float start, float end)
        {
            if (ceiling < map.WaterY) return start;
            float reach = (map.Elevations.PlateauY - ceiling) / slope;
            if (reach <= 0) return float.PositiveInfinity;
            float2 a = math.lerp(from, to, start), b = math.lerp(from, to, end);
            float size = map.CellSize;
            int2 lo = math.max(0, (int2)math.floor((math.min(a, b) - reach) / size));
            int2 hi = math.min(map.Size - 1, (int2)math.floor((math.max(a, b) + reach) / size));
            float first = float.PositiveInfinity;
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var cell = map.Cells[z * map.Size.x + x];
                bool flat = cell.Ramp == RampDirection.None;
                float low = (map.Elevations[cell.Tier] - ceiling) / slope;
                float high = flat ? low : (map.Elevations[cell.Tier + 1] - ceiling) / slope;
                if (high <= 0) continue;
                float2 origin = new float2(x, z) * size;
                int2 uphill = flat ? new int2(1, 0) : MapSymmetryTransform.Offset(cell.Ramp);
                int axis = uphill.x == 0 ? 1 : 0, side = 1 - axis;
                // Each pair holds the value of a linear function at t=0 and t=1.
                float2 u = new float2(from[axis], to[axis]) - origin[axis];
                if (uphill[axis] < 0) u = size - u;
                float2 v = new float2(from[side], to[side]) - origin[side];
                float enter = start, exit = end;
                if (!Clip(size + high - u, ref enter, ref exit) ||
                    !Clip(v + high, ref enter, ref exit) || !Clip(size + high - v, ref enter, ref exit)) continue;
                float k = (high - low) / size;
                if (k >= 1)
                {
                    // The uphill edge's square contains every smaller square.
                    if (!Clip(u + high - size, ref enter, ref exit)) continue;
                }
                else
                {
                    // The furthest contributing ramp coordinate is min(size,
                    // (u + low)/(1-k)). Its width must reach both u and v.
                    float2 width = (low + k * u) / (1 - k);
                    if (!Clip(u + low, ref enter, ref exit) || !Clip(width, ref enter, ref exit) ||
                        !Clip(v + width, ref enter, ref exit) || !Clip(size + width - v, ref enter, ref exit)) continue;
                }
                first = math.min(first, enter);
            }
            return first;
        }

        static bool Clip(float2 values, ref float enter, ref float exit)
        {
            if (math.cmax(values) <= 0) return false;
            if (values.x <= 0) enter = math.max(enter, values.x / (values.x - values.y));
            if (values.y <= 0) exit = math.min(exit, values.x / (values.x - values.y));
            return enter < exit;
        }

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
