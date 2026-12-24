using RtsDemo.Core;
using Unity.Burst;
using Unity.Mathematics;

namespace RtsDemo.Map
{
    [BurstCompile]
    public static class MapQuery
    {
        internal static bool Contains(int2 size, int2 p) => math.all(p >= 0 & p < size);

        public static bool TryGetElevationTier(ref MapBlueprintBlob map, int2 p, out ElevationTier tier)
        {
            tier = default;
            if (!Contains(map.Size, p))
                return false;
            tier = GetCell(ref map, p).Tier;
            return true;
        }

        public static bool CanTraverse(ref MapBlueprintBlob map, int2 from, int2 to) =>
            Contains(map.Size, from) && Contains(map.Size, to) &&
            CanCross(GetCell(ref map, from), GetCell(ref map, to), to - from);

        internal static bool CanCross(MapCell a, MapCell b, int2 step)
        {
            if (math.csum(math.abs(step)) != 1)
                return false;
            return EdgeTier(a, step) is int exit && EdgeTier(b, -step) == exit;
        }

        private static int? EdgeTier(MapCell cell, int2 outward)
        {
            if (cell.Ramp == RampDirection.None)
                return (int)cell.Tier;
            int2 uphill = MapSymmetryTransform.Offset(cell.Ramp);
            if (math.all(outward == uphill))
                return (int)cell.Tier + 1;
            return math.all(outward == -uphill) ? (int)cell.Tier : null;
        }

        public static float SurfaceHeight(MapCell cell, float2 local, MapElevations elevations)
        {
            float low = elevations[cell.Tier];
            if (cell.Ramp == RampDirection.None) return low;
            int2 uphill = MapSymmetryTransform.Offset(cell.Ramp);
            float t = math.dot((float2)uphill, local - .5f) + .5f;
            float high = elevations[cell.Tier + 1];
            // Snap seams exactly even if the rise is much larger than either endpoint.
            return t >= 1 ? high : t <= 0 ? low : math.lerp(low, high, t);
        }

        public static bool TryGetSurfaceHeight(ref MapBlueprintBlob map, float2 xz, out float height)
        {
            float2 grid = xz / map.CellSize;
            int2 p = (int2)math.floor(grid);
            height = default;
            if (!Contains(map.Size, p))
                return false;
            height = Height(ref map, p, grid);
            return true;
        }

        // 仅检查独立壁面。返回首个命中的路径比例和 Walls 索引。
        // arcRise 是抛物线中点高出起终点连线的米数。直射、机体底部轨迹取零。
        // maxStep 只供底盘传入，射线保持零。两侧高度差恰好等于能力时允许越过。
        public static bool TryGetWallHit(ref MapBlueprintBlob map, float3 from, float3 to,
            out float fraction, out int wallIndex, float maxStep = 0, float arcRise = 0)
        {
            fraction = 0;
            wallIndex = -1;
            ref var field = ref map.HeightField;
            if (field.Walls.Length == 0 || !math.all(math.isfinite(from) & math.isfinite(to)) ||
                !(maxStep >= 0 && arcRise >= 0) || !math.isfinite(maxStep) || !math.isfinite(arcRise))
                return false;

            // 共边归西侧或南侧。起点恰在宏格线上时也要检查另一侧，含四格共角。
            float2 lo = math.min(from.xz, to.xz) / TerrainHeightField.Side;
            float2 hi = math.max(from.xz, to.xz) / TerrainHeightField.Side;
            int2 first = (int2)math.ceil(math.clamp(lo, 1f, (float2)map.Size + 1)) - 1;
            int2 last = (int2)math.floor(math.clamp(hi, -1f, (float2)map.Size - 1));
            double best = double.PositiveInfinity;
            for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                var macro = field.Macros[z * map.Size.x + x];
                for (int i = macro.FirstWall; i < macro.FirstWall + macro.WallCount; i++)
                {
                    if (!field.Walls[i].TryHit(from, to, maxStep, arcRise, out double t) || t >= best)
                        continue;
                    best = t;
                    wallIndex = i;
                }
            }
            if (wallIndex < 0) return false;
            fraction = (float)best;
            return true;
        }

        // Gravity is a nonnegative downward acceleration. The horizontal projection is a line.
        public static bool IsBallisticPathBlocked(ref MapBlueprintBlob map, float3 origin, float3 velocity,
            float gravity, float duration) =>
            TryGetBallisticTerrainHit(ref map, origin, velocity, gravity, duration, out _);

        public static bool TryGetBallisticTerrainHit(ref MapBlueprintBlob map, float3 origin, float3 velocity,
            float gravity, float duration, out float time) => TryGetBallisticTerrainHit(ref map,origin,velocity,gravity,duration,false,out time);

        public static bool TryGetBallisticTerrainHit(ref MapBlueprintBlob map, float3 origin, float3 velocity,
            float gravity, float duration, bool waterborne, out float time)
        {
            time = 0;
            if (map.HeightField.IsCreated)
                return TerrainTrajectory.TryHit(ref map, origin, velocity, gravity, duration, out time);
            float2 start = origin.xz / map.CellSize;
            float2 speed = velocity.xz / map.CellSize;
            int2 cell = (int2)math.floor(start);
            int2 step = (int2)math.sign(speed);
            float2 delta = math.select(new float2(float.PositiveInfinity), math.abs(1 / speed), step != 0);
            float2 edge = new float2(cell.x, cell.y) + math.select(new float2(0), new float2(1), step > 0);
            float2 next = math.select(new float2(float.PositiveInfinity), (edge - start) / speed, step != 0);

            float enter = 0;
            while (Contains(map.Size, cell))
            {
                float exit = math.min(duration, math.cmin(next));
                // Height above a flat or sloped cell is concave, so its minimum is at an endpoint.
                time = enter;
                if (waterborne && GetCell(ref map,cell).Tier > ElevationTier.Shallows) return true;
                if (Hits(ref map, cell, start, speed, origin.y, velocity.y, gravity, enter))
                    return true;
                time = exit;
                if (Hits(ref map, cell, start, speed, origin.y, velocity.y, gravity, exit))
                {
                    float span = exit - enter;
                    float2 atEntry = start + speed * enter;
                    float ground = Height(ref map, cell, atEntry);
                    float clearance = origin.y + (velocity.y - .5f * gravity * enter) * enter - ground;
                    var surface = GetCell(ref map, cell);
                    float slope = surface.Ramp == RampDirection.None ? 0 :
                        math.dot(speed, (float2)MapSymmetryTransform.Offset(surface.Ramp)) *
                        (map.Elevations[surface.Tier + 1] - map.Elevations[surface.Tier]);
                    float rise = velocity.y - gravity * enter - slope;
                    float root = math.sqrt(rise * rise + 2 * gravity * clearance);
                    // Use the conjugate when the shot is descending to avoid cancellation.
                    float travel = rise > 0 && gravity > 0 ? (rise + root) / gravity : 2 * clearance / (root - rise);
                    time = enter + math.clamp(travel, 0, span);
                    return true;
                }
                if (next.x == next.y && exit == next.x &&
                    ((waterborne && (IsDry(ref map,cell + new int2(step.x,0)) || IsDry(ref map,cell + new int2(0,step.y)))) ||
                     Hits(ref map, cell + new int2(step.x, 0), start, speed, origin.y, velocity.y, gravity, exit) ||
                     Hits(ref map, cell + new int2(0, step.y), start, speed, origin.y, velocity.y, gravity, exit)))
                    return true;

                bool2 crossed = next <= exit;
                if (!math.any(crossed))
                    break;
                cell += math.select(new int2(0), step, crossed);
                next += math.select(new float2(0), delta, crossed);
                enter = exit;
            }
            return false;
        }

        private static bool IsDry(ref MapBlueprintBlob map,int2 cell) =>
            TryGetElevationTier(ref map,cell,out var tier) && tier > ElevationTier.Shallows;

        private static bool Hits(ref MapBlueprintBlob map, int2 cell, float2 start, float2 speed,
            float height, float rise, float gravity, float time) =>
            Contains(map.Size, cell) && height + (rise - .5f * gravity * time) * time <=
                Height(ref map, cell, start + speed * time);

        private static float Height(ref MapBlueprintBlob map, int2 p, float2 grid) =>
            SurfaceHeight(GetCell(ref map, p), grid - new float2(p.x, p.y), map.Elevations);

        private static MapCell GetCell(ref MapBlueprintBlob map, int2 p) => map.Cells[p.y * map.Size.x + p.x];
    }
}
