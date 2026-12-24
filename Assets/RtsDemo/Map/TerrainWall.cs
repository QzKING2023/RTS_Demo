using Unity.Mathematics;

namespace RtsDemo.Map
{
    // 沿 +X 或 +Z 的一米共边。负侧分别为南侧或西侧，正侧为北侧或东侧。
    public struct TerrainWall
    {
        public int2 Start;
        public int Axis; // 0 沿 X，1 沿 Z。
        public short NegativeStart, NegativeEnd, PositiveStart, PositiveEnd;
        public bool AlongZ => Axis == 1;
        public int2 End => Start + new int2(1 - Axis, Axis);

        // u 从 Start 到 End，分别返回负侧与正侧三角面的标高。
        public float2 Heights(float u) => math.lerp(new float2(NegativeStart, PositiveStart),
            new float2(NegativeEnd, PositiveEnd), u) * TerrainHeightField.Quantum;

        internal bool TryHit(float3 from, float3 to, float maxStep, float arcRise, out double t)
        {
            t = 0;
            double2 offset = (double2)from.xz - (double2)Start;
            double2 delta = (double2)to.xz - (double2)from.xz;
            double u = offset[Axis], du = delta[Axis];
            double v = offset[1 - Axis], dv = delta[1 - Axis];
            double end = 1;
            if (dv != 0)
            {
                t = end = -v / dv;
                if (t < 0 || t > 1) return false;
                // 用交叉乘积判断是否擦到端点，避免先做除法再乘回时漏掉共角。
                double cross = u * dv - v * du;
                if (cross < math.min(0d, dv) || cross > math.max(0d, dv)) return false;
                u = cross / dv;
                du = 0;
            }
            else if (v != 0 || !Clip(u, du, ref t, ref end) || !Clip(1 - u, -du, ref t, ref end))
                return false;

            // 分别插值两侧的真实标高。若斜边在段内交叉，不能直接连接两端极值。
            double a = NegativeStart * TerrainHeightField.Quantum;
            double b = PositiveStart * TerrainHeightField.Quantum;
            double da = NegativeEnd * TerrainHeightField.Quantum - a;
            double db = PositiveEnd * TerrainHeightField.Quantum - b;
            a += da * u;
            b += db * u;
            da *= du;
            db *= du;
            double rise = 4d * arcRise;
            double dy = (double)to.y - from.y + rise;
            if (dv != 0)
            {
                double y = from.y + t * (dy - rise * t);
                return y >= math.min(a, b) && y <= math.max(a, b) && math.abs(a - b) > maxStep;
            }

            // 共面轨迹按两侧高低关系分别裁剪，交叉点本身没有壁高。
            double other = t;
            bool hit = ClipWall(a, da, b, db, from.y, dy, rise, maxStep, ref t, end);
            if (ClipWall(b, db, a, da, from.y, dy, rise, maxStep, ref other, end) && (!hit || other < t))
            {
                t = other;
                return true;
            }
            return hit;
        }

        private static bool ClipWall(double low, double dl, double high, double dh, double y,
            double dy, double rise, double maxStep, ref double t, double end)
        {
            double gap = high - low - maxStep, slope = dh - dl;
            if (math.max(gap + slope * t, gap + slope * end) <= 0 ||
                !Clip(gap, slope, ref t, ref end)) return false;
            if (rise == 0)
            {
                if (!Clip(y - low, dy - dl, ref t, ref end) ||
                    !Clip(high - y, dh - dy, ref t, ref end)) return false;
            }
            else
            {
                // 先保留下沿之上的区间，再去掉严格高于上沿的开区间。
                // 若恰在上升交点且尚可越障，该孤立接触无效，继续查下降交点。
                if (!Roots(y - low, dy - dl, rise, out double enter, out double leave)) return false;
                t = math.max(t, enter);
                end = math.min(end, leave);
                if (t > end) return false;
                if (Roots(y - high, dy - dh, rise, out enter, out leave) && t < leave &&
                    (t > enter || (t == enter && gap + slope * t <= 0)))
                    t = leave;
                if (t > end) return false;
            }
            return gap + slope * t > 0 || (end > t && slope > 0);
        }

        // 保留 a + b*t >= 0 的闭区间。
        private static bool Clip(double a, double b, ref double start, ref double end)
        {
            if (b > 0) start = math.max(start, -a / b);
            else if (b < 0) end = math.min(end, -a / b);
            else if (a < 0) return false;
            return start <= end;
        }

        private static bool Roots(double a, double b, double rise, out double first, out double last)
        {
            double d = b * b + 4 * rise * a;
            first = last = 0;
            if (d < 0) return false;
            // 同号相加得到大根，再由根的乘积求小根，避免弧高很小时相减丢位。
            double root = math.sqrt(d);
            double q = .5 * (b + (b < 0 ? -root : root));
            if (q == 0) return true;
            double r1 = q / rise, r2 = -a / q;
            first = math.min(r1, r2);
            last = math.max(r1, r2);
            return true;
        }
    }
}
