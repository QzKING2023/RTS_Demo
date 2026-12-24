using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    internal static class DivePlacement
    {
        internal static bool Applies(ref MapBlueprintBlob map, UnitIdentity id) =>
            map.HeightField.IsCreated && !id.IsStructure && id.UnitId is 104 or 120 &&
            id.Domain is CombatDomain.Submerged or CombatDomain.SeaSurface;

        internal static void Surface(ref UnitDefinitionBlob def)
        {
            def.Identity.Domain = CombatDomain.SeaSurface;
            def.Space.Band = HeightBand.SeaSurface;
        }

        // 潜航保留艇型的巡航深度。浅水只抬高到足以越过艇下最高点的位置。
        // 上浮以艇体中线为水线。两种姿态都从静水面量到最浅可通行的海床。
        static float CenterY(float water, float peak, UnitSpace space)
        {
            if (space.Band == HeightBand.SeaSurface) return water;
            float cruise = water - (space.Band == HeightBand.Deep ? 9f : 2.5f);
            return math.min(water - space.HalfHeight - space.ClearanceAbove,
                math.max(cruise, peak + space.ClearanceBelow + space.HalfHeight));
        }

        internal static UnitSite Sweep(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose start,
            float2 end, float heading, out float highestCenter, bool locate = true)
        {
            var space = def.Space;
            if (start.Surfaced || def.Identity.Domain == CombatDomain.SeaSurface) space.Band = HeightBand.SeaSurface;
            bool surface = space.Band == HeightBand.SeaSurface;
            float depth = space.ClearanceBelow + (surface ? space.HalfHeight : space.BodyHeight + space.ClearanceAbove);
            var site = new UnitSite { Space = space, Radius = def.ChassisRadius, HeadingRadians = heading,
                Center = new float3(end.x, map.WaterY, end.y) };
            float angle = heading - start.HeadingRadians;
            if (math.abs(angle) > math.PI) angle = math.atan2(math.sin(angle), math.cos(angle));
            var shape = MovementFootprint.For(def);
            // 只问可通行性时，若包住整艇的圆盘也能通过，便不用逐段计算转弯。
            float outer = shape.HalfLength + (angle == 0 ? 0 :
                (shape.HalfLength - shape.Radius) * (1 - math.cos(math.radians(4f))));
            if (!locate && Check(ref map, start.Position, end, outer, depth, out var bound) ==
                PlacementBlock.None)
            {
                highestCenter = CenterY(map.WaterY, bound, space);
                return site;
            }
            float peak = float.NegativeInfinity, first = float.PositiveInfinity;
            Arc(ref map, shape, start, end, heading, angle, depth, locate, ref site, ref first, ref peak);
            if (math.abs(math.abs(angle) - math.PI) <= 1e-6f && (locate || site.Allowed) && first > 0)
                Arc(ref map, shape, start, end, heading, angle - math.sign(angle) * 2 * math.PI,
                    depth, locate, ref site, ref first, ref peak);
            highestCenter = CenterY(map.WaterY, peak, space);
            if (!site.Allowed || !locate) return site;

            // 整段峰值只用于检验通行和移动中占位，越过坡顶后按终点重新落位。
            if (math.any(start.Position != end) || angle != 0)
            {
                peak = float.NegativeInfinity;
                var finish = new UnitPose { Position = end, HeadingRadians = heading };
                Arc(ref map, shape, finish, end, heading, 0, depth, false, ref site, ref first, ref peak);
            }
            map.HeightField.TryHeight(end, out site.TerrainY);
            site.Center.y = CenterY(map.WaterY, peak, space);
            site.AvailableAbove = surface ? float.PositiveInfinity : map.WaterY - site.TopY;
            site.AvailableBelow = site.BottomY - peak;
            return site;
        }

        static void Arc(ref MapBlueprintBlob map, MovementFootprint shape, UnitPose start, float2 end,
            float heading, float angle, float depth, bool locate, ref UnitSite site, ref float first, ref float peak)
        {
            int count = math.max(1, (int)math.ceil(math.abs(angle) / math.radians(8f)));
            float step = angle / count, padding = 1 - math.cos(step * .5f);
            float2 a = start.Position, axis = MovementFootprint.Axis(start.HeadingRadians);
            for (int i = 1; i <= count; i++)
            {
                float2 b = i == count ? end : math.lerp(start.Position, end, (float)i / count);
                float2 next = MovementFootprint.Axis(i == count ? heading : start.HeadingRadians + step * i);
                for (int j = -shape.Pairs; j <= shape.Pairs; j++)
                {
                    float offset = j * shape.Spacing;
                    float2 p = a + axis * offset, q = b + next * offset;
                    float radius = shape.Radius + math.abs(offset) * padding;
                    var reason = Check(ref map, p, q, radius, depth, out float top);
                    peak = math.max(peak, top);
                    if (reason == PlacementBlock.None) continue;
                    if (!locate || math.all(p == q))
                    {
                        float time = (float)(i - 1) / count;
                        if (time < first) site.Block(reason, a);
                        first = math.min(first, time);
                        return;
                    }
                    var initial = Check(ref map, p, p, radius, depth, out _);
                    if (initial != PlacementBlock.None)
                    {
                        float time = (float)(i - 1) / count;
                        if (time < first) site.Block(initial, a);
                        first = math.min(first, time);
                        return;
                    }
                    // 三角面遍历次序与航向无关。对整段前缀二分，再比较各圆盘的首次接触时间。
                    float lo = 0, hi = 1;
                    for (int k = 0; k < 22; k++)
                    {
                        float mid = (lo + hi) * .5f;
                        var hit = Check(ref map, p, math.lerp(p, q, mid), radius, depth, out _);
                        if (hit == PlacementBlock.None) lo = mid;
                        else { hi = mid; reason = hit; }
                    }
                    float t = (i - 1 + hi) / count;
                    if (t >= first) continue;
                    first = t;
                    site.Block(reason, math.lerp(start.Position, end, t));
                }
                if (first <= (float)i / count) return;
                a = b;
                axis = next;
            }
        }

        static PlacementBlock Check(ref MapBlueprintBlob map, float2 from, float2 to, float radius,
            float depth, out float peak) => new ShoreSweep(from, to, radius).Check(ref map,
                false, false, false, true, depth, out _, out peak);

        // 无连续高度场的旧图保留原分层规则。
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
