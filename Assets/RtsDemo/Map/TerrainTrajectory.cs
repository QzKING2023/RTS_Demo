using Unity.Mathematics;

namespace RtsDemo.Map
{
    internal static class TerrainTrajectory
    {
        // 水中弹体同样按实际海床拦截，海平面上的声呐线只会碰到露出水面的地形。
        public static bool TryHit(ref MapBlueprintBlob map, float3 origin, float3 velocity,
            float gravity, float duration, out float time)
        {
            time = 0;
            if (!(duration >= 0 && gravity >= 0) || !math.isfinite(duration) || !math.isfinite(gravity) ||
                !math.all(math.isfinite(origin) & math.isfinite(velocity))) return false;
            ref var field = ref map.HeightField;
            float rise = .125f * gravity * duration * duration;
            float3 end = origin + velocity * duration - new float3(0, 4 * rise, 0);
            bool wall = MapQuery.TryGetWallHit(ref map, origin, end, out float fraction, out _, arcRise: rise);
            time = wall ? duration * fraction : duration;

            double2 start = (double2)origin.xz, speed = (double2)velocity.xz;
            int2 step = (int2)math.sign(velocity.xz);
            int2 cell = (int2)math.floor(start);
            cell -= math.select(new int2(0), new int2(1), (start == (double2)field.Size) & (step <= 0));
            double enter = 0;
            while (MapQuery.Contains(field.Size, cell))
            {
                // 每步从原点重算格线时间，长距离射击不累加步长误差。
                double2 edge = (double2)(cell + math.max(step, 0));
                double2 next = math.select(new double2(double.PositiveInfinity), (edge - start) / speed, step != 0);
                double exit = math.min(time, math.cmin(next));
                int2 macro = cell / TerrainHeightField.Side;
                var summary = field.Macros[macro.y * map.Size.x + macro.x];
                double y0 = origin.y + enter * (velocity.y - .5 * gravity * enter);
                double y1 = origin.y + exit * (velocity.y - .5 * gravity * exit);
                if (math.min(y0, y1) <= summary.MaxY)
                {
                    double split = exit;
                    if (!summary.IsFlat)
                    {
                        bool rising = TerrainHeightField.SouthWestToNorthEast(cell);
                        double2 normal = new(rising ? -1 : 1, 1);
                        double d = math.dot(start - (double2)cell, normal) - (rising ? 0 : 1);
                        double rate = math.dot(speed, normal);
                        if (rate != 0 && -d / rate > enter) split = math.min(-d / rate, exit);
                    }
                    if (FaceHit(ref field, cell, origin, velocity, gravity, enter, split, out double hit) ||
                        split < exit && FaceHit(ref field, cell, origin, velocity, gravity, split, exit, out hit))
                    {
                        time = (float)hit;
                        return true;
                    }
                }
                if (exit >= time) break;
                cell += math.select(new int2(0), step, next <= exit);
                enter = exit;
            }
            return wall;
        }

        // 单个三角面上，弹道离地高度是向下开口的二次函数或直线。
        private static bool FaceHit(ref TerrainHeightField field, int2 cell, float3 origin, float3 velocity,
            double gravity, double enter, double exit, out double hit)
        {
            hit = enter;
            double2 a = (double2)origin.xz + (double2)velocity.xz * enter;
            double2 b = (double2)origin.xz + (double2)velocity.xz * exit;
            double ground = field.FaceHeight(cell, (float2)a);
            double clearance = origin.y + enter * (velocity.y - .5 * gravity * enter) - ground;
            if (clearance <= 0) return true;
            double span = exit - enter;
            if (span <= 0) return false;
            double endGround = field.FaceHeight(cell, (float2)b);
            if (origin.y + exit * (velocity.y - .5 * gravity * exit) > endGround) return false;
            double rate = velocity.y - gravity * enter - (endGround - ground) / span;
            double root = math.sqrt(rate * rate + 2 * gravity * clearance);
            double travel = rate > 0 && gravity > 0 ? (rate + root) / gravity : 2 * clearance / (root - rate);
            hit += math.clamp(travel, 0, span);
            return true;
        }
    }
}
