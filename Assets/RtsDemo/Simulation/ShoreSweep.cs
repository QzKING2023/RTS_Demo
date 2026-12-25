using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // 水线以上检查浮渡底盘的爬坡与越障能力。贴地底盘取最低点验涉水，舰艇取最高点验龙骨。
    internal readonly struct ShoreSweep
    {
        readonly float2 from, to;
        readonly float radius;
        readonly FootprintSweep disk;

        public ShoreSweep(float2 from, float2 to, float radius)
        {
            this.from = from;
            this.to = to;
            this.radius = radius;
            disk = new FootprintSweep(from, to, radius);
        }

        // 工程初值。悬浮高度与浮渡登岸台阶均从两侧较低的有效支撑面量起。
        const float HoverHeight = .75f, WadingDepth = .5f;

        public PlacementBlock Floating(ref MapBlueprintBlob map, bool hover, out float2 blockedAt) =>
            Check(ref map, hover, !hover, false, false, 0, out blockedAt, out _);

        public PlacementBlock Check(ref MapBlueprintBlob map, bool hover, bool amphibious, bool dry,
            bool vessel, float depth, out float2 blockedAt, out float peak)
        {
            blockedAt = default;
            peak = float.NegativeInfinity;
            ref var field = ref map.HeightField;
            float2 min = math.min(from, to) - radius, max = math.max(from, to) + radius;
            if (math.any(min <= 0 | max >= (float2)field.Size))
            {
                blockedAt = math.clamp(math.any(min <= 0) ? min : max, 0, (float2)field.Size);
                return PlacementBlock.OutsideMap;
            }

            bool floating = hover || amphibious;
            float step = hover ? HoverHeight : LandSupport.Floating.Clearance;
            float grade = hover ? .85f : LandSupport.Floating.Limits.x;
            float water = map.WaterY;
            float limit = water - (vessel ? depth : dry ? 0 : WadingDepth);
            int2 lo = (int2)math.ceil(min / map.CellSize) - 1;
            int2 hi = (int2)math.floor(max / map.CellSize);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int2 origin = new int2(x, z) * TerrainHeightField.Side;
                float entry = disk.Entry(origin, origin + TerrainHeightField.Side);
                if (!math.isfinite(entry)) continue;
                var macro = field.Macros[z * map.Size.x + x];
                blockedAt = math.lerp(from, to, entry);
                // 壁面归西侧或南侧所有。即便该侧整格在水下，对岸也可能高过水面。
                for (int i = macro.FirstWall; !vessel && i < macro.FirstWall + macro.WallCount; i++)
                {
                    var wall = field.Walls[i];
                    if (!Interval(wall.Start, wall.End, out float2 u)) continue;
                    if (floating && Clears(wall, u, water, step)) continue;
                    blockedAt = math.lerp((float2)wall.Start, (float2)wall.End, u.x);
                    return PlacementBlock.Edge;
                }
                if (floating && (macro.MaxY <= water + step || macro.IsFlat)) continue;
                if (!floating && !vessel && macro.MinY >= limit) continue;
                if (vessel && macro.MaxY <= peak) continue;
                if (macro.IsFlat)
                {
                    peak = math.max(peak, macro.MaxY);
                    if (vessel && peak <= limit) continue;
                    return vessel ? PlacementBlock.DiveDepth : PlacementBlock.Terrain;
                }

                int2 first = math.max(origin, (int2)math.ceil(min) - 1);
                int2 last = math.min(origin + TerrainHeightField.Side - 1, (int2)math.floor(max));
                for (int j = first.y; j <= last.y; j++)
                for (int k = first.x; k <= last.x; k++)
                {
                    int2 cell = new int2(k, j);
                    float contact = disk.Entry(cell, cell + 1);
                    if (!math.isfinite(contact)) continue;
                    for (int face = 0; face < 2; face++)
                    {
                        float2 slope = field.Gradient(cell, face != 0);
                        if (floating && math.lengthsq(slope) <= grade * grade) continue;
                        float2 range = Heights(ref field, cell, face, slope);
                        if (range.x > range.y) continue;
                        peak = math.max(peak, range.y);
                        // 陡面与垂直岸壁共用越障高度。始终从静水面量，短步不能逐次抬高起点。
                        if (floating ? range.y <= water + step : vessel ? range.y <= limit : range.x >= limit) continue;
                        blockedAt = math.lerp(from, to, contact);
                        return floating ? PlacementBlock.GroundClearance :
                            vessel ? PlacementBlock.DiveDepth : PlacementBlock.Terrain;
                    }
                }
            }
            blockedAt = default;
            return PlacementBlock.None;
        }

        // 水下落差不计入越障。两侧分别截到水线后，最大差值只可能在端点或水线折点。
        static bool Clears(TerrainWall wall, float2 u, float water, float step)
        {
            float2 a = wall.Heights(u.x), b = wall.Heights(u.y);
            if (Gap(a, water) > step || Gap(b, water) > step) return false;
            for (int i = 0; i < 2; i++)
                if ((a[i] - water) * (b[i] - water) < 0 &&
                    Gap(math.lerp(a, b, (water - a[i]) / (b[i] - a[i])), water) > step) return false;
            return true;
        }

        static float Gap(float2 h, float water) => math.abs(math.max(h.x, water) - math.max(h.y, water));

        // 线性面的极值在三条边的接触区间端点，或胶囊两端沿梯度方向的切点。
        float2 Heights(ref TerrainHeightField field, int2 cell, int face, float2 slope)
        {
            int x = TerrainHeightField.SouthWestToNorthEast(cell) ? 1 - face : face;
            int2 corner = cell + new int2(x, face);
            float2 a = corner, b = corner + new int2(1 - 2 * x, 0), c = corner + new int2(0, 1 - 2 * face);
            float2 range = new float2(float.PositiveInfinity, float.NegativeInfinity);
            Edge(a, b, a, slope, ref range);
            Edge(b, c, a, slope, ref range);
            Edge(c, a, a, slope, ref range);
            float2 offset = radius * math.normalizesafe(slope);
            for (int i = 0; i < 4; i++)
            {
                float2 d = (i < 2 ? from : to) + ((i & 1) == 0 ? offset : -offset) - a;
                float2 local = d * new float2(1 - 2 * x, 1 - 2 * face);
                if (math.all(local >= 0) && math.csum(local) <= 1)
                    Include(math.dot(d, slope), ref range);
            }
            return range + field.FaceVertex(cell, corner);
        }

        void Edge(float2 a, float2 b, float2 origin, float2 slope, ref float2 range)
        {
            if (!Interval(a, b, out float2 u)) return;
            float2 h = math.dot(a - origin, slope) + u * math.dot(b - a, slope);
            Include(h.x, ref range);
            Include(h.y, ref range);
        }

        static void Include(float h, ref float2 range) =>
            range = new float2(math.min(range.x, h), math.max(range.y, h));

        // 一条边与凸胶囊的交集是单一区间。合并两端圆盘和中间矩形，保留相切点。
        bool Interval(float2 a, float2 b, out float2 interval)
        {
            double2 d = (double2)b - a, axis = (double2)to - from, p = (double2)a - from;
            double lo = 2, hi = -1;
            double length = math.lengthsq(axis);
            if (length > 0)
            {
                double2 normal = new double2(-axis.y, axis.x);
                double width = radius * math.sqrt(length);
                double enter = 0, exit = 1;
                if (Clip(math.dot(p, axis), math.dot(d, axis), 0, length, ref enter, ref exit) &&
                    Clip(math.dot(p, normal), math.dot(d, normal), -width, width, ref enter, ref exit))
                {
                    lo = enter;
                    hi = exit;
                }
            }
            for (int i = 0; i < (length > 0 ? 2 : 1); i++)
            {
                double2 v = axis * i - p;
                double t = math.dot(v, d) / math.lengthsq(d);
                double gap = (double)radius * radius - math.lengthsq(v - t * d);
                if (gap < 0) continue;
                double half = math.sqrt(gap / math.lengthsq(d));
                if (t + half < 0 || t - half > 1) continue;
                lo = math.min(lo, math.max(0d, t - half));
                hi = math.max(hi, math.min(1d, t + half));
            }
            interval = new float2((float)lo, (float)hi);
            return lo <= hi;
        }

        static bool Clip(double a, double d, double min, double max, ref double lo, ref double hi)
        {
            if (d == 0) return a >= min && a <= max;
            double x = (min - a) / d, y = (max - a) / d;
            lo = math.max(lo, math.min(x, y));
            hi = math.min(hi, math.max(x, y));
            return lo <= hi;
        }
    }
}
