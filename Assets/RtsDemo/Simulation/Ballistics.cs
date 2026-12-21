using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class Ballistics
    {
        public static bool Solve(float3 delta, WeaponProfile weapon, out float3 velocity, out float time)
        {
            velocity = default;
            time = 0;
            float speed = weapon.Speed, g = weapon.Gravity;
            float lengthSq = math.lengthsq(delta);
            if (speed <= 0 || lengthSq == 0 || weapon.Mode == WeaponMode.None) return false;
            if (weapon.HorizontalSpeed)
            {
                time = math.length(delta.xz) / speed;
                // 垂直投弹不需要水平速度，按自由落体计算这一段。
                if (time == 0)
                {
                    if (g <= 0 || delta.y >= 0) return false;
                    time = math.sqrt(-2 * delta.y / g);
                }
            }
            else if (g == 0) time = math.sqrt(lengthSq) / speed;
            else
            {
                // Solve for time squared. The conjugate form preserves the shallow root.
                float b = speed * speed - g * delta.y;
                float disc = b*b - g*g * lengthSq;
                if (disc < 0 || b <= 0) return false;
                float root = b + math.sqrt(disc);
                time = math.sqrt(weapon.Mode == WeaponMode.Indirect ? 2*root/(g*g) : 2*lengthSq/root);
            }
            velocity = delta / time;
            velocity.y += .5f*g*time;
            return true;
        }

        public static float3 Position(float3 origin, float3 velocity, float gravity, float t) =>
            origin + t * velocity - new float3(0,.5f*gravity*t*t,0);

        // Solve on the normalized tick interval so the quartic remains well-scaled.
        public static bool DomeEntry(float3 origin, float3 velocity, float gravity, float duration,
            float3 center, float radius, out float time, bool fullSphere = false)
        {
            time = 0;
            double3 p = (double3)origin - center;
            double3 v = (double3)velocity * duration;
            double3 a = new(0, -.5 * gravity * duration * duration, 0);
            double c0 = math.dot(p, p) - (double)radius * radius;
            double c1 = 2 * math.dot(p, v);
            double c2 = math.dot(v, v) + 2 * math.dot(p, a);
            double c3 = 2 * math.dot(v, a);
            double c4 = math.dot(a, a);
            if (c4 == 0)
            {
                double discriminant = c1 * c1 - 4 * c2 * c0;
                if (c0 < 0 || c1 >= 0 || discriminant <= 0) return false;
                double root = 2 * c0 / (-c1 + math.sqrt(discriminant));
                if (root > 1 || !fullSphere && p.y + v.y * root < 0) return false;
                time = (float)(root * duration);
                return true;
            }

            // Roots of the second derivative split the cubic derivative into monotone intervals.
            FixedList64Bytes<double> inflections = default, stationary = default;
            double discriminant2 = 36 * c3 * c3 - 96 * c4 * c2;
            if (discriminant2 > 0)
            {
                double delta = math.sqrt(discriminant2);
                AddInterior(ref inflections, (-6 * c3 - delta) / (24 * c4));
                AddInterior(ref inflections, (-6 * c3 + delta) / (24 * c4));
            }
            inflections.Add(1);
            double left = 0;
            var derivative = new double4(c1, 2 * c2, 3 * c3, 4 * c4);
            foreach (double right in inflections)
            {
                double lo = Evaluate(derivative, 0, left), hi = Evaluate(derivative, 0, right);
                if (lo < 0 && hi > 0 || lo > 0 && hi < 0)
                    stationary.Add(Root(derivative, 0, left, right, lo < 0));
                else if (hi == 0) AddInterior(ref stationary, right);
                left = right;
            }

            var coefficients = new double4(c0, c1, c2, c3);
            stationary.Add(1);
            left = 0;
            foreach (double right in stationary)
            {
                double lo = Evaluate(coefficients, c4, left), hi = Evaluate(coefficients, c4, right);
                if (lo >= 0 && hi <= 0 && (lo > 0 || hi < 0))
                {
                    double root = lo == 0 ? left : hi == 0 ? right : Root(coefficients, c4, left, right, false);
                    if ((fullSphere || p.y + root * (v.y + a.y * root) >= 0) && Evaluate(derivative, 0, root) < 0)
                    {
                        time = (float)(root * duration);
                        return true;
                    }
                }
                left = right;
            }
            return false;
        }

        private static void AddInterior(ref FixedList64Bytes<double> values, double value)
        {
            if (value > 0 && value < 1) values.Add(value);
        }

        private static double Evaluate(double4 c, double quartic, double t) =>
            (((quartic * t + c.w) * t + c.z) * t + c.y) * t + c.x;

        private static double Root(double4 c, double quartic, double left, double right, bool leftNegative)
        {
            for (int i = 0; i < 44; i++)
            {
                double mid = (left + right) * .5;
                if ((Evaluate(c, quartic, mid) < 0) == leftNegative) left = mid;
                else right = mid;
            }
            return (left + right) * .5;
        }

        internal static bool BodyHit(float3 origin, float3 velocity, float g, float duration, Body body, out float t)
        {
            float2 d = origin.xz - body.Pose.Position;
            float a = math.lengthsq(velocity.xz), b = math.dot(d,velocity.xz);
            float c = math.lengthsq(d) - body.Def.ChassisRadius * body.Def.ChassisRadius;
            float lo = 0, hi = duration;
            t = 0;
            if (a > 0)
            {
                float disc = b*b-a*c;
                if (disc < 0) return false;
                lo = math.max(lo,(-b-math.sqrt(disc))/a);
                hi = math.min(hi,(-b+math.sqrt(disc))/a);
            }
            else if (c > 0) return false;
            if (lo > hi) return false;
            float bottom = body.BottomY, top = body.TopY;
            float y = origin.y + lo*(velocity.y-.5f*g*lo);
            // Adding and then removing a half-height can move a waterline contact by one ULP.
            float tolerance = math.EPSILON * math.max(1f, math.abs(body.Center.y));
            if (y >= bottom - tolerance && y <= top + tolerance) { t = lo; return true; }
            float h = origin.y - (y < bottom ? bottom : top);
            if (g == 0)
            {
                if (velocity.y == 0) return false;
                t = -h/velocity.y;
            }
            else
            {
                float disc = velocity.y*velocity.y + 2*g*h;
                if (disc < 0) return false;
                float root = math.sqrt(disc);
                t = (velocity.y-root)/g;
                if (t < lo) t = (velocity.y+root)/g;
            }
            return t >= lo && t <= hi;
        }
    }
}
