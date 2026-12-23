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

        internal static void Integrate(ref MapBlueprintBlob map, int2 goal, NativeList<int> distance,
            int offset, NativeList<int2> queue, NativeArray<TraversalCell> terrain)
        {
            int area = map.Size.x * map.Size.y;
            for (int i = 0; i < area; i++) distance.Add(-1);
            if (math.any(goal < 0 | goal >= map.Size) || !terrain[goal.y * map.Size.x + goal.x].Allowed) return;
            queue.Clear();
            queue.Add(goal);
            distance[offset + goal.y * map.Size.x + goal.x] = 0;
            Flood(ref map,distance,offset,queue,terrain);
        }

        internal static void Flood(ref MapBlueprintBlob map, NativeList<int> distance, int offset,
            NativeList<int2> queue, NativeArray<TraversalCell> terrain)
        {
            for (int head = 0; head < queue.Length; head++)
            {
                var c = queue[head];
                int cost = distance[offset + c.y * map.Size.x + c.x] + 1;
                for (int i = 0; i < 4; i++)
                {
                    if (!terrain[c.y * map.Size.x + c.x].CanCross(i)) continue;
                    var next = c + TraversalCell.Direction(i);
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
            if (step <= 0) return false;
            float2 end = start + dir * step;
            if (!UnitPlacement.Sweep(ref map, b.Def, start, end).Allowed) return false;

            // Leave turning room before head-on contact. Once disks touch, no forward
            // component at all is possible on their line of centres.
            bool steer = b.Def.Identity.Domain == CombatDomain.Land && !b.LeavingFactory;
            float probe = steer ? math.min(math.distance(start, destination), step + .35f) : step;
            int hit = Limit(ref map, ref grid, bodies, index, b, start + dir * probe, out float free);
            if (hit >= 0 && steer && !bodies[hit].Def.Identity.IsStructure && !bodies[hit].Building.IsSite &&
                bodies[hit].Def.Combat.MoveSpeed > 0)
            {
                var blocker = bodies[hit];
                float2 offset = blocker.Pose.Position - start;
                float cross = dir.x * offset.y - dir.y * offset.x;
                float side = math.abs(cross) <= 1e-6f ? (((b.Id ^ blocker.Id) & 1) == 0 ? 1f : -1f)
                    : -math.sign(cross);
                float2 tangent = new float2(-dir.y, dir.x) * side;
                float clearance = b.Def.ChassisRadius + blocker.Def.ChassisRadius + .12f;
                for (int k = 0; k < 4; k++)
                {
                    float2 slide = dir * (k < 2 ? .70710678f : .25881905f) +
                        tangent * ((k < 2 ? .70710678f : .96592583f) * ((k & 1) == 0 ? 1 : -1));
                    float forward = math.dot(slide, dir);
                    if (forward < .2f) continue;
                    float2 target = start + slide * (step * math.max(.4f, forward));
                    // Keep enough clearance to turn on the next tick as well.
                    if (k < 2 && math.distancesq(target, blocker.Pose.Position) < clearance * clearance) continue;
                    if (Limit(ref map, ref grid, bodies, index, b, target, out _) < 0 &&
                        Commit(ref map, ref b, target, slide)) return true;
                }
            }
            if (hit >= 0) step = math.min(step, free);
            return step > .00001f && Commit(ref map, ref b, start + dir * step, dir);
        }

        static int Limit(ref MapBlueprintBlob map, ref SpatialGrid grid, NativeArray<Body> bodies,
            int index, in Body b, float2 end, out float free)
        {
            int hit = -1;
            free = float.PositiveInfinity;
            float2 start = b.Pose.Position;
            var mover = new UnitOccupancy(b.Def, b.Pose);
            var nearby = grid.Query(math.min(start,end) - b.Def.ChassisRadius, math.max(start,end) + b.Def.ChassisRadius);
            while (nearby.Next(out int j))
            {
                if (j == index) continue;
                var other = bodies[j];
                if (b.LeavingFactory && other.Id == b.Egress.ProducerId &&
                    AtlasColossusFactory.IsMobileFactory(other.Def.Identity, other.Building.IsSite)) continue;
                if (b.LeavingFactory && AtlasFactoryExit.MayPass(b.ExitGroup, other.ExitGroup,
                    other.Def.Identity.IsStructure, other.Def.ReservesLowAir, b.Def.Identity.Domain)) continue;
                if (other.Hp <= 0 || !mover.Sweep(ref map, end, new UnitOccupancy(other.Def, other.Pose), out var contact)) continue;
                float distance = math.distance(start, contact) - .0001f;
                if (distance < free || distance == free && (hit < 0 || other.Id < bodies[hit].Id))
                {
                    hit = j;
                    free = distance;
                }
            }
            return hit;
        }

        static bool Commit(ref MapBlueprintBlob map, ref Body b, float2 actual, float2 dir)
        {
            var site = UnitPlacement.Sweep(ref map, b.Def, b.Pose.Position, actual);
            if (!site.Allowed) return false;
            b.Pose.Position = actual;
            b.Pose.Elevation = site.Center.y;
            if (b.LeavingFactory || !LandCombatSystem.SteersIndependently(b.Def.Identity.UnitId))
                b.Pose.HeadingRadians = math.atan2(dir.x,dir.y);
            return true;
        }
    }
}
