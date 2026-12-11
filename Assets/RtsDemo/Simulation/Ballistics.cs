using RtsDemo.Units;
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
            if (g == 0) time = math.sqrt(lengthSq) / speed;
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
            float bottom = body.Pose.Elevation, top = bottom + 2*body.Def.ChassisRadius;
            float y = origin.y + lo*(velocity.y-.5f*g*lo);
            if (y >= bottom && y <= top) { t = lo; return true; }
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
