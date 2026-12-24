using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Collections;
using Unity.Mathematics;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RtsDemo.Tests.EditMode")]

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
            if (terrain[goal.y * map.Size.x + goal.x].Timed)
                IntegrateTime(map.Size, distance, offset, queue, terrain);
            else Flood(ref map,distance,offset,queue,terrain);
        }

        // 反向 Dijkstra。复用流场队列作二叉堆，元素为（格索引，到目标耗时）。
        // 不修改已入堆的键，发现更短路径后弹出旧条目时跳过。
        static void IntegrateTime(int2 size, NativeList<int> distance, int offset,
            NativeList<int2> heap, NativeArray<TraversalCell> terrain)
        {
            int2 goal = heap[0];
            heap[0] = new int2(goal.y * size.x + goal.x, 0);
            while (heap.Length > 0)
            {
                int2 item = Pop(heap);
                if (distance[offset + item.x] != item.y) continue;
                int2 cell = new int2(item.x % size.x, item.x / size.x);
                for (int d = 0; d < 4; d++)
                {
                    int2 from = cell - TraversalCell.Direction(d);
                    if (math.any(from < 0 | from >= size)) continue;
                    int index = from.y * size.x + from.x;
                    var edge = terrain[index];
                    if (!edge.CanCross(d)) continue;
                    int cost = item.y + edge.Cost(d);
                    int old = distance[offset + index];
                    if (old >= 0 && old <= cost) continue;
                    distance[offset + index] = cost;
                    Push(heap, new int2(index, cost));
                }
            }
        }

        static bool Earlier(int2 a, int2 b) => a.y < b.y || a.y == b.y && a.x < b.x;

        static void Push(NativeList<int2> heap, int2 value)
        {
            int i = heap.Length;
            heap.Add(value);
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (!Earlier(value, heap[parent])) break;
                heap[i] = heap[parent];
                i = parent;
            }
            heap[i] = value;
        }

        static int2 Pop(NativeList<int2> heap)
        {
            int2 first = heap[0], last = heap[heap.Length - 1];
            heap.RemoveAtSwapBack(heap.Length - 1);
            if (heap.Length == 0) return first;
            int i = 0;
            while (2 * i + 1 < heap.Length)
            {
                int child = 2 * i + 1;
                if (child + 1 < heap.Length && Earlier(heap[child + 1], heap[child])) child++;
                if (!Earlier(heap[child], last)) break;
                heap[i] = heap[child];
                i = child;
            }
            heap[i] = last;
            return first;
        }

        // 首选最短时间路径。建筑挤占出口时才允许次优下行或等时、回退一步。
        internal static bool FollowsField(TraversalCell edge, int direction, int current, int next, int pass)
        {
            if (!edge.Timed) return next == current - 1 + pass;
            if (next < 0 || !edge.CanCross(direction)) return false;
            int step = edge.Cost(direction);
            if (pass == 0) return next + step == current;
            if (pass == 1) return next <= current && next + step > current;
            return next > current && next <= current + step;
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
            float remaining = math.distance(start, destination);
            if (remaining == 0) return false;
            float2 dir = math.normalizesafe(destination - start);
            float2 slope = MovementSupport.StartSlope(ref map, b.Def, b.Pose);
            float4 limits = MovementSupport.Limits(b.Def.Identity.UnitId);
            float baseStep = b.Def.Combat.MoveSpeed / MatchState.TickRate;
            float step = math.min(baseStep * MovementSupport.SpeedFactor(math.dot(slope, dir), limits),
                remaining);
            if (step <= 0) return false;
            float2 end = start + dir * step;
            // 有朝向的足迹在提交时检查实际位移，包括避让和截短后的路径。
            if (!DomainMovement.UsesFootprint(ref map, b.Def.Identity) &&
                !UnitPlacement.Sweep(ref map, b.Def, start, end).Allowed) return false;

            // Leave turning room before head-on contact. Once disks touch, no forward
            // component at all is possible on their line of centres.
            bool steer = b.Def.Identity.Domain == CombatDomain.Land && !b.LeavingFactory;
            float probe = steer ? math.min(remaining, step + .35f) : step;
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
                    float slideStep = math.min(baseStep * MovementSupport.SpeedFactor(math.dot(slope, slide), limits),
                        remaining);
                    float2 target = start + slide * (slideStep * math.max(.4f, forward));
                    // Keep enough clearance to turn on the next tick as well.
                    if (k < 2 && math.distancesq(target, blocker.Pose.Position) < clearance * clearance) continue;
                    if (Limit(ref map, ref grid, bodies, index, b, target, out _) < 0 &&
                        Commit(ref map, ref b, target, slide, slope)) return true;
                }
            }
            if (hit >= 0) step = math.min(step, free);
            return step > .00001f && Commit(ref map, ref b, start + dir * step, dir, slope);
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

        internal static bool TryTurn(ref MapBlueprintBlob map, ref Body b, float heading)
        {
            if (MovementSupport.Applies(ref map, b.Def.Identity))
            {
                var site = DomainMovement.Sweep(ref map, b.Def, b.Pose, b.Pose.Position, heading);
                if (!site.Allowed) return false;
                b.Pose.Elevation = site.Center.y;
            }
            // 拒转时保留本刻原有的移动意图，不能打断已停稳机甲的部署。
            b.MovementRequested |= b.Pose.HeadingRadians != heading;
            b.Pose.HeadingRadians = heading;
            return true;
        }

        static bool Commit(ref MapBlueprintBlob map, ref Body b, float2 actual, float2 dir, float2 slope)
        {
            float heading = b.LeavingFactory || !LandCombatSystem.SteersIndependently(b.Def.Identity.UnitId)
                ? math.atan2(dir.x, dir.y) : b.Pose.HeadingRadians;
            var start = b.Pose;
            start.HeadingRadians = b.StartHeading;
            var site = DomainMovement.Sweep(ref map, b.Def, start, actual, heading);
            // 半坡掉头可能先碰到侧壁，尚未走到支撑检查。平地窄口沿用拒绝掉头的规则。
            if (!site.Allowed && (site.Reason == PlacementBlock.GroundClearance || math.lengthsq(slope) > 1e-8f) &&
                MovementSupport.Applies(ref map, b.Def.Identity) &&
                math.dot(MovementFootprint.Axis(start.HeadingRadians), dir) < -.7071f)
            {
                // 后方目标不必掉头。沿倒车方向重新扫掠，仍检查整段转角、托底与下坡上限。
                heading = math.atan2(-dir.x, -dir.y);
                site = DomainMovement.Sweep(ref map, b.Def, start, actual, heading);
            }
            if (!site.Allowed) return false;
            b.Pose.Position = actual;
            b.Pose.Elevation = site.Center.y;
            b.Pose.HeadingRadians = heading;
            return true;
        }
    }
}
