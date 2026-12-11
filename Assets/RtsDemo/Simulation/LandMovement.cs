using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class LandMovement
    {
        public static bool Clear(ref MapBlueprintBlob map, float2 from, float2 to, float radius) =>
            DomainMovement.Clear(ref map,from,to,radius,CombatDomain.Land);

        internal static int2 Direction(int n) => n switch
        { 0 => new int2(1,0), 1 => new int2(0,1), 2 => new int2(-1,0), _ => new int2(0,-1) };

        internal static void Integrate(ref MapBlueprintBlob map, int2 goal, NativeList<int> distance,
            int offset, NativeList<int2> queue, CombatDomain domain, bool hover = false, bool amphibious = false)
        {
            int area = map.Size.x * map.Size.y;
            for (int i = 0; i < area; i++) distance.Add(-1);
            if (!DomainMovement.CanOccupy(ref map, goal, domain, hover, amphibious)) return;
            queue.Clear();
            queue.Add(goal);
            distance[offset + goal.y * map.Size.x + goal.x] = 0;
            Flood(ref map,distance,offset,queue,domain,hover,amphibious);
        }

        internal static void Flood(ref MapBlueprintBlob map, NativeList<int> distance, int offset,
            NativeList<int2> queue, CombatDomain domain, bool hover = false, bool amphibious = false)
        {
            for (int head = 0; head < queue.Length; head++)
            {
                var c = queue[head];
                int cost = distance[offset + c.y * map.Size.x + c.x] + 1;
                for (int i = 0; i < 4; i++)
                {
                    var next = c + Direction(i);
                    if (!DomainMovement.CanCross(ref map,c,next,domain,hover,amphibious)) continue;
                    int slot = offset + next.y * map.Size.x + next.x;
                    if (distance[slot] >= 0) continue;
                    distance[slot] = cost;
                    queue.Add(next);
                }
            }
        }

        internal static bool Advance(ref MapBlueprintBlob map, ref SpatialGrid grid, NativeArray<Body> bodies,
            int index, ref Body b, float2 destination)
        {
            var start = b.Pose.Position;
            float2 dir = math.normalizesafe(destination - start);
            float step = math.min(b.Def.Combat.MoveSpeed / MatchState.TickRate, math.distance(start,destination));
            float2 end = start + dir * step;
            if (step == 0 || !DomainMovement.Clear(ref map,start,end,b.Def.ChassisRadius,b.Def.Identity.Domain,b.Def.Identity.Hover,b.Def.Identity.IsAmphibious)) return false;
            var nearby = grid.Query(math.min(start,end) - b.Def.ChassisRadius, math.max(start,end) + b.Def.ChassisRadius);
            while (nearby.Next(out int j))
            {
                if (j == index) continue;
                var other = bodies[j];
                if (other.Hp <= 0 || !DomainMovement.SharesMovementPlane(b.Def.Identity.Domain,other.Def.Identity.Domain)) continue;
                float r = b.Def.ChassisRadius + other.Def.ChassisRadius;
                var delta = other.Pose.Position - start;
                float along = math.dot(delta,dir);
                if (along <= 0) continue;
                float perpendicular = math.lengthsq(delta - along * dir);
                if (perpendicular < r*r)
                {
                    step = math.min(step, math.max(0, along - math.sqrt(r*r-perpendicular) - .0001f));
                    if (step <= .00001f) return false;
                }
            }
            if (step <= .00001f) return false;
            end = start + dir * step;
            if (!DomainMovement.TryGetElevation(ref map,end,b.Def.Identity.Domain,out float elevation,b.Def.Identity.Hover,b.Def.Identity.IsAmphibious)) return false;
            b.Pose.Position = end;
            b.Pose.Elevation = elevation;
            b.Pose.HeadingRadians = math.atan2(dir.x,dir.y);
            return true;
        }
    }
}
