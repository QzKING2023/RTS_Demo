using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class LandMovement
    {
        internal static bool Land(ref MapBlueprintBlob map, int2 c) =>
            MapQuery.TryGetElevationTier(ref map, c, out var tier) && tier != ElevationTier.Seabed;

        // Conservative swept footprint. Movement follows cardinal edges via cell centers.
        public static bool Clear(ref MapBlueprintBlob map, float2 from, float2 to, float radius)
        {
            int2 lo = (int2)math.floor((math.min(from,to) - radius) / map.CellSize);
            int2 hi = (int2)math.floor((math.max(from,to) + radius) / map.CellSize);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int2 c = new int2(x,z);
                if (!Land(ref map,c) ||
                    (x > lo.x && !MapQuery.CanTraverse(ref map,c,c - new int2(1,0))) ||
                    (z > lo.y && !MapQuery.CanTraverse(ref map,c,c - new int2(0,1)))) return false;
            }
            return true;
        }

        internal static int2 Direction(int n) => n switch
        { 0 => new int2(1,0), 1 => new int2(0,1), 2 => new int2(-1,0), _ => new int2(0,-1) };

        internal static void Integrate(ref MapBlueprintBlob map, int2 goal, NativeList<int> distance,
            int offset, NativeList<int2> queue)
        {
            int area = map.Size.x * map.Size.y;
            for (int i = 0; i < area; i++) distance.Add(-1);
            if (!Land(ref map, goal)) return;
            queue.Clear();
            queue.Add(goal);
            distance[offset + goal.y * map.Size.x + goal.x] = 0;
            for (int head = 0; head < queue.Length; head++)
            {
                var c = queue[head];
                int cost = distance[offset + c.y * map.Size.x + c.x] + 1;
                for (int i = 0; i < 4; i++)
                {
                    var next = c + Direction(i);
                    if (!Land(ref map,next) || !MapQuery.CanTraverse(ref map,c,next)) continue;
                    int slot = offset + next.y * map.Size.x + next.x;
                    if (distance[slot] >= 0) continue;
                    distance[slot] = cost;
                    queue.Add(next);
                }
            }
        }

        internal static bool Advance(ref MapBlueprintBlob map, ref SpatialGrid grid, NativeList<Body> bodies,
            int index, ref Body b, float2 destination)
        {
            var start = b.Pose.Position;
            float2 dir = math.normalizesafe(destination - start);
            float step = math.min(b.Def.Combat.MoveSpeed / MatchState.TickRate, math.distance(start,destination));
            float2 end = start + dir * step;
            if (step == 0 || !Clear(ref map,start,end,b.Def.ChassisRadius)) return false;
            var nearby = grid.Query(math.min(start,end) - b.Def.ChassisRadius, math.max(start,end) + b.Def.ChassisRadius);
            while (nearby.Next(out int j))
            {
                if (j == index) continue;
                var other = bodies[j];
                float r = b.Def.ChassisRadius + other.Def.ChassisRadius;
                var delta = other.Pose.Position - start;
                float along = math.dot(delta,dir);
                if (along <= 0) continue;
                float perpendicular = math.lengthsq(delta - along * dir);
                if (perpendicular < r*r)
                    step = math.min(step, math.max(0, along - math.sqrt(r*r-perpendicular) - .0001f));
            }
            if (step <= .00001f) return false;
            end = start + dir * step;
            grid.Relocate(index,start,end);
            b.Pose.Position = end;
            MapQuery.TryGetSurfaceHeight(ref map,end,out b.Pose.Elevation);
            b.Pose.HeadingRadians = math.atan2(dir.x,dir.y);
            return true;
        }
    }
}
