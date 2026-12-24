using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // 沿底盘中心线排列相交的圆盘。所有尺寸均为米，朝向零沿 +Z。
    internal readonly struct MovementFootprint
    {
        public readonly float Radius, HalfLength;
        public readonly int Pairs;

        MovementFootprint(float radius, float halfLength)
        {
            Radius = radius;
            HalfLength = halfLength;
            Pairs = (int)math.ceil((halfLength - radius) / radius);
        }

        // 标定来源为 ArtSource/Atlas 中的履带、船壳和飞行甲板，不读炮管、天线或动作。
        // 巨像单端履带外缘为 4.20 + 4.08 / 2 + 0.575，向外取整到 6.9 米。
        public static MovementFootprint For(in UnitDefinitionBlob def) => def.Identity.UnitId switch
        {
            102 => new(.85f, 1f),
            115 => new(.9f, 1.2f),
            125 => new(1.15f, 1.25f),
            126 => new(1.25f, 1.75f),
            122 => new(4f, 6.9f),
            104 => new(.3f, 1.55f),
            114 => new(.45f, 1.75f),
            117 => new(.6f, 2.45f),
            119 => new(1.1f, 4.75f),
            120 => new(.45f, 2.45f),
            142 => new(.8f, 3.2f),
            143 => new(1.65f, 4.1f),
            144 => new(2.1f, 5.15f),
            _ => new(def.ChassisRadius, def.ChassisRadius)
        };

        // 后续支撑查询可以共享底盘局部纵轴，支撑点间距由支撑规格另定。
        public static float2 Axis(float heading) => new(math.sin(heading), math.cos(heading));

        public float Spacing => Pairs == 0 ? 0 : (HalfLength - Radius) / Pairs;
    }

    // A disk translated along a segment, including its boundary and both end caps.
    internal readonly struct FootprintSweep
    {
        private readonly float2 from, to;
        private readonly float radius;

        public FootprintSweep(float2 from, float2 to, float radius)
        {
            this.from = from;
            this.to = to;
            this.radius = radius;
        }

        // First contact with a closed rectangle, in fractions of the original segment.
        public float Entry(float2 min, float2 max)
        {
            const float miss = float.PositiveInfinity;
            double2 start = from, delta = (double2)to - start;
            double2 lo = (double2)min - radius, hi = (double2)max + radius;
            double enter = 0, exit = 1;
            for (int i = 0; i < 2; i++)
            {
                if (delta[i] == 0)
                {
                    if (start[i] < lo[i] || start[i] > hi[i]) return miss;
                    continue;
                }
                double a = (lo[i] - start[i]) / delta[i], b = (hi[i] - start[i]) / delta[i];
                enter = math.max(enter, math.min(a, b));
                exit = math.min(exit, math.max(a, b));
                if (enter > exit) return miss;
            }

            // Entry into the expanded box is exact on a face. At a corner, intersect
            // the round cap instead. Use doubles so a long approach retains its radius.
            double2 point = start + delta * enter;
            double2 corner = math.clamp(point, (double2)min, (double2)max);
            double r2 = (double)radius * radius;
            if (math.any(point == corner) || math.distancesq(point, corner) <= r2) return (float)enter;
            double lengthSq = math.lengthsq(delta);
            if (lengthSq == 0) return miss;
            double along = math.dot(corner - start, delta) / lengthSq;
            double gap = r2 - math.distancesq(start + delta * along, corner);
            if (gap < 0) return miss;
            double hit = along - math.sqrt(gap / lengthSq);
            return hit >= enter && hit <= exit ? (float)hit : miss;
        }

        // Caller has established contact. Within this cell, height increases along
        // exactly one axis. Clip the capsule to the perpendicular strip first.
        public float Peak(MapCell cell, float2 origin, float size, MapElevations elevations)
        {
            if (cell.Ramp == RampDirection.None) return elevations[cell.Tier];
            int2 uphill = MapSymmetryTransform.Offset(cell.Ramp);
            int axis = uphill.x == 0 ? 1 : 0, side = 1 - axis;
            int sign = uphill[axis];
            double2 a = from, b = to;
            if (sign * a[axis] > sign * b[axis]) (a, b) = (b, a);
            double edge = math.clamp(b[side], origin[side], origin[side] + size);
            double2 delta = b - a;
            if (edge != b[side] && delta[side] != 0)
            {
                // The furthest point in the strip lies on the common tangent of
                // the two disks or, when the tangent ends, on one of the disks.
                double offset = -math.sign(delta[side]) * radius * math.abs(delta[axis]) / math.length(delta);
                double t = math.saturate((edge - offset - a[side]) / delta[side]);
                b = a + t * delta;
            }
            double dz = edge - b[side];
            double reach = math.sqrt(math.max(0, (double)radius * radius - dz * dz));
            float2 local = .5f;
            local[axis] = (float)math.saturate((b[axis] + sign * reach - origin[axis]) / size);
            return MapQuery.SurfaceHeight(cell, local, elevations);
        }
    }
}
